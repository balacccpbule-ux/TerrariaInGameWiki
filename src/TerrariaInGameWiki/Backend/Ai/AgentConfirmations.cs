using System.Text.Json;

namespace TerrariaInGameWiki;

internal sealed partial class AgentWorkspace
{
    private object Prepare(string tool,ToolArgs a)
    {
        bool todo=tool is "remove_todo_tasks" or "clear_completed_todos";
        string boardId=todo?"":Board(a).Id;
        string[] targets=tool switch {
            "delete_planner_board" or "clear_planner_board"=>[boardId],
            "remove_planner_nodes"=>a.Ids("node_ids"),"remove_planner_edges"=>a.Ids("edge_ids"),
            "remove_todo_tasks"=>a.Ids("task_ids"),"clear_completed_todos"=>T.GetTasks().Where(t=>t.IsCompleted && !Hidden(t)).Select(t=>t.Id).ToArray(),
            _=>throw new ArgumentException()};
        if(targets.Length==0 || tool=="clear_planner_board" && Board(a) is {Nodes.Count:0,Edges.Count:0,Texts.Count:0,Strokes.Count:0})return new{message="没有待处理的目标。"};
        var (stamp,names)=Targets(tool,boardId,targets);
        string text=AgentToolCatalog.ByName[tool].Label+" · "+(todo?"":Board(a).Name+" · ")+names;
        Pending.Add(new(Guid.NewGuid().ToString("N"),context.WorldKey,tool,boardId,targets,text,stamp));
        return new{pending=true,message="已提交给玩家等待确认。",count=targets.Length};
    }
    private (string Hash,string Names) Targets(string tool,string boardId,string[] ids)
    {
        if(tool is "remove_todo_tasks" or "clear_completed_todos"){
            var tasks=ids.Select(TaskBy).ToArray();
            if(tool=="clear_completed_todos" && tasks.Any(t=>!t.IsCompleted))throw new ArgumentException();
            return (AgentJson.Hash(AgentJson.Of(tasks)),$"{tasks.Length} 条待办："+string.Join("、",tasks.Select(t=>t.Title)));
        }
        var b=P.Boards.FirstOrDefault(b=>b.Id==boardId)??throw new ArgumentException();
        if(guard.Mentions(b.Name))throw new ArgumentException(AgentSpoilers.Hidden);
        if(tool is "delete_planner_board" or "clear_planner_board")
            return(AgentJson.Hash(AgentJson.Of(b)),$"整板 {b.Nodes.Count} 个节点、{b.Edges.Count} 条连线、{b.Texts.Count} 段文本、{b.Strokes.Count} 笔绘图");
        var nodes=b.Nodes.ToDictionary(n=>n.Id);
        if(tool=="remove_planner_nodes"){
            var selected=ids.Select(id=>nodes[id]).ToArray();if(selected.Any(Hidden))throw new ArgumentException(AgentSpoilers.Hidden);
            var set=ids.ToHashSet();var edges=b.Edges.Where(e=>set.Contains(e.FromNodeId)||set.Contains(e.ToNodeId)).ToArray();
            return(AgentJson.Hash(AgentJson.Of(new{b.Name,selected,edges})),$"{ids.Length} 个节点："+string.Join("、",selected.Select(n=>n.Title))+$"（含 {edges.Length} 条相连边）");
        }
        if(tool!="remove_planner_edges")throw new ArgumentException();
        var selectedEdges=ids.Select(id=>b.Edges.First(e=>e.Id==id)).ToArray();
        var labels=selectedEdges.Select(e=>guard.Safe(nodes[e.FromNodeId].Title)+" → "+guard.Safe(nodes[e.ToNodeId].Title)).ToArray();
        return(AgentJson.Hash(AgentJson.Of(new{b.Name,selectedEdges,labels})),$"{ids.Length} 条连线："+string.Join("、",labels));
    }
    internal void Confirm(AiPendingConfirmation c)
    {
        if(c.WorldKey!=context.WorldKey || Targets(c.Tool,c.BoardId,c.Targets).Hash!=c.ExpectedHash)
            throw new InvalidOperationException("目标已有改动，请重新核对。");
        if(c.Tool is "remove_todo_tasks" or "clear_completed_todos"){foreach(var id in c.Targets)T.RemoveTask(id);return;}
        if(c.Tool=="delete_planner_board"){P.DeleteBoard(c.BoardId);return;}
        var current=P.ActiveBoardId;P.SwitchBoard(c.BoardId);
        switch(c.Tool){
            case "clear_planner_board":P.ClearBoard();break;
            case "remove_planner_nodes":foreach(var id in c.Targets)P.RemoveNode(id);break;
            case "remove_planner_edges":foreach(var id in c.Targets)P.RemoveEdge(id);break;
            default:throw new ArgumentException();}
        if(current!=c.BoardId)P.SwitchBoard(current);
    }
}
