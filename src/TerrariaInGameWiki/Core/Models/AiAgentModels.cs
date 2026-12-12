using System.Text.Json;

namespace TerrariaInGameWiki;

public sealed record AiDomainChange(JsonElement Before,string AfterHash)
{
    public string? PlannerContentHash {get;init;}
    public string? AfterActiveBoard {get;init;}
}
public sealed record AiUndoBatch(string Id,string WorldKey,Dictionary<string,AiDomainChange> Domains,bool Undone=false);
public enum AiConfirmationState { Pending, Confirmed, Ignored }
public sealed record AiPendingConfirmation(string Id,string WorldKey,string Tool,string BoardId,string[] Targets,
    string Description,string ExpectedHash,AiConfirmationState State=AiConfirmationState.Pending,AiUndoBatch? Undo=null);
public sealed record AiBoardChange(string BoardId,string Name,bool Created,bool Renamed,bool Switched,string[] NodeIds,
    int NodesAdded,int EdgesChanged,int NotesWritten)
{
    public string Describe()
    {
        var parts=new List<string>();
        if(Created)parts.Add("新建画板");
        if(Renamed)parts.Add("已改名");
        if(NodesAdded>0)parts.Add($"新增 {NodesAdded} 个节点");
        if(NodeIds.Length>NodesAdded)parts.Add($"更新 {NodeIds.Length-NodesAdded} 个节点");
        if(EdgesChanged>0)parts.Add($"变更 {EdgesChanged} 条连线");
        if(NotesWritten>0)parts.Add($"写入 {NotesWritten} 条备注");
        if(parts.Count==0 && Switched)parts.Add("仅切换画板，内容未变");
        return $"「{Name}」"+string.Join("，",parts);
    }
}
public sealed record AiAgentReceipt(IReadOnlyList<string> ExecutedActions,AiUndoBatch? Undo,IReadOnlyList<AiPendingConfirmation> Confirmations)
{
    public IReadOnlyList<AiBoardChange> Boards {get;init;}=[];
    public string Id {get;init;}=Guid.NewGuid().ToString("N");
}
public sealed record AiActivityProgress(AiActivityStage Stage,string DetailLabel);
public sealed record AiAgentActionResult(bool Success,string Message);
internal sealed record AgentTrailNode(string Key,string EntryId,string Title,string? ParentKey,float X,float Y,float Scale=1);
internal sealed record AgentTrail(string InstanceId,string? ActiveKey,List<AgentTrailNode> Nodes,bool Editing=false);
internal sealed record AgentPage(string InstanceId,string Page,string? EntryId,string? BasePage=null,string? BaseEntry=null);
