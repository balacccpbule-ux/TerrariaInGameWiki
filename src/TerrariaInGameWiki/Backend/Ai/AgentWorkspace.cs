using System.Text.Json;

namespace TerrariaInGameWiki;

internal sealed class ToolArgs(JsonElement json)
{
    internal bool Has(string key)=>json.ValueKind==JsonValueKind.Object && json.TryGetProperty(key,out _);
    internal string? Text(string k,bool required=false,int max=400)
    {
        if(!Has(k)){if(required)throw new ArgumentException("缺少参数 "+k);return null;}
        var el=json.GetProperty(k);
        if(el.ValueKind!=JsonValueKind.String || el.GetString()!.Length>max || required && string.IsNullOrWhiteSpace(el.GetString()))
            throw new ArgumentException("文本参数无效："+k);
        return el.GetString()!.Trim();
    }
    internal string Id(string k)=>Text(k,true,180)!;
    internal bool Bool(string k,bool def=false)=>!Has(k)?def:json.GetProperty(k).ValueKind switch {
        JsonValueKind.True=>true,JsonValueKind.False=>false,_=>throw new ArgumentException("布尔参数无效："+k)};
    internal int Int(string k,int def,int min,int max)
    {
        if(!Has(k))return def;
        if(json.GetProperty(k).ValueKind!=JsonValueKind.Number || !json.GetProperty(k).TryGetInt32(out int n) || n<min || n>max)
            throw new ArgumentException("整数超出范围："+k);
        return n;
    }
    internal float Number(string k,float def)
    {
        if(!Has(k))return def;var e=json.GetProperty(k);
        if(e.ValueKind!=JsonValueKind.Number || !e.TryGetSingle(out float n) || !float.IsFinite(n) || Math.Abs(n)>1000000)
            throw new ArgumentException("坐标或数值无效。");return n;
    }
    internal JsonElement[] Array(string k,bool required=false)
    {
        if(!Has(k) && !required)return [];
        if(!Has(k) || json.GetProperty(k).ValueKind!=JsonValueKind.Array)throw new ArgumentException("数组参数无效："+k);
        var elements=json.GetProperty(k).EnumerateArray().ToArray();
        if(elements.Length>64 || required && elements.Length==0)throw new ArgumentException("每次须提供 1–64 项。");return elements;
    }
    internal string[] Ids(string k)=>Array(k,true).Select(x=>x.ValueKind==JsonValueKind.String && x.GetString() is {Length:>0 and <=180} id?id:
        throw new ArgumentException("目标 ID 无效。")).Distinct().ToArray();
    internal object Page<T>(IEnumerable<T> source)
    {
        int offset=Int("offset",0,0,int.MaxValue),limit=Int("limit",20,1,50);
        var page=source.Skip(offset).Take(limit+1).ToArray();
        return new {items=page.Take(limit).ToArray(),next_offset=page.Length>limit?(long?)offset+limit:null};
    }
}

internal sealed partial class AgentWorkspace(AgentEnvironment host,AiPlanParser parser,AiContextSnapshot context,AgentSpoilers guard)
{
    private readonly Dictionary<string,JsonElement> original=[];
    private PlannerService? planner;
    private TodoService? todos;
    private HashSet<string>? bookmarks;
    private AgentTrail? trail;
    private AgentPage? page;
    internal readonly List<string> Actions=[];
    internal readonly List<AiPendingConfirmation> Pending=[];
    private PlannerWorkspace? plannerVersion;
    private List<TodoTask>? todoVersion;

    // These services replace their private lists on edit. Latch versions on the game thread;
    // the turn may serialize or fork them after yielding without reading live actors.
    internal void FreezePlanInputs(bool plannerToo=true)
    {
        if(plannerToo)plannerVersion??=host.Planner.ReadVersion;
        todoVersion??=host.Todos.ReadVersion;
    }
    internal bool SameVersion(string domain)=>domain switch {
        "planner"=>ReferenceEquals(plannerVersion,host.Planner.ReadVersion),
        "todos"=>ReferenceEquals(todoVersion,host.Todos.ReadVersion),_=>false};

