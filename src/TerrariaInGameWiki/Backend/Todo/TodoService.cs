using System.Text.Json;
using System.Collections.Immutable;

namespace TerrariaInGameWiki;

public sealed class TodoService : ITodoService
{
    private readonly IWikiRepository repo;
    private readonly IInventorySnapshotProvider inventory;
    internal Func<IReadOnlyDictionary<int,int>> RouteInventory { get; set; }
    private readonly IProgressionAdvisor progression;
    private readonly WorldDocument<List<TodoTask>> tasks;
    private readonly string layoutPath;
    private readonly Action<string>? warn;
    public event Action? Changed;

    public TodoService(string directory,IWikiRepository repository,IInventorySnapshotProvider inventory,
        IProgressionAdvisor progression,Action<string>? warn=null)
    {
        repo=repository; this.inventory=inventory; this.progression=progression;
        RouteInventory=inventory.Capture;
        this.warn=warn;
        tasks=new(directory,"todos",()=>[],warn);
        layoutPath=Path.Combine(directory,"hud_layout.json");
    }
    public void SelectWorld(string? key)
    {
        LoadWorld(key);
        Changed?.Invoke();
    }
    internal void LoadWorld(string? key)
    {
        tasks.SelectWorld(key);
        if(inventory is InventorySnapshotProvider cached) cached.Invalidate();
    }
    internal void NotifyWorldChanged()=>Changed?.Invoke();
    private static TodoTask Snapshot(TodoTask t)=>t with { SubTasks=[..t.SubTasks],
        SavedSubTaskCompletion=t.SavedSubTaskCompletion is null?null:new(t.SavedSubTaskCompletion) };
    internal TodoService Fork(List<TodoTask> snapshot)
    {
        var fork=new TodoService("",repo,inventory,progression){RouteInventory=RouteInventory};fork.tasks.UseMemory(snapshot);return fork;
    }
    internal List<TodoTask> ReadVersion=>tasks.Value;
    internal void Adopt(List<TodoTask> snapshot)=>tasks.Adopt(snapshot);
    internal void EnsureWritable(string world)=>tasks.EnsureWritable(world);
    internal IReadOnlyDictionary<int,int> PersonalMaterials()=>inventory.Capture();
    internal int Owned(int? id,string? fullName)=>inventory.GetOwnedCount(id,fullName);
    internal IReadOnlyList<SearchHit> Recommendations()=>progression.GetCurrentStageRecommendations(12);
    internal string AppendAgentTree(TodoTask task)=>Append(task).Id;
    internal string InsertAgentSubtask(string taskId,string? parentId,TodoSubTask sub)
    {
        var task=tasks.Value.Find(t=>t.Id==taskId)??throw new ArgumentException("待办不存在。");
        int index=task.SubTasks.Count,depth=1;
        if(parentId!=null)
        {
            index=task.SubTasks.FindIndex(s=>s.Id==parentId);
            if(index<0)throw new ArgumentException("父子项不存在。");
            depth=task.SubTasks[index++].Depth+1;
            while(index<task.SubTasks.Count && task.SubTasks[index].Depth>=depth)index++;
        }
        var list=new List<TodoSubTask>(task.SubTasks);
        list.Insert(index,sub with {ParentSubTaskId=parentId,Depth=depth});Edit(taskId,t=>t with {SubTasks=list});return sub.Id;
    }
    internal string[] ChatSummary()=>tasks.Value.Where(t=>!t.IsCompleted).OrderBy(t=>t.SortOrder).Take(8).Select(t=>t.Title).ToArray();
    public IReadOnlyList<TodoTask> GetTasks()=>tasks.Value.OrderBy(t=>t.SortOrder).Select(Snapshot).ToArray();
    public IReadOnlyList<TodoTask> GetPinnedTasks()=>tasks.Value.Where(t=>t.PinnedToHud).OrderBy(t=>t.SortOrder).Select(Snapshot).ToArray();
    // Quick pins are idempotent. Explicit task creation, route selection and
    // quantities on the planner remain independent operations.
    internal bool HasEntryPin(WikiEntry entry,bool ingredients) => tasks.Value.Any(t=>
        t.PinnedToHud && !t.IsCompleted && t.RequiredCount==1 && t.SelectedRecipe==null &&
        t.LinkTarget?.EntryId==entry.Id && (t.SubTasks.Count!=0)==ingredients &&
        (entry.RuntimeData switch {
            {Item:not null} => t.Kind==TodoTaskKind.CraftItem,
            {Npc:not null} => t.Kind==TodoTaskKind.DefeatBoss,
            _ => t.Kind==TodoTaskKind.VisitPage
        }));
    internal bool TrackRecommendation(int itemId,WikiRecipe? recipe)
    {
        if(recipe!=null && recipe.ResultId!=itemId)throw new ArgumentException(nameof(recipe));
        var entry=GoalEntities.Item(repo,itemId);
        if(recipe==null)
        {
            if(HasEntryPin(entry,false))return false;
            AddItemTask(itemId);
        }
        else
        {
            string key=RecipeRoute.Key(recipe);
            if(tasks.Value.Any(t=>t.PinnedToHud && !t.IsCompleted && t.RequiredCount==1 &&
                t.Kind==TodoTaskKind.CraftItem && t.LinkTarget?.EntryId==entry.Id && t.SelectedRecipe==key))
                return false;
            AddSelectedRecipeTask(itemId,key);
        }
        return true;
    }
    private void Save(List<TodoTask> next)
    {
        tasks.Commit(next);
        Changed?.Invoke();
    }
    private TodoTask Append(TodoTask task)
    {
        task=task with { SortOrder=tasks.Value.Count };
        Save([..tasks.Value,task]);
        return Snapshot(task);
    }
    public TodoTask AddCustomTask(string title,string note="",WikiLinkTarget? link=null,WikiIconRef? icon=null,bool pinToHud=true) =>
        Append(new(){ Title=GoalEntities.Title(title),Note=note,Kind=link is null?TodoTaskKind.Custom:TodoTaskKind.VisitPage,
            LinkTarget=link,Icon=icon,PinnedToHud=pinToHud });
    public TodoTask AddItemTask(int itemId,int count=1,bool expandRecipeIngredients=false,bool pinToHud=true) =>
        Append(BuildItemTask(itemId,count,expandRecipeIngredients,pinToHud));
    internal TodoTask AddSelectedRecipeTask(int itemId,string key,int count=1) =>
        Append(BuildItemTask(itemId,count,true,true,key));

