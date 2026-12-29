namespace TerrariaInGameWiki;

public enum AdventureStage { PreBoss, PostEye, PostEvilBoss, PostSkeletron, EarlyHardmode, PostMech, PostPlantera, PostGolem, PostMoonLord }
public enum AiChatMode { FullK, MinimalL, PlannerPopup, QuickTab }
public enum AiActivityStage { Idle, CapturingContext, CompactingMemory, Thinking, Parsing, UsingTool }
public sealed record AiPersonaPreset(string Id,string Name,string Description,string Prompt,bool IsBuiltIn=false);
public sealed record AiStoredMessage(string Role,string Content,DateTimeOffset Timestamp)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AiQuestionOptions? QuestionOptions {get;init;}
    internal string ReadableContent()=>Role=="assistant"?AiToolText.Historical(Content):Content;
    public IReadOnlyList<string> QuickReplies { get; init; } = [];
    public AiPlanProposal? Proposal { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AiVerifiedRecipe? VerifiedRecipe {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CommunityReference {get;init;}
    public AiAgentReceipt? Agent {get;init;}
    public AiApplyPlanResult? ApplyResult { get; init; }
}
public sealed record AiConversationSession
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Title { get; init; } = WikiL10n.T("新冒险","New adventure");
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
    public IReadOnlyList<AiStoredMessage> Messages { get; init; } = [];
    public string MemorySummary { get; init; } = "";
    public int CompactedMessageCount { get; init; }
}
