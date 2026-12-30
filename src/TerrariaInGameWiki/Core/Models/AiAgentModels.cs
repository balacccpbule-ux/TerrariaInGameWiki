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
    internal static string BoardLabel(string name)=>name=="规划板"?WikiUi.T("规划板","Planner"):name;
    public string Describe()
    {
        var parts=new List<string>();
        if(Created)parts.Add(WikiUi.T("新建画板","Board created"));
        if(Renamed)parts.Add(WikiUi.T("已改名","Renamed"));
        if(NodesAdded>0)parts.Add(NodesAdded==1?WikiUi.T("新增 1 个节点","Added 1 node"):
            WikiUi.Format("新增 {0} 个节点","Added {0} nodes",NodesAdded));
        int updated=NodeIds.Length-NodesAdded;
        if(updated>0)parts.Add(updated==1?WikiUi.T("更新 1 个节点","Updated 1 node"):
            WikiUi.Format("更新 {0} 个节点","Updated {0} nodes",updated));
        if(EdgesChanged>0)parts.Add(EdgesChanged==1?WikiUi.T("变更 1 条连线","Changed 1 link"):
            WikiUi.Format("变更 {0} 条连线","Changed {0} links",EdgesChanged));
        if(NotesWritten>0)parts.Add(NotesWritten==1?WikiUi.T("写入 1 条备注","Added 1 note"):
            WikiUi.Format("写入 {0} 条备注","Added {0} notes",NotesWritten));
        if(parts.Count==0 && Switched)parts.Add(WikiUi.T("仅切换画板，内容未变","Switched boards. No edits."));
        return WikiUi.Chinese?$"「{Name}」"+string.Join("，",parts):string.Join(" · ",parts.Prepend(BoardLabel(Name)));
    }
}
public sealed record AiAgentReceipt(IReadOnlyList<string> ExecutedActions,AiUndoBatch? Undo,IReadOnlyList<AiPendingConfirmation> Confirmations)
{
    public IReadOnlyList<AiBoardChange> Boards {get;init;}=[];
    public string Id {get;init;}=Guid.NewGuid().ToString("N");
}
public sealed record AiActivityProgress(AiActivityStage Stage,string DetailLabel);
public sealed record AiAgentActionResult(bool Success,string Message);
internal sealed record AgentTrailNode(string Key,string EntryId,string Title,string? ParentKey,float X,float Y,float Scale=1)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsProduct { get; init; }
}
internal sealed record AgentTrail(string InstanceId,string? ActiveKey,List<AgentTrailNode> Nodes,bool Editing=false);
internal sealed record AgentPage(string InstanceId,string Page,string? EntryId,string? BasePage=null,string? BaseEntry=null);
