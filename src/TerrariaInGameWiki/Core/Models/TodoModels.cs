using System.Collections.Immutable;

namespace TerrariaInGameWiki;

public enum TodoTaskKind { Custom, CraftItem, GatherItem, DefeatBoss, VisitPage }
public abstract record TodoGoal
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required string Title { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SelectedRecipe { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecipeRequirement? MaterialRequirement { get; init; }
    public TodoTaskKind Kind { get; init; }
    public string? CompletionUndoId { get; init; }
    public bool IsCollapsed { get; init; }
    public bool IsCompleted { get; init; }
    public WikiIconRef? Icon { get; init; }
    public WikiLinkTarget? LinkTarget { get; init; }
    public int? TargetItemId { get; init; }
    public string? TargetModItemFullName { get; init; }
    public int RequiredCount { get; init; } = 1;
    public int? TargetNpcId { get; init; }
}
public sealed record TodoSubTask : TodoGoal
{
    private int depth=1;
    public string? ParentSubTaskId { get; init; }
    public int Depth { get=>depth; init=>depth=Math.Max(1,value); }
    public string Note { get; init; } = "";
}
public sealed record TodoUndoState(bool Completed,string? UndoId);
public sealed record TodoTask : TodoGoal
{
    public string Note { get; init; } = "";
    public bool PinnedToHud { get; init; }
    public int SortOrder { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public List<TodoSubTask> SubTasks { get; init; } = [];
    public ImmutableDictionary<string,ImmutableDictionary<string,TodoUndoState>> CompletionUndo { get; init; } =
        ImmutableDictionary<string,ImmutableDictionary<string,TodoUndoState>>.Empty;
    public Dictionary<string,bool>? SavedSubTaskCompletion { get; init; }
}
public sealed record TodoProgressState(int OwnedCount, int RequiredCount, bool IsReady, bool BossDefeated)
{
    public bool RecipeUnavailable { get; init; }
    internal ChestCoverage Coverage {get;init;}
    internal WorkstationStorage? Source {get;init;}
    internal int SourceItem {get;init;}
    internal string? Sources=>Source?.Describe(SourceItem,showCoverage:IsReady);
    internal string? UnconfirmedLabel=>!IsReady && !RecipeUnavailable && Coverage!=ChestCoverage.Complete?
        WikiUi.Format("已核实 {0}/{1} · {2}","Verified {0}/{1} · {2}",OwnedCount,RequiredCount,KnownMaterialCounts.DisplayLabel(Coverage)):null;
}
public sealed record TodoHudLayout(bool Collapsed = false, float AnchorX = 0.02f, float AnchorY = 0.25f, bool HasCustomPosition = false);