    private TodoTask BuildItemTask(int itemId,int count,bool expandRecipeIngredients,bool pinToHud,string? selected=null)
    {
        var item=GoalEntities.Item(repo,itemId);
        var task=new TodoTask { Title=item.Title,Kind=TodoTaskKind.CraftItem,RequiredCount=GoalEntities.Count(count),
            TargetItemId=itemId,TargetModItemFullName=item.PrimaryIcon?.ModFullName,Icon=item.PrimaryIcon,
            LinkTarget=GoalEntities.Link(item),PinnedToHud=pinToHud,SelectedRecipe=selected };
        if(selected!=null && expandRecipeIngredients)
        {
            var rootRecipe=RecipeRoute.Require(item,selected);
            var bill=new RecipeTree(repo,item,rootRecipe,count);
            task=task with {Note=RecipeRoute.Describe(repo,rootRecipe)};
            var byParent=Enumerable.Range(1,bill.Nodes.Count-1).ToLookup(i=>bill.Nodes[i].Parent);
            void AddChildren(int parent,string? parentId)
            {
                foreach(int i in byParent[parent])
                {
                    var n=bill.Nodes[i];
                    var sub=ItemSub(n.Item,n.Item.RuntimeData!.Item!.ItemId,n.Nominal) with {
                        MaterialRequirement=bill.Requirement(i),ParentSubTaskId=parentId,Depth=n.Depth,
                        SelectedRecipe=n.Recipe==null?null:RecipeRoute.Key(n.Recipe),
                        Note=n.Recipe==null?RecipeRoute.MaterialNote(repo,n.Ingredient):RecipeRoute.Describe(repo,n.Recipe)};
                    task.SubTasks.Add(sub);AddChildren(i,sub.Id);
                }
            }
            AddChildren(0,null);
        }
        else if(expandRecipeIngredients)
            foreach(var (id,needed,source,ingredient) in RecipeRoute.Materials(item,count,null))
            {
                var sub=ItemSub(GoalEntities.Item(repo,id),id,needed);
                task.SubTasks.Add(sub with {
                    MaterialRequirement=source,Note=RecipeRoute.MaterialNote(repo,ingredient),
                    Title=ingredient is {Alternatives.Count:>0}?sub.Title+WikiUi.T("（可替代）"," or similar"):sub.Title
                });
            }
        return task;
    }
    private static TodoSubTask ItemSub(WikiEntry item,int id,int count)=>new() { Title=item.Title,
        Kind=TodoTaskKind.GatherItem,TargetItemId=id,RequiredCount=GoalEntities.Count(count),
        TargetModItemFullName=item.PrimaryIcon?.ModFullName,LinkTarget=GoalEntities.Link(item),Icon=item.PrimaryIcon };
    public TodoTask AddBossTask(int npcId,bool pinToHud=true)
    {
        var boss=GoalEntities.Npc(repo,npcId);
        return Append(new(){ Title=boss.Title,Kind=TodoTaskKind.DefeatBoss,TargetNpcId=npcId,Icon=boss.PrimaryIcon,
            LinkTarget=GoalEntities.Link(boss),PinnedToHud=pinToHud });
    }
    internal TodoTask? ImportNode(PlannerNode node,bool expand,bool pinToHud=true)
    {
        var task=FromNode(node,expand,pinToHud);
        return task is null ? null : Append(task);
    }

