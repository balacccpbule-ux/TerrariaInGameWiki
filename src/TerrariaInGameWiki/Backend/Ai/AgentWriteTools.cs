namespace TerrariaInGameWiki;

internal sealed partial class AgentWorkspace
{
    private static PlannerEdgeStyle Style(string? name)=>name?.ToLowerInvariant() switch {
        null or "arrow"=>PlannerEdgeStyle.Arrow,"plain"=>PlannerEdgeStyle.Plain,_=>throw new ArgumentException()};
    private void CheckEdge(string from,string to,PlannerEdgeStyle style,string? ignore=null)
    {
        var b=P.CurrentBoard;
        if(from==to || !b.Nodes.Any(n=>n.Id==from&&!Hidden(n)) || !b.Nodes.Any(n=>n.Id==to&&!Hidden(n)))throw new ArgumentException();
        if(style!=PlannerEdgeStyle.Arrow)return;
        var next=b.Edges.Where(e=>e.Id!=ignore && e.Style==PlannerEdgeStyle.Arrow).ToLookup(e=>e.FromNodeId,e=>e.ToNodeId);
        var seen=new HashSet<string>();var pending=new Stack<string>();pending.Push(to);
        while(pending.TryPop(out var id)){
            if(id==from)throw new ArgumentException("连线成环。");
            if(seen.Add(id))foreach(var parent in next[id])pending.Push(parent);}
    }
    private string Connect(string from,string to,PlannerEdgeStyle style)
    {
        if(P.CurrentBoard.Edges.FirstOrDefault(e=>e.FromNodeId==from && e.ToNodeId==to) is {} existing)
            return existing.Id;
        CheckEdge(from,to,style);
        var edge=P.AddStyledEdge(from,to,style)??throw new ArgumentException("连线端点或重复边无效。");return edge.Id;
    }
    private string CleanText(string? s)
    {
        if(guard.Mentions(s))throw new ArgumentException(AgentSpoilers.Hidden);
        if(string.IsNullOrEmpty(s))return "";
        return s.Replace("\\r\\n","\n").Replace("\\n","\n").Replace("\r\n","\n").Replace('\r','\n');
    }
    private (string Title,int Count,WikiEntry? Entry) ResolveGoalMeta(string rawTitle,string? entryArg,int count)
    {
        string title=rawTitle.Trim();
        // Repeatedly strip trailing quantity suffixes (×10 / x10) and parenthetical annotations in any order
        string lookup=title;
        for(int pass=0;pass<3;pass++)
        {
            string before=lookup;
            var parenEnd=System.Text.RegularExpressions.Regex.Match(lookup,@"^(?<base>.+?)\s*[（(][^）)]*[）)]\s*$");
            if(parenEnd.Success) lookup=parenEnd.Groups["base"].Value.Trim();

            var qtyMatch=System.Text.RegularExpressions.Regex.Match(lookup,@"^(?<base>.+?)\s*[×xX\*]\s*(?<num>\d+)\s*$");
            if(qtyMatch.Success && int.TryParse(qtyMatch.Groups["num"].Value,out int parsed) && parsed>0)
            {
                lookup=qtyMatch.Groups["base"].Value.Trim();
                if(count<=1) count=parsed;
            }
            if(lookup==before) break;
        }

        // Remove redundant ×N from display title so cards never render "银锭 ×10 ×10"
        string cleanDisplay=System.Text.RegularExpressions.Regex.Replace(title,@"\s*[×xX\*]\s*\d+","").Trim();
        if(cleanDisplay.Length==0) cleanDisplay=lookup.Length>0?lookup:rawTitle;

        WikiEntry? e=Find(entryArg)??Find(lookup)??Find(cleanDisplay);
        if(e==null && entryArg is {Length:>0})
        {
            string cleanArg=System.Text.RegularExpressions.Regex.Replace(entryArg.Trim(),@"\s*[×xX\*]\s*\d+","").Trim();
            cleanArg=System.Text.RegularExpressions.Regex.Replace(cleanArg,@"[（(][^）)]*[）)]\s*$","").Trim();
            if(cleanArg.Length>0) e=Find(cleanArg);
        }
        return (cleanDisplay,Math.Clamp(count,1,9999999),e);
    }
    private TodoTask Goal(ToolArgs a)
    {
        var (title,count,e)=ResolveGoalMeta(CleanText(a.Id("title")),a.Text("entry"),a.Int("count",1,1,9999999));
        return new(){Title=title,Note=CleanText(a.Text("note",max:2000)),RequiredCount=count,
            Kind=e?.Kind switch {WikiEntryKind.Item=>TodoTaskKind.CraftItem,WikiEntryKind.Boss or WikiEntryKind.Npc=>TodoTaskKind.DefeatBoss,
                null=>TodoTaskKind.Custom,_=>TodoTaskKind.VisitPage},TargetItemId=e?.Kind==WikiEntryKind.Item?e.PrimaryIcon?.ResolvedId:null,
            TargetNpcId=e?.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss?e.PrimaryIcon?.ResolvedId:null,
            TargetModItemFullName=e?.Kind==WikiEntryKind.Item?e.PrimaryIcon?.ModFullName:null,Icon=e?.PrimaryIcon,
            LinkTarget=e==null?null:GoalEntities.Link(e),PinnedToHud=a.Bool("pin",true)};
    }
    private TodoTask TaskBy(string id)=>T.GetTasks().FirstOrDefault(t=>t.Id==id && !Hidden(t))??throw new ArgumentException();
    private object WriteTool(string name,ToolArgs a)
    {
        switch(name)
        {
            case "create_planner_board":return new{board_id=P.CreateBoard(CleanText(a.Id("title"))).Id};
            case "switch_planner_board":{var id=Board(a).Id;return new{changed=P.SwitchBoard(id),board_id=id};}
            case "rename_planner_board":return new{changed=P.RenameBoard(Board(a).Id,CleanText(a.Id("title")))};
            case "create_todo_tree":{
                var task=Goal(a);var children=new Dictionary<string,TodoSubTask>();var edges=new List<(string,string)>();
                foreach(var part in a.Array("steps")){
                    var step=new ToolArgs(part);var key=step.Id("key");children.Add(key,TodoService.AsSubTask(Goal(step)));
                    if(step.Text("parent_key") is {Length:>0} parent)edges.Add((key,parent));}
                if(edges.Any(e=>!children.ContainsKey(e.Item2)))throw new ArgumentException();
                var forest=TodoForest.Build(children.Keys.ToArray(),edges);
                if(forest.Nodes.Count(n=>n.Parent!=null)!=edges.Count)throw new ArgumentException("待办树有环。");
                foreach(var (key,parent,depth) in forest.Nodes)task.SubTasks.Add(children[key] with {
                    Depth=depth,ParentSubTaskId=parent==null?null:children[parent].Id});
                return new{task_id=T.AppendAgentTree(task),subtask_count=children.Count};}
            case "add_todo_subtask":{
                var task=TaskBy(a.Id("task_id"));string? parent=a.Text("parent_id");
                if(parent!=null && !task.SubTasks.Any(s=>s.Id==parent&&!Hidden(s)))throw new ArgumentException();
                return new{subtask_id=T.InsertAgentSubtask(task.Id,parent,TodoService.AsSubTask(Goal(a)))};}
            case "set_todo_completed":{
                var t=TaskBy(a.Id("task_id"));bool wanted=a.Bool("completed");
                if(a.Text("subtask_id") is {} sub){
                    var child=t.SubTasks.Find(s=>s.Id==sub&&!Hidden(s))??throw new ArgumentException();
                    return new{changed=child.IsCompleted!=wanted && T.ToggleSubTaskCompleted(t.Id,sub)};}
                return new{changed=t.IsCompleted!=wanted && T.ToggleTaskCompleted(t.Id)};}
            case "set_bookmark":{
                var e=Require(a.Id("entry"));return new{changed=a.Bool("bookmarked")?Bookmarks.Add(e.Id):Bookmarks.Remove(e.Id)};}
            case "add_exploration_nodes":{
                var added=new List<string>();foreach(string entry in a.Ids("entries"))added.Add(Explore(Require(entry),a.Text("parent_id")));
                return new{node_keys=added};}
            case "open_wiki_entry":{
                string where=a.Id("page");if(where is not ("encyclopedia" or "portable" or "progression" or "todo" or "planner"))throw new ArgumentException();
                var e=a.Text("entry") is {} key?Require(key):null;
                if(e!=null && where is not ("portable" or "encyclopedia"))throw new ArgumentException();
                var prior=Page;
                string? underlying=where=="portable" && e!=null?(prior.Page is "portable" or "portable_ai"?prior.BasePage:prior.Page=="closed"?null:prior.Page=="planner_popup"?"planner":prior.Page):null;
                page=new(prior.InstanceId,where,e?.Id,underlying,underlying==null?null:prior.BaseEntry??prior.EntryId);if(where=="encyclopedia" && e!=null)Explore(e,null);
                return new{on_commit=true};}
        }
        var selected=Board(a);var previous=P.ActiveBoardId;
        if(previous!=selected.Id)P.SwitchBoard(selected.Id);
        try{return WriteBoard(name,a,selected);}
        finally{if(previous!=selected.Id)P.SwitchBoard(previous);}
    }
    private string Explore(WikiEntry entry,string? preferred)
    {
        var current=Trail;if(current.Editing)throw new InvalidOperationException("正在手动编辑探索树。");
        var existing=current.Nodes.FirstOrDefault(n=>n.EntryId==entry.Id);
        if(existing!=null){trail=current with {ActiveKey=existing.Key};return existing.Key;}
        var known=current.Nodes.Select(n=>(n.Key,Entry:host.Repo.GetById(n.EntryId))).Where(p=>p.Entry!=null)
            .Select(p=>(p.Key,p.Entry!)).ToArray();
        var parent=host.Relations.ResolveAutoParentKey(entry,known,preferred??current.ActiveKey);
        var p=current.Nodes.Find(n=>n.Key==parent);
        // A tool-created node joins the column below the existing board. Do not
        // move existing cards or invalidate the player's undo snapshot.
        float x=p==null?36:Math.Min(108,p.X+18);
        float y=current.Nodes.Count==0?16:current.Nodes.Max(n=>n.Y+64*n.Scale)+TrailColumnLayout.Gap;
        var node=new AgentTrailNode(Guid.NewGuid().ToString("N"),entry.Id,entry.Title,parent,x,y);
        trail=current with {ActiveKey=node.Key,Nodes=[..current.Nodes,node]};return node.Key;
    }
    private object WriteBoard(string name,ToolArgs a,PlannerBoard selected)
    {
        switch(name){
            case "add_planner_nodes":{
                var parts=a.Array("nodes",true).Select(j=>new ToolArgs(j)).ToArray();
                var keys=new Dictionary<string,string>();
                float x=selected.Nodes.Count==0?0:selected.Nodes.Max(n=>n.X)+350;
                foreach(var n in parts){
                    string key=n.Id("key");
                    if(keys.ContainsKey(key))throw new ArgumentException("节点标识重复。");
                    var (title,count,e)=ResolveGoalMeta(CleanText(n.Id("title")),n.Text("entry"),n.Int("count",1,1,9999999));
                    var item=e?.Kind==WikiEntryKind.Item?e.PrimaryIcon?.ResolvedId:null;
                    var npc=e?.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss?e.PrimaryIcon?.ResolvedId:null;
                    var node=P.AddNode(title,x,keys.Count*160,e?.PrimaryIcon,e==null?null:GoalEntities.Link(e),item,npc,
                        count,CleanText(n.Text("note",max:2000)));keys[key]=node.Id;}
                string Id(string k)=>keys.GetValueOrDefault(k,k);
                foreach(var n in parts)if(n.Text("parent_key") is {Length:>0} parent)Connect(Id(n.Id("key")),Id(parent),PlannerEdgeStyle.Arrow);
                foreach(var edge in a.Array("edges").Select(j=>new ToolArgs(j)))Connect(Id(edge.Id("from")),Id(edge.Id("to")),Style(edge.Text("style")));
                if(a.Bool("relayout"))P.RelayoutBoardUniform();
                return new{node_ids=keys};}
            case "update_planner_node":{
                string id=a.Id("node_id");var n=selected.Nodes.Find(n=>n.Id==id&&!Hidden(n))??throw new ArgumentException();
                var status=a.Text("status") is {} st?Enum.Parse<PlannerNodeStatus>(st,true):(PlannerNodeStatus?)null;
                P.UpdateNode(id,a.Has("title")?CleanText(a.Id("title")):null,a.Has("note")?CleanText(a.Text("note",max:2000)):null,status);
                if(a.Has("scale"))P.SetNodeScale(id,a.Number("scale",1));
                if(a.Has("x") || a.Has("y"))P.MoveNode(id,a.Number("x",n.X),a.Number("y",n.Y));return new{node_id=id};}
            case "connect_planner_edges":return new{edge_ids=a.Array("edges",true).Select(j=>{
                var e=new ToolArgs(j);return Connect(e.Id("from"),e.Id("to"),Style(e.Text("style")));}).ToArray()};
            case "update_planner_edge_style":{
                var e=selected.Edges.Find(e=>e.Id==a.Id("edge_id"))??throw new ArgumentException();var style=Style(a.Id("style"));
                CheckEdge(e.FromNodeId,e.ToNodeId,style,e.Id);return new{changed=P.SetEdgeStyle(e.Id,style)};}
            case "generate_recipe_tree_on_board":{
                var e=Require(a.Id("entry"));if(e.Kind!=WikiEntryKind.Item || e.PrimaryIcon?.ResolvedId is not int id)throw new ArgumentException();
                var nodes=P.GenerateRecipeTree(id,a.Number("x",80),a.Number("y",80),a.Int("depth",4,0,8),64);
                if(nodes.Any(Hidden))throw new ArgumentException(AgentSpoilers.Hidden);
                return new{node_count=nodes.Count,node_ids=nodes.Select(n=>n.Id).ToArray()};}
            case "relayout_planner_board":return new{changed=P.RelayoutBoardUniform()};
            case "organize_planner_to_todo":{
                if(a.Has("node_ids")==a.Has("node_id"))throw new ArgumentException();
                var ids=a.Has("node_ids")?a.Ids("node_ids"):WikiInteraction.Upstream(selected,a.Id("node_id")).ToArray();
                if(ids.Any(id=>!selected.Nodes.Any(n=>n.Id==id&&!Hidden(n))))throw new ArgumentException();
                var t=P.OrganizeNodesToTodo(ids,a.Has("title")?CleanText(a.Text("title")):null,a.Bool("pin",true))??throw new ArgumentException();
                return new{task_id=t.Id,subtasks=t.SubTasks.Count};}
            default:throw new ArgumentException();
        }
    }
}
