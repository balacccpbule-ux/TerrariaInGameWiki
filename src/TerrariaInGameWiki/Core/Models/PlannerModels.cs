namespace TerrariaInGameWiki;

internal enum PlannerPlacementEdge { None, ToAnchor, FromAnchor }

public enum PlannerNodeStatus { Pending, InProgress, Done }
public sealed record PlannerNode
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required string Title { get; init; }
    public string Note { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SelectedRecipe { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RecipeCollapsed {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecipeRequirement? MaterialRequirement { get; init; }
    public float NoteOffsetX { get; init; }
    public float NoteOffsetY { get; init; } = 74f;
    public Dictionary<string,PlannerNodeStatus>? SavedChildStatuses { get; init; }
    private float scale = 1f;
    [System.Text.Json.Serialization.JsonNumberHandling(System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public float Scale
    {
        get => scale;
        init => scale = !float.IsFinite(value) || value <= 0.01f ? 1f : Math.Clamp(value, 0.65f, 1.80f);
    }
    public float X { get; init; }
    public float Y { get; init; }
    public PlannerNodeStatus Status { get; init; }
    public WikiIconRef? Icon { get; init; }
    public WikiLinkTarget? LinkTarget { get; init; }
    public int? ItemId { get; init; }
    public string? ModItemFullName { get; init; }
    public int? NpcId { get; init; }
    public int Count { get; init; } = 1;
}
public enum PlannerEdgeStyle { Arrow, Plain }
public sealed record PlannerImportNode(string LocalKey,string Title,WikiIconRef? Icon,WikiLinkTarget? LinkTarget,
    int? ItemId=null,int? NpcId=null,int Count=1,string Note="")
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SelectedRecipe { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecipeRequirement? MaterialRequirement { get; init; }
    public float? OffsetX { get; init; }
    public float? OffsetY { get; init; }
}
public sealed record PlannerImportEdge(string FromKey,string ToKey,PlannerEdgeStyle Style=PlannerEdgeStyle.Arrow,string Label="");
public sealed record PlannerEdge(string Id,string FromNodeId,string ToNodeId,string Label = "")
{
    public PlannerEdgeStyle Style { get; init; } = PlannerEdgeStyle.Arrow;
}
public enum PlannerStrokeStyle { Freehand, Line, Arrow, Dashed, Dotted }
public sealed record PlannerStrokePoint(float X, float Y);
public sealed record PlannerStroke
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public PlannerStrokeStyle Style { get; init; } = PlannerStrokeStyle.Freehand;
    public string ColorHex { get; init; } = "#FFE745";
    public float Thickness { get; init; } = 2.5f;
    public List<PlannerStrokePoint> Points { get; init; } = [];
}
public sealed record PlannerTextAnnotation
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Text { get; init; } = "";
    public float X { get; init; }
    public float Y { get; init; }
    public string? BoundNodeId { get; init; }
    public string ColorHex { get; init; } = "#FFF4CC";
    public float Scale { get; init; } = 1f;
}
public sealed record PlannerBoard
{
    internal bool IsBlank=>Nodes.Count==0 && Texts is not {Count:>0} && Strokes is not {Count:>0};
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "规划板";
    public float ViewOffsetX { get; init; }
    public float ViewOffsetY { get; init; }
    public float Zoom { get; init; } = 1f;
    public List<PlannerNode> Nodes { get; init; } = [];
    public List<PlannerEdge> Edges { get; init; } = [];
    public List<PlannerTextAnnotation> Texts { get; init; } = [];
    public List<PlannerStroke> Strokes { get; init; } = [];
}