    private TodoTask? FromNode(PlannerNode node,bool expand,bool pinToHud)
    {
        TodoTask task;
        if(node.ItemId is int itemId)
        {
            if(node.ModItemFullName is {} name)
            {
                var live=repo.GetById("item:"+name);
                if(live?.RuntimeData?.Item is not {} item) return null;
                itemId=item.ItemId;
            }
            bool routeAvailable = node.SelectedRecipe == null || RecipeRoute.Find(GoalEntities.Item(repo,itemId).RuntimeData?.Item,node.SelectedRecipe) != null;
            task=BuildItemTask(itemId,node.Count,expand && routeAvailable,true,node.SelectedRecipe);
        }
        else
        {
            int? npcId=node.NpcId;
            if(npcId.HasValue && node.Icon?.ModFullName is {} name)
            {
                if(repo.GetById("npc:"+name)?.RuntimeData?.Npc is not {} npc) return null;
                npcId=npc.NpcId;
            }
            task=new() { Title=node.Title,Kind=npcId.HasValue?TodoTaskKind.DefeatBoss:
                node.LinkTarget is not null?TodoTaskKind.VisitPage:TodoTaskKind.Custom,
                TargetNpcId=npcId,LinkTarget=node.LinkTarget,Icon=node.Icon,PinnedToHud=true,RequiredCount=node.Count };
        }
        return task with {Title=node.Title,Note=node.Note,PinnedToHud=pinToHud,MaterialRequirement=node.MaterialRequirement,
            Icon=node.Icon??task.Icon,LinkTarget=node.LinkTarget??task.LinkTarget};
    }

