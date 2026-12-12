using System.Text.Json;

namespace TerrariaInGameWiki;

internal sealed class AiPlanParser
{
    private readonly IWikiRepository repository;
    private readonly IWikiSearchEngine search;
    private readonly ILookup<string,WikiEntry> names;

    internal AiPlanParser(IWikiRepository repository,IWikiSearchEngine search)
    {
        this.repository=repository;
        this.search=search;
        names=repository.GetAllSummaries().SelectMany(entry=>entry.Aliases.Append(entry.Title).Append(entry.EnglishTitle)
            .Where(s=>!string.IsNullOrWhiteSpace(s)).Select(s=>Pinyin.Key(s)).Distinct()
            .Select(name=>(name,entry))).ToLookup(pair=>pair.name,pair=>pair.entry);
    }

    internal WikiEntry? ResolveExact(string title)=>Exact(Pinyin.Key(title));

    private WikiEntry? Exact(string key)
    {
        if(key.Length==0) return null;
        var exact=names[key].ToArray();
        if(exact.Length==1) return exact[0];
        if(exact.Length>1)
        {
            static int Priority(WikiEntry e,string qKey)
            {
                bool titleExact=Pinyin.Key(e.Title)==qKey;
                bool hasIcon=e.PrimaryIcon is {Kind:not WikiIconKind.None};
                bool vanilla=string.Equals(e.SourceMod,"Terraria",StringComparison.OrdinalIgnoreCase);
                int kindRank=e.Kind switch
                {
                    WikiEntryKind.Item=>40,
                    WikiEntryKind.Boss=>35,
                    WikiEntryKind.Npc=>30,
                    WikiEntryKind.Tile=>20,
                    WikiEntryKind.Buff=>15,
                    _=>5
                };
                return (hasIcon?100:0)+(titleExact?50:0)+kindRank+(vanilla?8:0);
            }
            var ranked=exact.Select(e=>(Entry:e,Score:Priority(e,key))).OrderByDescending(x=>x.Score).ToArray();
            if(ranked[0].Score>ranked[1].Score) return ranked[0].Entry;
            return null;
        }
        return null;
    }

    internal WikiEntry? Resolve(string title)
    {
        string key=Pinyin.Key(title);
        if(key.Length==0 || names.Contains(key))return Exact(key);
        // The standard search scores a single term >=90 only for exact names, aliases or IDs.
        // Names and aliases were indexed above; raw numeric/entity IDs are not title bindings.
        if(search is WikiSearchEngine && !title.Any(char.IsWhiteSpace))return null;
        var hits=search.Search(title,limit:2);
        if(hits.Count==0 || hits[0].Score<90 || hits.Count>1 && hits[1].Score>=90 ||
            Pinyin.Key(hits[0].EntryId)==key) return null;
        return repository.GetById(hits[0].EntryId);
    }

    private static string Field(JsonElement value,string field) =>
        value.ValueKind==JsonValueKind.Object && value.TryGetProperty(field,out var v) && v.ValueKind==JsonValueKind.String
            ? v.GetString()!.Trim() : "";

    private static IEnumerable<JsonElement> ArrayField(JsonElement value,string field,int limit) =>
        value.ValueKind==JsonValueKind.Object && value.TryGetProperty(field,out var list) && list.ValueKind==JsonValueKind.Array
            ? list.EnumerateArray().Take(limit) : [];

    private static string Title(JsonElement value) =>
        value.ValueKind==JsonValueKind.String ? value.GetString()!.Trim() : Field(value,"title");

    private T Bind<T>(T goal,JsonElement source) where T:AiProposedGoal
    {
        var entry=Resolve(goal.Title);
        int count=1;
        if(source.ValueKind==JsonValueKind.Object && (source.TryGetProperty("required_count",out var number) ||
            source.TryGetProperty("count",out number)) && number.ValueKind==JsonValueKind.Number && number.TryGetInt32(out int parsed))
            count=Math.Max(1,parsed);
        return BindEntry(goal with {Note=Field(source,"note"),RequiredCount=count},entry);
    }

    internal T Refresh<T>(T goal) where T:AiProposedGoal =>
        BindEntry(goal,goal.ResolvedEntryId is {} id?repository.GetById(id):null);

