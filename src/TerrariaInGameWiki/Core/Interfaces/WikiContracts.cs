using System.Threading;
using System.Threading.Tasks;
namespace TerrariaInGameWiki;

public interface IWikiRepository
{
    WikiEntry? GetById(string entryId);
    WikiEntry? ResolveLink(WikiLinkTarget target);
    IEnumerable<WikiEntry> GetAllSummaries();
    IEnumerable<WikiEntry> GetByKind(WikiEntryKind kind);
    IEnumerable<string> GetAvailableMods();
}
public interface IWikiSearchEngine
{
    IReadOnlyList<SearchHit> Search(string query, WikiEntryKind? kind = null, string? sourceMod = null, int limit = 50);
    IReadOnlyList<SearchHit> Browse(string query, WikiBrowseCategory category, string? sourceMod = null, int limit = 120) =>
        throw new NotSupportedException("This search provider does not implement category browsing.");
}
public interface IWikiHistoryManager
{
    WikiEntry? NavigateTo(WikiLinkTarget target);
    bool CanGoBack { get; }
    bool CanGoForward { get; }
    WikiEntry? GoBack();
    WikiEntry? GoForward();
    string? CurrentEntryId { get; }
    IReadOnlyList<string> RecentHistory { get; }
    bool IsBookmarked(string entryId);
    bool ToggleBookmark(string entryId);
    IReadOnlyList<string> GetBookmarks();
}
public interface IRuntimeDataProvider { IEnumerable<WikiEntry> Collect(); }
public interface IContextResolver { ContextResolveResult? ResolveUnderCursor(); }
public interface IEntityRelationService
{
    EntityRelationResult EvaluateDirectDependency(WikiEntry parent,WikiEntry child);
    string? ResolveAutoParentKey(WikiEntry child,IReadOnlyList<(string Key,WikiEntry Entry)> existingNodes,string? preferredParentKey);
}
public interface IOnlineWikiProvider
{
    Task<WikiEntry?> FetchAsync(WikiLinkTarget target, CancellationToken cancellationToken = default);
}