    private TodoTask GroupGoal(PlannerNode node,bool pinned)
    {
        // An absent mod may have relinquished its old numeric ID. Keep its stable identity.
        return FromNode(node,false,pinned) ?? new TodoTask {Title=node.Title,Note=node.Note,
            Kind=node.ModItemFullName is null?TodoTaskKind.DefeatBoss:TodoTaskKind.CraftItem,
            TargetModItemFullName=node.ModItemFullName,RequiredCount=node.Count,
            SelectedRecipe=node.SelectedRecipe,MaterialRequirement=node.MaterialRequirement,
            Icon=node.Icon,LinkTarget=node.LinkTarget,PinnedToHud=pinned};
    }
    internal TodoTask ImportGroup(PlannerNode root,IReadOnlyDictionary<string,PlannerNode> nodes,TodoForest forest,bool pinned)
    {
        var task=GroupGoal(root,pinned);
        var ids=new Dictionary<string,string>();
        foreach(var (id,parent,depth) in forest.Nodes)
        {
            if(id==root.Id) continue;
            var sub=AsSubTask(GroupGoal(nodes[id],false)) with {
                ParentSubTaskId=parent is null?null:ids.GetValueOrDefault(parent),
                Depth=forest.SingleRoot?depth-1:depth};
            ids[id]=sub.Id;
            task.SubTasks.Add(sub);
        }
        return Append(task);
    }
    internal static TodoSubTask AsSubTask(TodoTask source)=>new()
    {
        Title=source.Title,Note=source.Note,Icon=source.Icon,LinkTarget=source.LinkTarget,RequiredCount=source.RequiredCount,
        SelectedRecipe=source.SelectedRecipe,MaterialRequirement=source.MaterialRequirement,
        Kind=source.Kind==TodoTaskKind.CraftItem?TodoTaskKind.GatherItem:source.Kind,
        TargetItemId=source.TargetItemId,TargetModItemFullName=source.TargetModItemFullName,TargetNpcId=source.TargetNpcId
    };

    internal string UpsertSharedTask(TodoTask incoming,string? baseHash=null)
    {
        var list=new List<TodoTask>(tasks.Value);
        int i=list.FindIndex(t=>t.Id==incoming.Id);
        if(i<0){list.Add(Snapshot(incoming) with {SortOrder=list.Count});Save(list);return "已添加";}
        string hash=SharedDocument.Hash(incoming),current=SharedDocument.Hash(list[i]);
        if(hash==current)return "内容已相同";
        if(current==baseHash)
        {
            list[i]=Snapshot(incoming) with {SortOrder=list[i].SortOrder};Save(list);return "已更新";
        }
        string id=SharedDocument.CopyId(hash);
        if(list.Exists(t=>t.Id==id))return "已收过此版本";
        list.Add(Snapshot(incoming) with {Id=id,Title=incoming.Title+"（共享副本）",SortOrder=list.Count});Save(list);
        return "已保留本地版本并另存副本";
    }

    internal int AppendProposalTasks(IReadOnlyList<TodoTask> proposed)
    {
        var existing=tasks.Value.Select(t=>t.Id).ToHashSet();
        var next=new List<TodoTask>(tasks.Value);
        foreach(var task in proposed)
            if(existing.Add(task.Id)) next.Add(task with {SortOrder=next.Count});
        if(next.Count!=tasks.Value.Count) Save(next);
        return proposed.Count;
    }
    private bool Edit(string taskId,Func<TodoTask,TodoTask> change)
    {
        int index=tasks.Value.FindIndex(t=>t.Id==taskId);
        if(index<0) return false;
        var old=tasks.Value[index];
        var updated=change(old);
        if(updated==old) return false;
        var next=new List<TodoTask>(tasks.Value){[index]=updated};
        Save(next);
        return true;
    }
    public TodoSubTask? AddSubTask(string taskId,string title,int? itemId=null,int requiredCount=1,int? npcId=null)=>
        AddNestedSubTask(taskId,null,title,itemId,requiredCount,npcId);