    internal PlannerBoard BuildBoard(PlannerService destination,AiPlanProposal plan)
    {
        var nodes=plan.Nodes.Select(Refresh).Select(n=>new PlannerImportNode(n.LocalKey,n.Title,n.Icon,n.LinkTarget,
            n.ItemId,n.NpcId,n.RequiredCount,n.Note)).ToArray();
        var edges=plan.Nodes.Where(n=>n.ParentKey!=null).Select(n=>new PlannerImportEdge(n.LocalKey,n.ParentKey!)).ToArray();
        return destination.CreateBoardFromSubgraph(plan.ProposalId,plan.BoardTitle,nodes,edges);
    }

    private static T BindEntry<T>(T goal,WikiEntry? entry) where T:AiProposedGoal
    {
        return goal with {ResolvedEntryId=entry?.Id,
            Icon=entry?.PrimaryIcon,LinkTarget=entry is null ? null : GoalEntities.Link(entry),
            ItemId=entry?.Kind==WikiEntryKind.Item ? entry.PrimaryIcon?.ResolvedId : null,
            NpcId=entry?.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss ? entry.PrimaryIcon?.ResolvedId : null};
    }

    private IReadOnlyList<AiProposedSubTask> ReadSubTasks(JsonElement todo)
    {
        var steps=new Dictionary<string,AiProposedSubTask>(StringComparer.Ordinal);
        var order=new List<string>();
        void Read(JsonElement owner,string? nestedParent)
        {
            foreach(var value in ArrayField(owner,"sub_tasks",128).Concat(ArrayField(owner,"subtasks",128)))
            {
                if(steps.Count>=128) return;
                var title=Title(value);
                if(title.Length==0) continue;
                string key=Field(value,"local_key");
                if(key.Length==0) key=Field(value,"key");
                if(key.Length==0) key=Guid.NewGuid().ToString("N");
                if(steps.ContainsKey(key)) continue;
                string parent=Field(value,"parent_key");
                steps[key]=Bind(new AiProposedSubTask {Title=title,LocalKey=key,ParentKey=nestedParent??parent},value);
                order.Add(key);
                Read(value,key);
            }
        }
        Read(todo,null);
        var forest=TodoForest.Build(order,steps.Values.Where(s=>!string.IsNullOrEmpty(s.ParentKey)).Select(s=>(s.LocalKey,s.ParentKey!)));
        return forest.Nodes.Select(n=>steps[n.Id] with {ParentKey=n.Parent,Depth=n.Depth}).ToArray();
    }

    private List<AiProposedTodo> ReadTodos(JsonElement json)
    {
        var parts=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        var keys=new List<string>();
        foreach(var part in ArrayField(json,"todos",64))
        {
            if(Title(part).Length==0)continue;
            var key=Field(part,"local_key");
            if(key.Length==0)key=Field(part,"key");
            if(key.Length==0)key=Guid.NewGuid().ToString("N");
            if(parts.TryAdd(key,part))keys.Add(key);
        }
        var forest=TodoForest.Build(keys,keys.Select(key=>(key,Field(parts[key],"parent_key"))));
        var todos=new List<AiProposedTodo>();
        var ids=new Dictionary<string,string>();
        var steps=new List<AiProposedSubTask>();
        foreach(var (key,parent,level) in forest.Nodes)
        {
            var part=parts[key];
            string? attach=null;
            if(parent is null)
            {
                steps=[];
                todos.Add(Bind(new AiProposedTodo {Title=Title(part),SubTasks=steps},part));
            }
            else
            {
                attach=Guid.NewGuid().ToString("N");
                var step=Bind(new AiProposedSubTask {Title=Title(part),LocalKey=attach,
                    ParentKey=ids.GetValueOrDefault(parent),Depth=level-1},part);
                steps.Add(step);ids[key]=attach;
            }
            // Key names in two nested sub_tasks arrays are local to their respective owners.
            var localIds=new Dictionary<string,string>();
            foreach(var step in ReadSubTasks(part))
            {
                var id=Guid.NewGuid().ToString("N");
                localIds.Add(step.LocalKey,id);
                steps.Add(step with {LocalKey=id,Depth=step.Depth+level-1,
                    ParentKey=step.ParentKey is null?attach:localIds[step.ParentKey]});
            }
        }
        return todos;
    }

