using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests : IDisposable
{
    private readonly string root=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"sandbox-"+Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<(int,int)> slots=[];
    private long time;
    private readonly Dictionary<int,bool> defeated=[];
    private readonly WikiRepository repo;
    private readonly InventorySnapshotProvider inventory;
    private readonly ProgressionAdvisor advisor;
    private readonly TodoService todos;
    private readonly PlannerService planner;

    private static WikiRecipe Recipe(int id,int output,params (int Item,int Count)[] inputs)=>
        new(id,id,output,inputs.Select(i=>new Ingredient(i.Item,i.Count,[])).ToList(),[],[]);
    private static WikiEntry Item(int id,string name,string? full=null,params WikiRecipe[] recipes)=>new()
    {
        Id="item:"+(full??id.ToString()),Title=name,Kind=WikiEntryKind.Item,
        PrimaryIcon=new(WikiIconKind.Item,full is null?id:null,full,id),
        RuntimeData=new(Item:new(id,full is null?"Terraria":"Example",0,"",0,0,0,0,0,0,[],recipes.ToList(),[],[],null,[]))
    };

    public TodoPlannerTests()
    {
        // Recipe 1 yields two units. A repeated ingredient and reverse recipe test quantity and cycle handling.
        repo=new([Item(1,"目标",null,Recipe(1,2,(2,2),(2,1),(3,1)),Recipe(1,1,(4,99))),
                  Item(2,"中间件",null,Recipe(2,1,(4,2),(1,1))),Item(3,"木材"),Item(4,"矿石"),
                  Item(100,"模组物品","Example/Ingot"),new WikiEntry{Id="eye",Title="克苏鲁之眼",Kind=WikiEntryKind.Boss,PrimaryIcon=new(WikiIconKind.Npc,4)}]);
        inventory=new(()=>slots,name=>name=="Example/Ingot"?100:null,()=>time);
        advisor=new(repo,()=>new(ProgressionStageId.PreBoss,false,defeated,true));
        todos=new(root,repo,inventory,advisor); planner=new(root,repo,todos);
        todos.SelectWorld("world-A"); planner.SelectWorld("world-A");
    }
    public void Dispose()=>Directory.Delete(root,true);

    [Fact]
    public void PossessionIsASnapshotAndCompletionIsAlwaysManual()
    {
        var item=todos.AddItemTask(4,5);
        slots.AddRange([(4,2),(4,3),(4,0),(0,99)]);
        Assert.Equal(new(5,5,true,false),todos.EvaluateProgress(item));
        slots.Clear(); time+=499;
        Assert.Equal(5,todos.EvaluateProgress(item).OwnedCount);
        time++;
        Assert.Equal(new(0,5,false,false),todos.EvaluateProgress(item));
        slots.Add((4,5)); time+=500;
        Assert.Equal(5,todos.EvaluateProgress(item).OwnedCount);
        Assert.False(todos.GetTasks().Single().IsCompleted);
        todos.ToggleTaskCompleted(item.Id);
        slots.Clear(); time+=500;
        Assert.False(todos.EvaluateProgress(item).IsReady);
        Assert.True(todos.GetTasks().Single().IsCompleted);
        var boss=todos.AddBossTask(4);
        defeated[4]=true;
        Assert.Equal(new(0,1,true,true),todos.EvaluateProgress(boss));
        Assert.False(todos.GetTasks().Single(t=>t.Id==boss.Id).IsCompleted);
    }

    [Fact]
    public void RecipeOutputQuantityAndSubtasksAreIndependent()
    {
        var task=todos.AddItemTask(1,3,true);
        Assert.Equal(new[]{(2,6),(3,2)},task.SubTasks.Select(s=>(s.TargetItemId!.Value,s.RequiredCount)));
        var sub=task.SubTasks[0];
        slots.Add((2,6)); Assert.True(todos.EvaluateSubTaskProgress(sub).IsReady);
        Assert.True(todos.ToggleSubTaskCompleted(task.Id,sub.Id));
        Assert.False(todos.GetTasks().Single().IsCompleted);
        var step=todos.AddSubTask(task.Id,"挑战",npcId:4)!;
        defeated[4]=true; Assert.True(todos.EvaluateSubTaskProgress(step).BossDefeated);
        Assert.True(todos.RemoveSubTask(task.Id,step.Id));
        Assert.Null(todos.AddSubTask("missing","无"));
        task.SubTasks.Clear();
        Assert.Equal(2,todos.GetTasks().Single().SubTasks.Count);
    }

    [Fact]
    public void ModItemsUseFullNameAcrossLoadOrderChanges()
    {
        var task=todos.AddItemTask(100,4);
        Assert.Equal("Example/Ingot",task.TargetModItemFullName);
        var moved=new InventorySnapshotProvider(()=>new[]{(101,4),(100,20)},name=>name=="Example/Ingot"?101:null);
        Assert.Equal(4,moved.GetOwnedCount(task.TargetItemId,task.TargetModItemFullName));
        Assert.Equal(0,moved.GetOwnedCount(100,"Removed/Item"));
        slots.Add((100,4));
        Assert.True(todos.EvaluateProgress(task with {TargetItemId=null}).IsReady);
    }

    [Fact]
    public void TasksHudAndWorldPersistenceHaveSeparateScopes()
    {
        int events=0;todos.Changed+=()=>events++;
        var a=todos.AddCustomTask("收集","备注",pinToHud:false);
        var b=todos.AddCustomTask("探索",link:new(EntryId:"eye"));
        Assert.Equal(TodoTaskKind.VisitPage,b.Kind);
        Assert.True(todos.SetPinned(a.Id,true));
        Assert.True(todos.MoveTask(b.Id,-20));
        Assert.Equal(new[]{b.Id,a.Id},todos.GetPinnedTasks().Select(t=>t.Id));
        var layout=new TodoHudLayout(true,.3f,.7f,true);
        todos.SaveHudLayout(layout);
        Assert.Equal(5,events);
        todos.SelectWorld("world-B");
        Assert.Empty(todos.GetTasks()); Assert.Equal(layout,todos.LoadHudLayout());
        todos.AddItemTask(3); todos.SelectWorld(null);
        Assert.Empty(todos.GetPinnedTasks());
        Assert.Throws<InvalidOperationException>(()=>todos.AddCustomTask("无存档"));
        var fresh=new TodoService(root,repo,inventory,advisor); fresh.SelectWorld("world-A");
        Assert.Equal("备注",fresh.GetTasks()[1].Note);
        Assert.True(fresh.RemoveTask(b.Id)); Assert.Equal(0,fresh.GetTasks()[0].SortOrder);
        fresh.SelectWorld("world-B"); Assert.Equal(3,fresh.GetTasks().Single().TargetItemId);
        Assert.Empty(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories));
    }

    [Fact]
    public void TreeRespectsDepthBudgetDirectionCyclesAndOccupiedCards()
    {
        planner.AddNode("已有卡片",80,80);
        var nodes=planner.GenerateRecipeTree(1);
        Assert.Equal(4,nodes.Count);
        var board=planner.CurrentBoard;
        Assert.Equal(3,board.Edges.Count);
        foreach(var edge in board.Edges)
        {
            var material=nodes.Single(n=>n.Id==edge.FromNodeId);
            var parent=nodes.Single(n=>n.Id==edge.ToNodeId);
            Assert.True(material.X<parent.X);
        }
        Assert.Equal(6,nodes.Single(n=>n.ItemId==4).Count);
        planner.GenerateRecipeTree(1,maxDepth:1,maxNodes:2);
        Assert.Single(planner.GenerateRecipeTree(1,maxDepth:0));
        Assert.Empty(planner.GenerateRecipeTree(1,maxNodes:0));
        var all=planner.CurrentBoard.Nodes;
        for(int i=0;i<all.Count;i++) foreach(var n in all.Skip(i+1))
            Assert.True(Math.Abs(all[i].X-n.X)>=230 || Math.Abs(all[i].Y-n.Y)>=86);
    }

    [Fact]
    public void BoardCrudViewportAndConversionsSurviveReopen()
    {
        var n=planner.AddNode("自定义名称",1,2,itemId:1,count:3,note:"准备好材料");
        var boss=planner.AddNode("挑战",3,4,npcId:4);
        Assert.Null(planner.AddEdge(n.Id,n.Id));
        Assert.Null(planner.AddEdge("no",n.Id));
        var edge=planner.AddEdge(n.Id,boss.Id,"然后")!;
        Assert.Null(planner.AddEdge(n.Id,boss.Id));
        Assert.True(planner.RemoveEdge(edge.Id));
        planner.AddEdge(n.Id,boss.Id);
        Assert.Equal(PlannerNodeStatus.InProgress,planner.CycleNodeStatus(n.Id));
        Assert.Equal(PlannerNodeStatus.Done,planner.CycleNodeStatus(n.Id));
        Assert.Equal(PlannerNodeStatus.Pending,planner.CycleNodeStatus(n.Id));
        Assert.True(planner.UpdateNode(n.Id,note:"用于联机",status:PlannerNodeStatus.Done));
        planner.MoveNode(n.Id,200,100); planner.SetViewport(24,-12,1.25f);
        var task=planner.SendNodeToTodo(n.Id,true)!;
        Assert.Equal(("自定义名称","用于联机",3,true),(task.Title,task.Note,task.RequiredCount,task.PinnedToHud));
        Assert.Equal(2,task.SubTasks.Count); Assert.False(task.IsCompleted);
        Assert.Equal(TodoTaskKind.DefeatBoss,planner.SendNodeToTodo(boss.Id)!.Kind);
        var custom=planner.AddNode("物资清单",500,500,note:"手动检查");
        Assert.Equal(TodoTaskKind.Custom,planner.SendNodeToTodo(custom.Id)!.Kind);
        planner.SelectWorld("world-B"); Assert.Empty(planner.CurrentBoard.Nodes);
        planner.SelectWorld("world-A");
        Assert.Equal((24f,-12f,1.25f),(planner.CurrentBoard.ViewOffsetX,planner.CurrentBoard.ViewOffsetY,planner.CurrentBoard.Zoom));
        Assert.Equal(200,planner.CurrentBoard.Nodes.Single(item=>item.Id==n.Id).X);
        Assert.True(planner.RemoveNode(boss.Id)); Assert.Empty(planner.CurrentBoard.Edges);
        planner.CurrentBoard.Nodes.Clear(); Assert.Equal(2,planner.CurrentBoard.Nodes.Count);
        planner.ClearBoard(); Assert.Empty(planner.CurrentBoard.Nodes);
    }

    [Fact]
    public void LegacyAndStyledEdgesPersistWithEditableNodes()
    {
        var a=planner.AddNode("甲",0,0);
        var b=planner.AddNode("乙",200,0);
        var old=planner.AddEdge(a.Id,b.Id,"前置")!;
        Assert.Equal(PlannerEdgeStyle.Arrow,old.Style);
        var path=Assert.Single(Directory.GetFiles(Path.Combine(root,"Saves"),"*_planner.json"));
        // Write the shape used before workspaces existed, including a pre-style edge.
        var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["boards"]![0]!;
        json["edges"]![0]!.AsObject().Remove("style");
        File.WriteAllText(path,json.ToJsonString());
        planner.SelectWorld("world-A");
        Assert.Equal(PlannerEdgeStyle.Arrow,Assert.Single(planner.CurrentBoard.Edges).Style);
        int changes=0; planner.Changed+=()=>changes++;
        Assert.Null(planner.AddStyledEdge(a.Id,b.Id,PlannerEdgeStyle.Plain));
        Assert.Null(planner.AddStyledEdge(a.Id,a.Id,PlannerEdgeStyle.Plain));
        Assert.Null(planner.AddStyledEdge(a.Id,"missing",PlannerEdgeStyle.Plain));
        var plain=planner.AddStyledEdge(b.Id,a.Id,PlannerEdgeStyle.Plain,"关联")!;
        Assert.True(planner.SetEdgeStyle(old.Id,PlannerEdgeStyle.Plain));
        Assert.False(planner.SetEdgeStyle(old.Id,PlannerEdgeStyle.Plain));
        Assert.False(planner.SetEdgeStyle("missing",PlannerEdgeStyle.Arrow));
        Assert.True(planner.SetEdgeStyle(plain.Id,PlannerEdgeStyle.Arrow));
        Assert.True(planner.UpdateNode(a.Id,"新标题","新备注"));
        Assert.Equal(4,changes);
        planner.SelectWorld("world-A");
        var board=planner.CurrentBoard;
        Assert.Equal(("新标题","新备注"),(board.Nodes[0].Title,board.Nodes[0].Note));
        Assert.Equal((old.Id,"前置",PlannerEdgeStyle.Plain),(board.Edges[0].Id,board.Edges[0].Label,board.Edges[0].Style));
        Assert.Equal(PlannerEdgeStyle.Arrow,board.Edges[1].Style);
        Assert.Throws<ArgumentOutOfRangeException>(()=>planner.SetEdgeStyle(old.Id,(PlannerEdgeStyle)99));
    }

    [Fact]
    public void LegacyBoardMigratesOnEditAndMultipleBoardsStayWorldScoped()
    {
        var n=planner.AddNode("旧节点",4,5,note:"旧备注");
        planner.SetViewport(11,22,.75f);
        var first=planner.ActiveBoardId;
        var path=Assert.Single(Directory.GetFiles(Path.Combine(root,"Saves"),"*_planner.json"));
        var legacy=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["boards"]![0]!;
        var oldNode=legacy["nodes"]![0]!.AsObject();
        oldNode.Remove("noteOffsetX"); oldNode.Remove("noteOffsetY"); oldNode.Remove("savedChildStatuses");
        File.WriteAllText(path,legacy.ToJsonString());
        planner.SelectWorld("world-A");
        Assert.Equal(first,planner.ActiveBoardId); Assert.Single(planner.Boards);
        Assert.Equal((0f,74f),(planner.CurrentBoard.Nodes[0].NoteOffsetX,planner.CurrentBoard.Nodes[0].NoteOffsetY));
        Assert.True(planner.MoveNodeNote(n.Id,-30,96)); planner.MoveNode(n.Id,100,200);
        var second=planner.CreateBoard("备用",false);
        Assert.Equal(first,planner.ActiveBoardId);
        Assert.True(planner.RenameBoard(second.Id,"探索")); Assert.True(planner.SwitchBoard(second.Id));
        planner.AddNode("仅二板",1,3); planner.SetViewport(1,2,.25f);
        planner.SelectWorld("world-B"); Assert.Single(planner.Boards); Assert.Empty(planner.CurrentBoard.Nodes);
        planner.SelectWorld("world-A"); Assert.Equal(second.Id,planner.ActiveBoardId); Assert.Equal("探索",planner.CurrentBoard.Name);
        Assert.True(planner.SwitchBoard(first));
        var old=Assert.Single(planner.CurrentBoard.Nodes);
        Assert.Equal((100f,200f,-30f,96f),(old.X,old.Y,old.NoteOffsetX,old.NoteOffsetY));
        Assert.Equal((11f,22f,.75f),(planner.CurrentBoard.ViewOffsetX,planner.CurrentBoard.ViewOffsetY,planner.CurrentBoard.Zoom));
        Assert.True(planner.DeleteBoard(first)); Assert.Equal(second.Id,planner.ActiveBoardId);
        Assert.True(planner.DeleteBoard(second.Id)); Assert.Single(planner.Boards); Assert.Empty(planner.CurrentBoard.Nodes);
        string fallback=planner.ActiveBoardId; Assert.NotEqual(second.Id,fallback);
        planner.SelectWorld("world-A"); Assert.Equal(fallback,planner.ActiveBoardId);
        Assert.False(planner.DeleteBoard("missing")); Assert.False(planner.SwitchBoard("missing"));
    }

    [Fact]
    public void PasteAllocatesFreshIdsAvoidsOccupiedNodesAndCommitsAtomically()
    {
        var original=planner.ActiveBoardId;
        var occupied=planner.AddNode("已有",80,80);
        PlannerImportNode[] nodes=[new("a","材料",null,null,ItemId:3,Count:2,Note:"准备两件"),
            new("b","查阅",null,new(EntryId:"eye")),new("c","目标",null,null,NpcId:4)];
        PlannerImportEdge[] edges=[new("a","b",Label:"前置"),new("b","c",PlannerEdgeStyle.Plain,"关联")];
        int changes=0; planner.Changed+=()=>changes++;
        var placed=planner.PasteSubgraph(nodes,edges,80,80);
        Assert.Equal(1,changes); Assert.Equal(4,planner.CurrentBoard.Nodes.Count);
        Assert.Equal(placed[0].X,placed[1].X);
        Assert.Equal(placed[1].Y+200,placed[0].Y);
        Assert.True(placed[1].Y>=occupied.Y+68);
        Assert.Equal(placed[1].X+230,placed[2].X);
        Assert.Equal((3,2,"准备两件"),(placed[0].ItemId,placed[0].Count,placed[0].Note));
        Assert.Equal(4,placed[1].NpcId);
        var links=planner.CurrentBoard.Edges;
        Assert.Equal((placed[0].Id,placed[1].Id,"前置"),(links[0].FromNodeId,links[0].ToNodeId,links[0].Label));
        Assert.Equal(PlannerEdgeStyle.Plain,links[1].Style);
        var path=Assert.Single(Directory.GetFiles(Path.Combine(root,"Saves")));
        var before=File.ReadAllBytes(path);
        Assert.Throws<ArgumentException>(()=>planner.CreateBoardFromSubgraph("坏图",nodes,[new("a","unknown")]));
        Assert.Throws<ArgumentException>(()=>planner.PasteSubgraph([nodes[0],nodes[0]],[],0,0));
        Assert.Throws<ArgumentException>(()=>planner.PasteSubgraph(nodes,[new("a","a")],0,0));
        Assert.Equal(before,File.ReadAllBytes(path)); Assert.Equal(1,changes);
        var fresh=planner.CreateBoardFromSubgraph("探索链",nodes,edges,false);
        Assert.Equal(2,changes); Assert.Equal(fresh.Id,planner.ActiveBoardId); Assert.Equal(3,fresh.Nodes.Count);
        Assert.Equal(new[]{80f,310f,310f},fresh.Nodes.Select(n=>n.X));
        Assert.Equal(new[]{80f,80f,280f},fresh.Nodes.Select(n=>n.Y));
        Assert.Empty(fresh.Nodes.Select(n=>n.Id).Intersect(placed.Select(n=>n.Id)));
        planner.SelectWorld("world-A"); Assert.Equal(fresh.Id,planner.ActiveBoardId);
        planner.SwitchBoard(original); Assert.Equal(4,planner.CurrentBoard.Nodes.Count);
    }

    [Fact]
    public void CascadingParentRemembersOriginalStatesAcrossReloadAndGraphEdits()
    {
        var parent=planner.AddNode("父",0,0); var part=planner.AddNode("进行中",0,0);
        var done=planner.AddNode("原已完成",0,0); var leaf=planner.AddNode("叶",0,0);
        var related=planner.AddNode("普通关联",0,0);
        planner.UpdateNode(part.Id,status:PlannerNodeStatus.InProgress);
        planner.UpdateNode(done.Id,status:PlannerNodeStatus.Done);
        planner.AddEdge(part.Id,parent.Id); planner.AddEdge(done.Id,parent.Id);
        planner.AddEdge(leaf.Id,part.Id); planner.AddEdge(leaf.Id,done.Id); planner.AddEdge(parent.Id,leaf.Id);
        planner.AddStyledEdge(related.Id,parent.Id,PlannerEdgeStyle.Plain);
        planner.CycleNodeStatus(parent.Id); planner.CycleNodeStatus(parent.Id);
        var state=planner.CurrentBoard.Nodes.ToDictionary(n=>n.Id);
        Assert.Equal(3,state[parent.Id].SavedChildStatuses!.Count);
        Assert.False(state[parent.Id].SavedChildStatuses!.ContainsKey(parent.Id));
        Assert.Equal(PlannerNodeStatus.Pending,state[related.Id].Status);
        Assert.All(new[]{parent.Id,part.Id,done.Id,leaf.Id},id=>Assert.Equal(PlannerNodeStatus.Done,state[id].Status));
        state[parent.Id].SavedChildStatuses!.Clear();
        planner.SelectWorld("world-A"); Assert.Equal(3,planner.CurrentBoard.Nodes[0].SavedChildStatuses!.Count);
        planner.SetNodeStatusWithCascade(part.Id,PlannerNodeStatus.Pending);
        Assert.Equal(PlannerNodeStatus.Done,planner.CurrentBoard.Nodes[0].Status);
        planner.CycleNodeStatus(parent.Id);
        state=planner.CurrentBoard.Nodes.ToDictionary(n=>n.Id);
        Assert.Null(state[parent.Id].SavedChildStatuses);
        Assert.Equal(PlannerNodeStatus.InProgress,state[part.Id].Status);
        Assert.Equal(PlannerNodeStatus.Done,state[done.Id].Status);
        Assert.Equal(PlannerNodeStatus.Pending,state[leaf.Id].Status);
        planner.UpdateNode(parent.Id,"改名",status:PlannerNodeStatus.Done);
        planner.RemoveNode(leaf.Id);
        planner.UpdateNode(parent.Id,status:PlannerNodeStatus.InProgress);
        Assert.DoesNotContain(planner.CurrentBoard.Nodes,n=>n.Id==leaf.Id);
    }

    [Fact]
    public void CompletedTaskRestoresOnlyRememberedRemainingSteps()
    {
        var t=todos.AddCustomTask("父");
        var a=todos.AddSubTask(t.Id,"原完成")!; var b=todos.AddSubTask(t.Id,"原未完成")!;
        var c=todos.AddSubTask(t.Id,"待删")!;
        todos.ToggleSubTaskCompleted(t.Id,a.Id); todos.ToggleTaskCompleted(t.Id);
        var all=todos.GetTasks().Single();
        Assert.All(all.SubTasks,s=>Assert.True(s.IsCompleted)); Assert.Equal(3,all.SavedSubTaskCompletion!.Count);
        all.SavedSubTaskCompletion!.Clear(); todos.SelectWorld("world-A");
        todos.RemoveSubTask(t.Id,c.Id); var extra=todos.AddSubTask(t.Id,"新增")!;
        todos.ToggleSubTaskCompleted(t.Id,extra.Id); todos.ToggleSubTaskCompleted(t.Id,a.Id);
        Assert.True(todos.GetTasks().Single().IsCompleted);
        todos.ToggleTaskCompleted(t.Id); todos.SelectWorld("world-A");
        var final=todos.GetTasks().Single(); Assert.Null(final.SavedSubTaskCompletion);
        Assert.Equal(new[]{true,false,true},final.SubTasks.Select(s=>s.IsCompleted));
        Assert.Equal(b.Id,final.SubTasks[1].Id);
    }

    [Fact]
    public void FailedWriteAndDamagedWorldCannotClobberData()
    {
        var folder=Path.Combine(root,"Saves");
        File.WriteAllText(folder,"write blocker");
        Assert.ThrowsAny<IOException>(()=>todos.AddCustomTask("不会被保留"));
        Assert.Empty(todos.GetTasks()); File.Delete(folder);
        todos.AddCustomTask("原有"); string file=Assert.Single(Directory.GetFiles(folder));
        File.WriteAllText(file,"{broken"); todos.SelectWorld("world-A");
        Assert.Throws<InvalidOperationException>(()=>todos.AddCustomTask("覆盖"));
        Assert.Equal("{broken",File.ReadAllText(file));
    }
}
