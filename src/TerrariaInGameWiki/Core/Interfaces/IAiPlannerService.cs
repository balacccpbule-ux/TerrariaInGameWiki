using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public interface IAiPlannerService
{
    event Action<AiActivityProgress>? ToolProgress;
    AiAgentActionResult ResolveAgentConfirmation(string id,bool execute);
    AiAgentActionResult UndoAgentAction(string id);
    AiPlannerSettings LoadSettings();
    void SaveSettings(AiPlannerSettings settings);
    void SaveSettings(AiPlannerSettings settings,bool allowClearApiKey);
    IReadOnlyList<AiPersonaPreset> GetAllPersonas();
    bool UpsertCustomPersona(AiPersonaPreset persona);
    bool DeleteCustomPersona(string id);
    IReadOnlyList<WikiInline> ParseAssistantRichText(string assistantText);
    IReadOnlyList<AiConversationSession> GetSessions();
    AiConversationSession? GetActiveSession();
    AiConversationSession CreateSession(string? title=null);
    bool SwitchSession(string sessionId);
    bool RenameSession(string sessionId,string title);
    bool DeleteSession(string sessionId);
    Task<AiAssistantTurn> ChatAsync(AiPlannerSettings settings,string userText,AiChatMode mode,
        IProgress<AiActivityStage>? progress=null,CancellationToken cancellationToken=default);
    Task<AiAssistantTurn> RegenerateAsync(AiPlannerSettings settings,AiChatMode mode,
        IProgress<AiActivityStage>? progress=null,CancellationToken cancellationToken=default);
    Task<bool> CompactActiveSessionAsync(AiPlannerSettings settings,IProgress<AiActivityStage>? progress=null,
        CancellationToken cancellationToken=default);
    AiContextSnapshot CaptureContext();
    Task<AiAssistantTurn> ChatAsync(AiPlannerSettings settings,AiContextSnapshot context,
        IReadOnlyList<AiChatMessage> messages,CancellationToken cancellationToken=default);
    Task<AiConnectionTestResult> TestConnectionAsync(AiPlannerSettings settings,CancellationToken cancellationToken=default);
    AiApplyPlanResult ApplyProposal(AiPlanProposal proposal,bool createBoard,bool postTodos);
}