    private AiPlanProposal? ReadPlan(JsonElement json,string world)
    {
        var nodes=new List<AiProposedNode>();
        var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var part in ArrayField(json,"nodes",128))
        {
            var title=Title(part);
            if(title.Length==0) continue;
            string key=Field(part,"local_key");
            if(key.Length==0) key=Field(part,"key");
            if(key.Length==0) key=Guid.NewGuid().ToString("N");
            if(!keys.Add(key)) continue;
            nodes.Add(Bind(new AiProposedNode {Title=title,LocalKey=key,ParentKey=Field(part,"parent_key")},part));
        }

        // Process in proposal order. If an edge would close a loop, discard just that edge.
        var parents=new Dictionary<string,string>(StringComparer.Ordinal);
        for(int i=0;i<nodes.Count;i++)
        {
            var node=nodes[i];
            var parent=node.ParentKey;
            if(parent is not null && keys.Contains(parent))
            {
                var ancestor=parent;
                while(parents.TryGetValue(ancestor,out var next)) ancestor=next;
                if(ancestor!=node.LocalKey) { parents[node.LocalKey]=parent; continue; }
            }
            nodes[i]=node with {ParentKey=null};
        }

        var todos=ReadTodos(json);
        if(nodes.Count+todos.Count==0) return null;
        string name=Field(json,"board_title");
        return new(name.Length==0?"行动规划":name,nodes,todos){WorldKey=world};
    }

    internal static (string Text,string Payload) SplitPayload(string content)
    {
        string text=content.Trim(),payload="";
        int fence=text.LastIndexOf("```",StringComparison.Ordinal);
        if(fence>=0)
        {
            int first=text.LastIndexOf("```",Math.Max(0,fence-1),StringComparison.Ordinal);
            if(first<0 || first==fence) first=fence;
            int start=first+3;
            payload=(first==fence?text[start..]:text[start..fence]).Trim();
            if(payload.StartsWith("json",StringComparison.OrdinalIgnoreCase)) payload=payload[4..].TrimStart();
            text=(text[..first]+(fence>first?text[(fence+3)..]:"")).Trim();
        }
        else
        {
            // Find the opening brace of the trailing object, allowing nested strings containing braces.
            int end=text.Length-1,depth=0;
            bool quoted=false;
            if(end>=0 && text[end]=='}')
            {
                for(int i=end;i>=0;i--)
                {
                    char c=text[i];
                    if(c=='"')
                    {
                        int j=i-1;
                        while(j>=0 && text[j]=='\\') j--;
                        if((i-1-j)%2==0) quoted=!quoted;
                    }
                    if(quoted) continue;
                    if(c=='}') depth++;
                    if(c=='{' && --depth==0) { payload=text[i..]; text=text[..i].TrimEnd(); break; }
                }
            }
            if(payload.Length==0)
            {
                int start=text.IndexOf('{');
                if(start>=0 && text[(start+1)..].TrimStart().StartsWith('"'))
                { payload=text[start..]; text=text[..start].TrimEnd(); }
            }
        }
        return (text,payload);
    }

    internal AiAssistantTurn Parse(string content,string world)
    {
        var (text,payload)=SplitPayload(content);
        if(payload.Length>0)
        {
            try
            {
                using var document=JsonDocument.Parse(payload);
                var json=document.RootElement;
                if(json.ValueKind!=JsonValueKind.Object) throw new JsonException();
                var options=ArrayField(json,"quick_replies",32).Where(x=>x.ValueKind==JsonValueKind.String)
                    .Select(x=>x.GetString()!.Trim()).Where(s=>s.Length>0).Distinct().Take(5).ToArray();
                var plan=ReadPlan(json,world);
                return new(true,null,text.Length>0?text:plan is not null?"方案已生成，请预览后选择是否应用。":"请选择下一步。",options,plan);
            }
            catch(JsonException) { if(text.Length==0) text="未能识别方案格式，请让助手重新生成。"; }
        }
        return new(true,null,text,[],null);
    }
}
