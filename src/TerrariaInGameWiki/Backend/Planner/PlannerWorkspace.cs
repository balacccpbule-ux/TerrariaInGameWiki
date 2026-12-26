using System.Text.Json;

namespace TerrariaInGameWiki;

internal sealed record PlannerWorkspace(string ActiveBoardId,List<PlannerBoard> Boards)
{
    internal string ContentHash()=>AgentJson.Hash(AgentJson.Of(Boards.Select(b=>b with {ViewOffsetX=0,ViewOffsetY=0,Zoom=1})));

    internal bool MatchesHash(string hash,bool contentOnly=false)
    {
        if((contentOnly?ContentHash():AgentJson.Hash(AgentJson.Of(this)))==hash)return true;
        // November receipts predate free text and strokes. Only the empty extensions can
        // be omitted while verifying one of those receipts.
        if(Boards.Any(b=>b.Texts.Count!=0 || b.Strokes.Count!=0))return false;
        var boards=Boards.Select(b=>new {b.Id,b.Name,ViewOffsetX=contentOnly?0:b.ViewOffsetX,
            ViewOffsetY=contentOnly?0:b.ViewOffsetY,Zoom=contentOnly?1:b.Zoom,b.Nodes,b.Edges}).ToArray();
        return AgentJson.Hash(contentOnly?AgentJson.Of(boards):AgentJson.Of(new {ActiveBoardId,Boards=boards}))==hash;
    }

    internal static JsonElement UndoWhileKeepingView(AiDomainChange change,JsonElement live)
    {
        var current=AgentJson.As<PlannerWorkspace>(live);
        if(current.MatchesHash(change.AfterHash))return change.Before;
        if(change.PlannerContentHash==null || !current.MatchesHash(change.PlannerContentHash,true))
            throw new InvalidOperationException(WikiUi.T("规划板已有后续修改，整轮未撤销。","The board changed since this turn. Nothing was undone."));
        var original=AgentJson.As<PlannerWorkspace>(change.Before);
        var views=current.Boards.ToDictionary(b=>b.Id);
        var boards=original.Boards.Select(b=>views.TryGetValue(b.Id,out var view)?
            b with {ViewOffsetX=view.ViewOffsetX,ViewOffsetY=view.ViewOffsetY,Zoom=view.Zoom}:b).ToList();
        string active=current.ActiveBoardId!=change.AfterActiveBoard && boards.Any(b=>b.Id==current.ActiveBoardId)
            ?current.ActiveBoardId:original.ActiveBoardId;
        return AgentJson.Of(new PlannerWorkspace(active,boards));
    }

    public static PlannerWorkspace FromBoard(PlannerBoard board)=>new(board.Id,[board]);

    public static PlannerWorkspace Read(Stream input)
    {
        using var document=JsonDocument.Parse(input);
        var root=document.RootElement;
        if(root.ValueKind!=JsonValueKind.Object) throw new JsonException("Invalid planner document");
        var fields=root.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        PlannerWorkspace workspace;
        if(fields.Contains("boards") || fields.Contains("activeBoardId"))
            workspace=root.Deserialize<PlannerWorkspace>(WikiBundles.Json) ?? throw new JsonException("Missing workspace");
        else if(fields.Contains("id") && fields.Contains("nodes") && fields.Contains("edges"))
            workspace=FromBoard(root.Deserialize<PlannerBoard>(WikiBundles.Json) ?? throw new JsonException("Missing board"));
        else throw new JsonException("Unrecognized planner save");

        if(workspace.Boards is null || workspace.Boards.Any(b=>b is null || string.IsNullOrEmpty(b.Id) || b.Nodes is null || b.Edges is null) ||
           workspace.Boards.Select(b=>b.Id).Distinct().Count()!=workspace.Boards.Count ||
           !workspace.Boards.Any(b=>b.Id==workspace.ActiveBoardId))
            throw new JsonException("Invalid board list or active ID");
        var boards=workspace.Boards;
        if(boards.Any(b=>b.Texts==null || b.Strokes==null))
            workspace=workspace with {Boards=boards.Select(b=>b with {Texts=b.Texts??[],Strokes=b.Strokes??[]}).ToList()};
        if(workspace.Boards.Any(b=>b.Texts.Any(t=>t==null) || b.Strokes.Any(s=>s==null || s.Points==null || s.Points.Any(p=>p==null))))
            throw new JsonException("Invalid annotations or stroke points");
        return workspace;
    }
}