    public TodoSubTask? AddNestedSubTask(string taskId,string? parentSubTaskId,string title,int? itemId=null,int requiredCount=1,int? npcId=null)
    {
        var task=tasks.Value.Find(t=>t.Id==taskId);
        if(task is null) return null;
        if(itemId.HasValue && npcId.HasValue) throw new ArgumentException("子任务只能指定一种目标。");
        TodoSubTask? parent=string.IsNullOrEmpty(parentSubTaskId)?null:task.SubTasks.Find(s=>s.Id==parentSubTaskId);
        int depth=parent is null?1:parent.Depth+1;
        var sub=new TodoSubTask { Title=GoalEntities.Title(title),RequiredCount=GoalEntities.Count(requiredCount),
            ParentSubTaskId=parent?.Id,Depth=depth };
        if(itemId is int i) sub=ItemSub(GoalEntities.Item(repo,i),i,requiredCount) with { Title=sub.Title,ParentSubTaskId=parent?.Id,Depth=depth };
        if(npcId is int n)
        {
            var boss=GoalEntities.Npc(repo,n);
            sub=sub with { Kind=TodoTaskKind.DefeatBoss,TargetNpcId=n,Icon=boss.PrimaryIcon,LinkTarget=GoalEntities.Link(boss) };
        }
        Edit(taskId,t=>
        {
            var list=new List<TodoSubTask>(t.SubTasks.Count+1);
            if(parent is null)
            {
                list.AddRange(t.SubTasks);
                list.Add(sub);
                return t with { IsCollapsed=false,SubTasks=list };
            }
            var desc=Descendants(t,parent.Id);
            int insertAt=t.SubTasks.FindIndex(s=>s.Id==parent.Id)+1;
            while(insertAt<t.SubTasks.Count && desc.Contains(t.SubTasks[insertAt].Id))
                insertAt++;
            for(int idx=0;idx<t.SubTasks.Count;idx++)
            {
                var cur=t.SubTasks[idx];
                list.Add(cur.Id==parent.Id?cur with { IsCollapsed=false }:cur);
            }
            list.Insert(Math.Clamp(insertAt,0,list.Count),sub);
            return t with { IsCollapsed=false,SubTasks=list };
        });
        return sub;
    }
    public bool ToggleTaskCompleted(string taskId)=>Edit(taskId,t=>ToggleCompletion(t,null));
    private static HashSet<string> Descendants(TodoTask task,string id)
    {
        var children=task.SubTasks.ToLookup(s=>s.ParentSubTaskId,s=>s.Id);
        var result=new HashSet<string>();
        var pending=new Stack<string>(children[id]);
        while(pending.TryPop(out var child))
            if(child!=id && result.Add(child))
                foreach(var next in children[child]) pending.Push(next);
        return result;
    }

    public bool ToggleTaskCollapsed(string taskId)=>Edit(taskId,t=>t with {IsCollapsed=!t.IsCollapsed});
    public bool ToggleSubTaskCollapsed(string taskId,string subTaskId)=>Edit(taskId,t=>
        !t.SubTasks.Any(s=>s.Id==subTaskId)?t:t with {SubTasks=t.SubTasks.Select(s=>
            s.Id==subTaskId?s with {IsCollapsed=!s.IsCollapsed}:s).ToList()});

    public bool ToggleSubTaskCompleted(string taskId,string subTaskId)=>Edit(taskId,t=>
        t.SubTasks.Find(s=>s.Id==subTaskId) is {} sub?ToggleCompletion(t,sub):t);