public interface IProgressionAdvisor
{
    WorldProgressSnapshot CaptureCurrentProgress();
    StageRecommendation GetStageRecommendation(ProgressionStageId stage, WorldProgressSnapshot? progress = null);
    IReadOnlyList<StageRecommendation> GetAllStages(WorldProgressSnapshot? progress = null);
    IReadOnlyList<SearchHit> GetCurrentStageRecommendations(int limit=24,WorldProgressSnapshot? progress=null) => [];
}
public interface IInventorySnapshotProvider
{
    IReadOnlyDictionary<int,int> Capture();
    int GetOwnedCount(int? itemId,string? modItemFullName = null);
    // Never bind a saved mod item to a runtime ID that may have been reassigned.
    int? ResolveItemId(int? itemId,string? modItemFullName) =>
        string.IsNullOrEmpty(modItemFullName) ? itemId : null;
}
public interface ITodoService
{
    event Action? Changed;
    IReadOnlyList<TodoTask> GetTasks();
    IReadOnlyList<TodoTask> GetPinnedTasks();
    TodoTask AddCustomTask(string title,string note = "",WikiLinkTarget? link = null,WikiIconRef? icon = null,bool pinToHud = true);
    TodoTask AddItemTask(int itemId,int count = 1,bool expandRecipeIngredients = false,bool pinToHud = true);
    TodoTask AddBossTask(int npcId,bool pinToHud = true);
    TodoSubTask? AddSubTask(string taskId,string title,int? itemId = null,int requiredCount = 1,int? npcId = null);
    TodoSubTask? AddNestedSubTask(string taskId,string? parentSubTaskId,string title,int? itemId = null,int requiredCount = 1,int? npcId = null) =>
        AddSubTask(taskId,title,itemId,requiredCount,npcId);
    bool ToggleTaskCollapsed(string taskId);
    bool ToggleSubTaskCollapsed(string taskId,string subTaskId);
    bool ToggleTaskCompleted(string taskId);
    bool ToggleSubTaskCompleted(string taskId,string subTaskId);
    bool SetPinned(string taskId,bool pinned);
    bool MoveTask(string taskId,int delta);
    bool RemoveTask(string taskId);
    bool RemoveSubTask(string taskId,string subTaskId);
    TodoProgressState EvaluateProgress(TodoTask task);
    TodoProgressState EvaluateSubTaskProgress(TodoSubTask sub);
    TodoHudLayout LoadHudLayout();
    void SaveHudLayout(TodoHudLayout layout);
}
public interface IPlannerService
{
    event Action? Changed;
    int Revision => 0;
    bool CanUndo => false;
    bool CanRedo => false;
    bool Undo() => false;
    bool Redo() => false;
    PlannerBoard CurrentBoard { get; }
    IReadOnlyList<PlannerBoard> Boards => [CurrentBoard];
    IReadOnlyList<(string Id,string Name)> BoardHeaders=>Boards.Select(b=>(b.Id,b.Name)).ToArray();
    string ActiveBoardId => CurrentBoard.Id;
    PlannerBoard CreateBoard(string name,bool switchTo=true) => throw new NotSupportedException();
    bool SwitchBoard(string boardId) => boardId==ActiveBoardId;
    bool RenameBoard(string boardId,string newName) => false;
    bool DeleteBoard(string boardId) => false;
    bool MoveNodeNote(string nodeId,float offsetX,float offsetY) => false;
    bool SetNodeStatusWithCascade(string nodeId,PlannerNodeStatus newStatus) => UpdateNode(nodeId,status:newStatus);
    IReadOnlyList<PlannerNode> PasteSubgraph(IReadOnlyList<PlannerImportNode> nodes,IReadOnlyList<PlannerImportEdge> edges,
        float originX,float originY,bool verticalLayout=true) => throw new NotSupportedException();
    PlannerBoard CreateBoardFromSubgraph(string boardName,IReadOnlyList<PlannerImportNode> nodes,IReadOnlyList<PlannerImportEdge> edges,
        bool verticalLayout=true) => throw new NotSupportedException();
    PlannerNode PlaceEntry(WikiEntry entry,float x,float y,string? parentNodeId=null);
    PlannerNode AddNode(string title,float x,float y,WikiIconRef? icon = null,WikiLinkTarget? link = null,
        int? itemId = null,int? npcId = null,int count = 1,string note = "");
    bool SetNodeScale(string nodeId,float scale);
    TodoTask? OrganizeNodesToTodo(IReadOnlyList<string> nodeIds,string? customTitle=null,bool pinToHud=true);
    bool MoveNode(string nodeId,float x,float y);
    bool MoveNodes(IReadOnlyDictionary<string,(float X,float Y)> positions) => throw new NotSupportedException();
    bool RelayoutBoardUniform(bool topDown=true,float originX=80f,float originY=80f) => throw new NotSupportedException();
    IReadOnlyDictionary<string,(float X,float Y)> ComputeUniformTreeLayout(IReadOnlyList<string> nodeKeys,
        IReadOnlyList<(string FromKey,string ToKey)> arrowEdges,float cardWidth,float cardHeight,float spacingX,float spacingY,bool topDown=true) =>
        throw new NotSupportedException("This planner does not implement automatic tree layout.");
    bool UpdateNode(string nodeId,string? title = null,string? note = null,PlannerNodeStatus? status = null);
    PlannerNodeStatus? CycleNodeStatus(string nodeId);
    bool RemoveNode(string nodeId);
    PlannerEdge? AddEdge(string fromNodeId,string toNodeId,string label = "");
    PlannerEdge? AddStyledEdge(string fromNodeId,string toNodeId,PlannerEdgeStyle style,string label = "") =>
        style==PlannerEdgeStyle.Arrow ? AddEdge(fromNodeId,toNodeId,label) : null;
    bool SetEdgeStyle(string edgeId,PlannerEdgeStyle style) => false;
    bool RemoveEdge(string edgeId);
    void SetViewport(float offsetX,float offsetY,float zoom);
    void ClearBoard();
    IReadOnlyList<PlannerNode> GenerateRecipeTree(int targetItemId,float originX = 80f,float originY = 80f,int maxDepth = 4,int maxNodes = 36);
    TodoTask? SendNodeToTodo(string nodeId,bool expandRecipe = false);
    PlannerTextAnnotation AddText(string text,float x,float y,string? boundNodeId=null,string colorHex="#FFF4CC",float scale=1f) => throw new NotSupportedException();
    bool UpdateText(string textId,string? text=null,float? x=null,float? y=null,string? boundNodeId=null,bool clearBinding=false,string? colorHex=null,float? scale=null) => false;
    bool RemoveText(string textId) => false;
    PlannerStroke AddStroke(PlannerStroke stroke) => throw new NotSupportedException();
    bool ReplaceStrokes(IReadOnlyList<PlannerStroke> strokes) => false;
    bool RemoveStroke(string strokeId) => false;
}
