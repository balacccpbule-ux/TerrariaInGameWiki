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
        string text=AgentToolCatalog.DisplayLabel(AgentToolCatalog.ByName[tool].Label)+" · "+(todo?"":AiBoardChange.BoardLabel(Board(a).Name)+" · ")+names;
        Pending.Add(new(Guid.NewGuid().ToString("N"),context.WorldKey,tool,boardId,targets,text,stamp));
        return new{pending=true,message="已提交给玩家等待确认。",count=targets.Length};
    }
    private (string Hash,string Names) Targets(string tool,string boardId,string[] ids)
    {
        if(tool is "remove_todo_tasks" or "clear_completed_todos"){
            var tasks=ids.Select(TaskBy).ToArray();
            if(tool=="clear_completed_todos" && tasks.Any(t=>!t.IsCompleted))throw new ArgumentException();
            return (AgentJson.Hash(AgentJson.Of(tasks)),WikiUi.Format("{0} 条待办：","Tasks ({0}) · ",tasks.Length)+string.Join(WikiUi.Chinese?"、":", ",tasks.Select(t=>t.Title)));
        }
        var b=P.Boards.FirstOrDefault(b=>b.Id==boardId)??throw new ArgumentException();
        if(guard.Mentions(b.Name))throw new ArgumentException(AgentSpoilers.Hidden);
        if(tool is "delete_planner_board" or "clear_planner_board")
            return(AgentJson.Hash(AgentJson.Of(b)),WikiUi.Format("整板 {0} 个节点、{1} 条连线、{2} 段文本、{3} 笔绘图",
                "Nodes {0} · Links {1} · Text boxes {2} · Strokes {3}",b.Nodes.Count,b.Edges.Count,b.Texts.Count,b.Strokes.Count));
        var nodes=b.Nodes.ToDictionary(n=>n.Id);
        if(tool=="remove_planner_nodes"){
            var selected=ids.Select(id=>nodes[id]).ToArray();if(selected.Any(Hidden))throw new ArgumentException(AgentSpoilers.Hidden);
            var set=ids.ToHashSet();var edges=b.Edges.Where(e=>set.Contains(e.FromNodeId)||set.Contains(e.ToNodeId)).ToArray();
            return(AgentJson.Hash(AgentJson.Of(new{b.Name,selected,edges})),WikiUi.Format("{0} 个节点：{1}（含 {2} 条相连边）","Nodes ({0}) · {1} · Related links ({2})",
                ids.Length,string.Join(WikiUi.Chinese?"、":", ",selected.Select(n=>n.Title)),edges.Length));
        }
        if(tool!="remove_planner_edges")throw new ArgumentException();
        var selectedEdges=ids.Select(id=>b.Edges.First(e=>e.Id==id)).ToArray();
        var labels=selectedEdges.Select(e=>guard.Safe(nodes[e.FromNodeId].Title)+" → "+guard.Safe(nodes[e.ToNodeId].Title)).ToArray();
        return(AgentJson.Hash(AgentJson.Of(new{b.Name,selectedEdges,labels})),WikiUi.Format("{0} 条连线：","Links ({0}) · ",ids.Length)+string.Join(WikiUi.Chinese?"、":", ",labels));
    }
    internal void Confirm(AiPendingConfirmation c)
    {
        if(c.WorldKey!=context.WorldKey || Targets(c.Tool,c.BoardId,c.Targets).Hash!=c.ExpectedHash)
            throw new InvalidOperationException(WikiUi.T("目标已有改动，请重新核对。","The target has changed. Review it before trying again."));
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