    private JsonElement Base(string domain)
    {
        if(!original.TryGetValue(domain,out var data))original[domain]=data=host.Capture(domain);
        return data;
    }
    private TodoService T=>todos??=host.Todos.Fork(todoVersion??=host.Todos.ReadVersion);
    private PlannerService P=>planner??=host.Planner.Fork(T,plannerVersion??=host.Planner.ReadVersion);
    private HashSet<string> Bookmarks=>bookmarks??=new(AgentJson.As<string[]>(Base("bookmarks")),StringComparer.OrdinalIgnoreCase);
    private AgentTrail Trail=>trail??=AgentJson.As<AgentTrail>(Base("trail"));
    private AgentPage Page=>page??=AgentJson.As<AgentPage>(Base("page"));
    private JsonElement Current(string domain)=>domain switch {
        "bookmarks"=>AgentJson.Of(Bookmarks.Order(StringComparer.OrdinalIgnoreCase).ToArray()),"trail"=>AgentJson.Of(Trail),"page"=>AgentJson.Of(Page),
        _=>throw new ArgumentException()};
    internal (Dictionary<string,JsonElement> Before,Dictionary<string,JsonElement> After) Changes()
    {
        var before=new Dictionary<string,JsonElement>();var after=new Dictionary<string,JsonElement>();
        void Include(string domain,JsonElement old,JsonElement next)
        {
            if(AgentJson.Hash(old)==AgentJson.Hash(next))return;
            before[domain]=old;after[domain]=next;
        }
        if(planner!=null && !ReferenceEquals(planner.ReadVersion,plannerVersion))
            Include("planner",AgentJson.Of(plannerVersion!),AgentJson.Of(planner.ReadVersion));
        if(todos!=null && !ReferenceEquals(todos.ReadVersion,todoVersion))
            Include("todos",AgentJson.Of(todoVersion!.OrderBy(t=>t.SortOrder)),AgentJson.Of(todos.ReadVersion.OrderBy(t=>t.SortOrder)));
        foreach(var (d,old) in original)
        {
            Include(d,old,Current(d));
        }
        return (before,after);
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AiAgentReceipt,IReadOnlyList<AiBoardChange>> oldBoards=new();
    internal static IReadOnlyList<AiBoardChange> ReceiptBoards(AiAgentReceipt receipt)
    {
        if(receipt.Boards.Count>0 || !receipt.ExecutedActions.Contains("切换规划板") ||
            receipt.Undo?.Domains.TryGetValue("planner",out var change)!=true)return receipt.Boards;
        // Old receipts stored the before image and the committed hash. Only identify
        // a switch if changing the active ID alone reproduces that exact hash.
        return oldBoards.GetValue(receipt,_=>{
            var original=AgentJson.As<PlannerWorkspace>(change!.Before);
            foreach(var board in original.Boards.Where(b=>b.Id!=original.ActiveBoardId))
                if((original with {ActiveBoardId=board.Id}).MatchesHash(change.AfterHash))
                    return [new(board.Id,board.Name,false,false,true,[],0,0,0)];
            return [];
        });
    }

    internal IReadOnlyList<AiBoardChange> BoardChanges()
    {
        if(planner==null || ReferenceEquals(planner.ReadVersion,plannerVersion))return [];
        var before=plannerVersion!;
        var result=new List<AiBoardChange>();
        foreach(var board in planner.ReadVersion.Boards)
        {
            var old=before.Boards.Find(b=>b.Id==board.Id);
            bool switched=before.ActiveBoardId!=planner.ActiveBoardId && board.Id==planner.ActiveBoardId;
            if(ReferenceEquals(old,board) && !switched)continue;
            var nodes=(old?.Nodes??[]).ToDictionary(n=>n.Id);
            var edits=board.Nodes.Where(n=>!nodes.TryGetValue(n.Id,out var previous) ||
                !ReferenceEquals(n,previous) && AgentJson.Hash(AgentJson.Of(n))!=AgentJson.Hash(AgentJson.Of(previous))).ToList();
            var edges=board.Edges.Except(old?.Edges??[]).Count();
            bool renamed=old!=null && old.Name!=board.Name;
            if(old!=null && !renamed && !switched && edits.Count==0 && edges==0)continue;
            result.Add(new(board.Id,board.Name,old==null,renamed,switched,edits.Select(n=>n.Id).ToArray(),
                edits.Count(n=>!nodes.ContainsKey(n.Id)),edges,
                edits.Count(n=>n.Note.Length>0 && n.Note!=nodes.GetValueOrDefault(n.Id)?.Note)));
        }
        return result;
    }

    internal PlannerBoard AdoptDraft(AiPlanProposal plan)
    {
        if(plan.WorldKey!=context.WorldKey || !Guid.TryParseExact(plan.ProposalId,"N",out _) || guard.Mentions(plan.BoardTitle))
            throw new InvalidOperationException("这份方案当前无法应用。");
        var board=parser.BuildBoard(P,plan);
        if(board.Nodes.Any(n=>Hidden(n) || guard.Mentions(n.Note)))throw new InvalidOperationException(AgentSpoilers.Hidden);
        Actions.Add("应用上一轮的画板提案");
        return board;
    }

    private void Restore(string d,JsonElement v)
    {
        switch(d){
            case "bookmarks":bookmarks=new(AgentJson.As<string[]>(v),StringComparer.OrdinalIgnoreCase);break;
            case "trail":trail=AgentJson.As<AgentTrail>(v);break;
            case "page":page=AgentJson.As<AgentPage>(v);break;
        }
    }
    private WikiEntry? Find(string? text)
    {
        if(string.IsNullOrWhiteSpace(text))return null;
        if(guard.Mentions(text))throw new ArgumentException(AgentSpoilers.Hidden);
        var e=host.Repo.GetById(text)??parser.Resolve(text);if(guard.Blocks(e))throw new ArgumentException(AgentSpoilers.Hidden);return e;
    }
    private WikiEntry Require(string name)=>Find(name)??throw new ArgumentException("未找到唯一词条，请先检索。");
    private PlannerBoard Board(ToolArgs a)
    {
        string? id=a.Text("board_id");
        var b=id==null?P.CurrentBoard:P.Boards.FirstOrDefault(b=>b.Id==id)??throw new ArgumentException("画板不存在。");
        if(guard.Mentions(b.Name))throw new ArgumentException(AgentSpoilers.Hidden);
        return b;
    }
    private bool Hidden(PlannerNode n)=>guard.Mentions(n.Title) || guard.Blocks(n.LinkTarget==null?null:host.Repo.ResolveLink(n.LinkTarget))
        || guard.Blocks(host.Repo.ResolveLink(new(ItemId:n.ItemId,NpcId:n.NpcId)));
    private bool Hidden(TodoGoal g)=>guard.Mentions(g.Title) || guard.Blocks(g.LinkTarget==null?null:host.Repo.ResolveLink(g.LinkTarget))
        || guard.Blocks(host.Repo.ResolveLink(new(ItemId:g.TargetItemId,NpcId:g.TargetNpcId)));
    internal string Caption(string name,JsonElement args)
    {
        if(!AgentToolCatalog.ByName.TryGetValue(name,out var spec))return WikiUi.T("核对百科工具","Check wiki tools");
        string label=AgentToolCatalog.DisplayLabel(spec.Label);
        if(args.ValueKind!=JsonValueKind.Object)return label;
        string? Field(string key)=>args.TryGetProperty(key,out var value) && value.ValueKind==JsonValueKind.String?value.GetString():null;
        string? subject=Field("entry");
        if(subject is {Length:>0 and <=180})
        {
            var entry=host.Repo.GetById(subject)??parser.Resolve(subject);
            subject=entry!=null&&!guard.Blocks(entry)?entry.Title:null;
        }
        else subject=Field("title")??Field("query");
        if(!string.IsNullOrWhiteSpace(subject) && !guard.Mentions(subject))return label+(WikiUi.Chinese?"「"+guard.Safe(subject,42)+"」":" · "+guard.Safe(subject,42));
        return label;
    }

    internal object Execute(string name,JsonElement args)
    {
        if(!AgentToolCatalog.ByName.TryGetValue(name,out var spec))return new {error="未知的百科工具。"};
        bool read=AgentToolCatalog.IsRead(name);
        bool writes=!read && name is not ("delete_planner_board" or "clear_planner_board" or "remove_planner_nodes" or
            "remove_planner_edges" or "remove_todo_tasks" or "clear_completed_todos");
        var priorPlan=planner?.ReadVersion;var priorTodos=todos?.ReadVersion;
        var save=writes?original.Keys.ToDictionary(d=>d,Current):null;int count=Pending.Count;
        try
        {
            if(args.ValueKind!=JsonValueKind.Object || args.EnumerateObject().Any(p=>!spec.Fields.ContainsKey(p.Name)))
                throw new ArgumentException("工具参数与声明不符。");
            var a=new ToolArgs(args);if(spec.Required.Any(k=>!a.Has(k)))throw new ArgumentException("缺少必需参数。");
            object result=name switch {
                _ when read=>ReadTool(name,a),
                "delete_planner_board" or "clear_planner_board" or "remove_planner_nodes" or "remove_planner_edges" or
                "remove_todo_tasks" or "clear_completed_todos"=>Prepare(name,a),
                _=>WriteTool(name,a)};
            if(Pending.Count==count)Actions.Add(Caption(name,args));
            return result;
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or KeyNotFoundException or JsonException or OverflowException)
        {
            if(save!=null)
            {
                if(planner!=null)planner.Adopt(priorPlan??plannerVersion!);
                if(todos!=null)todos.Adopt(priorTodos??todoVersion!);
                foreach(var d in original.Keys.ToArray())Restore(d,save.GetValueOrDefault(d,original[d]));
            }
            if(Pending.Count>count)Pending.RemoveRange(count,Pending.Count-count);
            return new {error=ex.Message==AgentSpoilers.Hidden?AgentSpoilers.Hidden:"工具参数、目标或状态无效；请查询后再试。"};
        }
    }
}