    private static TodoTask ToggleCompletion(TodoTask task,TodoSubTask? sub)
    {
        TodoGoal target=(TodoGoal?)sub??task;
        var descendants=sub is null?task.SubTasks.Select(s=>s.Id).ToHashSet():Descendants(task,sub.Id);
        bool done=!target.IsCompleted;
        var frames=task.CompletionUndo;
        var prior=target.CompletionUndoId is {} id?frames.GetValueOrDefault(id):null;
        string? newFrameId=null;
        if(done && descendants.Count>0)
        {
            newFrameId=Guid.NewGuid().ToString("N");
            var frame=task.SubTasks.Where(s=>descendants.Contains(s.Id)).ToImmutableDictionary(s=>s.Id,
                s=>new TodoUndoState(s.IsCompleted,s.CompletionUndoId));
            frames=frames.Add(newFrameId,frame);
        }
        TodoSubTask Change(TodoSubTask child)
        {
            if(child.Id==sub?.Id)return child with {IsCompleted=done,CompletionUndoId=newFrameId};
            if(!descendants.Contains(child.Id))return child;
            if(done)return child with {IsCompleted=true};
            if(prior?.TryGetValue(child.Id,out var old)==true)
                return child with {IsCompleted=old.Completed,CompletionUndoId=old.UndoId};
            // Restore a legacy root snapshot written by the flat todo service.
            if(sub is null && task.SavedSubTaskCompletion?.TryGetValue(child.Id,out var legacy)==true)
                return child with {IsCompleted=legacy};
            return child;
        }
        var next=task with {CompletionUndo=frames,SubTasks=task.SubTasks.Select(Change).ToList()};
        if(sub is null)next=next with {IsCompleted=done,CompletionUndoId=newFrameId,
            SavedSubTaskCompletion=done?task.SubTasks.ToDictionary(s=>s.Id,s=>s.IsCompleted):null};
        return KeepReferencedFrames(next);
    }

    private static TodoTask KeepReferencedFrames(TodoTask task)
    {
        // Each frame references older frames by ID. Parents can undo intervening edits
        // without embedding duplicate copies of a child's entire undo history.
        var pending=new Stack<string>(task.SubTasks.Select(s=>s.CompletionUndoId).Append(task.CompletionUndoId).OfType<string>());
        var live=new HashSet<string>();
        while(pending.TryPop(out var id))
            if(live.Add(id) && task.CompletionUndo.TryGetValue(id,out var frame))
                foreach(var state in frame.Values)if(state.UndoId is {} nested)pending.Push(nested);
        return task with {CompletionUndo=task.CompletionUndo.RemoveRange(task.CompletionUndo.Keys.Where(id=>!live.Contains(id)))};
    }
    public bool SetPinned(string taskId,bool pinned)=>Edit(taskId,t=>t with { PinnedToHud=pinned });
    private void SaveOrder(List<TodoTask> ordered)=>Save(ordered.Select((t,i)=>t with { SortOrder=i }).ToList());
    public bool MoveTask(string taskId,int delta)
    {
        var next=tasks.Value.OrderBy(t=>t.SortOrder).ToList();
        int from=next.FindIndex(t=>t.Id==taskId);
        if(from<0) return false;
        int to=(int)Math.Clamp((long)from+delta,0,next.Count-1);
        if(from==to) return false;
        var task=next[from]; next.RemoveAt(from); next.Insert(to,task);
        SaveOrder(next);
        return true;
    }
    public bool RemoveTask(string taskId)
    {
        var next=tasks.Value.Where(t=>t.Id!=taskId).OrderBy(t=>t.SortOrder).ToList();
        if(next.Count==tasks.Value.Count) return false;
        SaveOrder(next);
        return true;
    }
    public bool RemoveSubTask(string taskId,string subTaskId)=>Edit(taskId,t=>
    {
        var node=t.SubTasks.Find(s=>s.Id==subTaskId);
        if(node is null) return t;
        var descendants=Descendants(t,node.Id);
        static Dictionary<string,bool>? Forget(Dictionary<string,bool>? saved,string id)
        {
            if(saved is null || !saved.ContainsKey(id)) return saved;
            var copy=new Dictionary<string,bool>(saved); copy.Remove(id); return copy;
        }
        var frames=t.CompletionUndo;
        foreach(var (key,frame) in t.CompletionUndo)
            if(frame.ContainsKey(node.Id))frames=frames.SetItem(key,frame.Remove(node.Id));
        return KeepReferencedFrames(t with {SavedSubTaskCompletion=Forget(t.SavedSubTaskCompletion,node.Id),CompletionUndo=frames,
            SubTasks=t.SubTasks.Where(s=>s.Id!=node.Id).Select(s=>s with {
                Depth=descendants.Contains(s.Id)?s.Depth-1:s.Depth,
                ParentSubTaskId=s.ParentSubTaskId==node.Id?node.ParentSubTaskId:s.ParentSubTaskId}).ToList()});
    });
    public TodoProgressState EvaluateProgress(TodoTask task)=>Evaluate(task);
    public TodoProgressState EvaluateSubTaskProgress(TodoSubTask sub)=>Evaluate(sub);
    private TodoProgressState Evaluate(TodoGoal goal)
    {
        if (goal.MaterialRequirement is { } requirement)
        {
            var stock=RouteInventory();
            if(requirement.Position!=null)
            {
                var step=RecipeTree.Progress(repo,requirement,stock);
                return step==null?new(0,goal.RequiredCount,false,false){RecipeUnavailable=true}:
                    new(step.Owned,step.Needed,step.Owned>=step.Needed,false){Coverage=KnownMaterialCounts.Scope(stock)};
            }
            int? credit=RecipeRoute.Credit(repo,requirement,stock,out int? outstanding);
            int needed=outstanding??goal.RequiredCount;
            return new(credit ?? 0, needed, credit >= needed, false) { RecipeUnavailable = !credit.HasValue,Coverage=KnownMaterialCounts.Scope(stock) };
        }
        if (goal.SelectedRecipe is { } key)
        {
            var item = goal.LinkTarget is { } link ? repo.ResolveLink(link)?.RuntimeData?.Item : null;
            var stock=RouteInventory();
            int count = item == null ? 0 : stock.GetValueOrDefault(item.ItemId);
            return new(count,goal.RequiredCount,count>=goal.RequiredCount,false){RecipeUnavailable=RecipeRoute.Find(item,key)==null,Coverage=KnownMaterialCounts.Scope(stock)};
        }
        bool defeated=goal.TargetNpcId is int id && goal.Icon?.ModFullName is null && progression.CaptureCurrentProgress().Defeated(id);
        if(goal.TargetItemId is not >0 && string.IsNullOrWhiteSpace(goal.TargetModItemFullName))
            return new(0,goal.RequiredCount,defeated,defeated);
        // Plain ingredients and old saves have no RecipeRequirement. Count the
        // same snapshot as the board, including its partial-coverage marker.
        // A normal top-level task, unlike its ingredient list, tracks what
        // the player carries. Do not complete a gear goal with an item at home.
        if(goal is TodoSubTask {Kind:TodoTaskKind.GatherItem} &&
           inventory.ResolveItemId(goal.TargetItemId,goal.TargetModItemFullName) is int type && type>0)
        {
            var stock=RouteInventory();
            int owned=stock.GetValueOrDefault(type);
            var source=stock is KnownMaterialCounts {Breakdown:{} work} && work.Items.ContainsKey(type)?work:null;
            return new(owned,goal.RequiredCount,defeated || owned>=goal.RequiredCount,defeated)
            {
                Coverage=KnownMaterialCounts.Scope(stock),
                Source=source,SourceItem=source==null?0:type
            };
        }
        int personal=inventory.GetOwnedCount(goal.TargetItemId,goal.TargetModItemFullName);
        return new(personal,goal.RequiredCount,defeated || personal>=goal.RequiredCount,defeated);
    }
    public TodoHudLayout LoadHudLayout()
    {
        try
        {
            return File.Exists(layoutPath)
                ? JsonSerializer.Deserialize<TodoHudLayout>(File.ReadAllText(layoutPath),WikiBundles.Json) ?? new() : new();
        }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException)
        {
            warn?.Invoke("Could not read the task HUD layout: "+ex.Message);
            return new();
        }
    }
    public void SaveHudLayout(TodoHudLayout layout)
    {
        if(!float.IsFinite(layout.AnchorX) || !float.IsFinite(layout.AnchorY)) throw new ArgumentOutOfRangeException(nameof(layout));
        WikiFiles.WriteJson(layoutPath,layout with {AnchorX=Math.Clamp(layout.AnchorX,0,1),AnchorY=Math.Clamp(layout.AnchorY,0,1)});
        Changed?.Invoke();
    }
}
