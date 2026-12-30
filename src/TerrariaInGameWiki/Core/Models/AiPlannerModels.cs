using System.Text.Json.Serialization;

namespace TerrariaInGameWiki;

public sealed record AiPlannerSettings
{
    public string ProviderPreset { get; init; } = "DeepSeek";
    public string EndpointUrl { get; init; } = "https://api.deepseek.com/v1/chat/completions";
    public string Model { get; init; } = "deepseek-flash";
    public string ApiKey { get; init; } = "";
    public string? ApiKeyOrigin { get; init; }
    public bool AiEnabled { get; init; }
    public bool AutoTranslateWiki { get; init; }
    public bool AutoTranslateNewMods { get; init; } = true;
    public string WikiTargetLanguage { get; init; } = "";
    public bool WikiTranslationChoiceMade { get; init; }
    public bool StoryPlayMode { get; init; } = true;
    public bool FullDeepThinking {get;init;}=true;
    public bool FullWebSearch {get;init;}=true;
    public bool AdviceOnly {get;init;}
    [System.Text.Json.Serialization.JsonIgnore] internal bool CommunityQuery {get;init;}
    public string ActivePersonaId { get; init; } = "nameless";
    public IReadOnlyList<AiPersonaPreset> CustomPersonas { get; init; } = [];
    internal const int DefaultOutput=6144,DefaultHistory=48,CloudTimeout=45,LocalTimeout=180;
    internal const int MinTimeout=10,MaxTimeout=180;
    private int maxOutputTokens=DefaultOutput,contextWindowMessages=DefaultHistory;
    public int MaxOutputTokens { get=>maxOutputTokens; init=>maxOutputTokens=Math.Clamp(value,1024,16384); }
    public int ContextWindowMessages { get=>contextWindowMessages; init=>contextWindowMessages=Math.Clamp(value,12,100); }
    private float temperature = 0.4f;
    private int? timeoutSeconds;
    [JsonInclude] internal bool TimeoutConfigured { get; init; }
    internal bool IsLocal => Uri.TryCreate(EndpointUrl,UriKind.Absolute,out var endpoint) && AiProviderImporter.IsLoopback(endpoint);
    internal bool CompactLocal => IsLocal && ContextWindowMessages<=24 && MaxOutputTokens<=2048;
    internal int LocalHistoryCharacters => MaxOutputTokens<=1024?1800:4200;
    internal int DefaultTimeout => IsLocal ? LocalTimeout : CloudTimeout;
    public float Temperature
    {
        get => temperature;
        init => temperature = float.IsFinite(value) ? Math.Clamp(value,0,1.5f) : 0.4f;
    }
    public int TimeoutSeconds { get => timeoutSeconds??DefaultTimeout; init => timeoutSeconds = Math.Clamp(value,MinTimeout,MaxTimeout); }

    // Resolve an implicit timeout before replacing the endpoint. Only a deliberate
    // reset in General should pick a new default for the current host.
    internal AiPlannerSettings WithEndpoint(string id,string url) =>
        this with {ProviderPreset=id,EndpointUrl=url,TimeoutSeconds=TimeoutSeconds};

    internal AiPlannerSettings Tune(AiRequestProfile profile)
    {
        var (history,output,seconds)=profile switch
        {
            AiRequestProfile.LowVram=>(12,1024,LocalTimeout),
            AiRequestProfile.Local=>(24,2048,LocalTimeout),
            _=>(DefaultHistory,DefaultOutput,DefaultTimeout)
        };
        return this with {ContextWindowMessages=history,MaxOutputTokens=output,TimeoutSeconds=seconds};
    }
    public override string ToString() => nameof(AiPlannerSettings);
}

internal enum AiRequestProfile { Default, Local, LowVram }

public sealed record AiProviderPreset(string Id,string DisplayName,string EndpointUrl,string DefaultModel,
    bool RequiresApiKey=true,bool IsAnthropic=false);

public static class AiPlannerPresets
{
    public static readonly IReadOnlyList<AiProviderPreset> All=[
        new("DeepSeek","DeepSeek","https://api.deepseek.com/v1/chat/completions","deepseek-chat"),
        new("OpenAI","OpenAI","https://api.openai.com/v1/chat/completions","gpt-4o-mini"),
        new("Claude","Claude","https://api.anthropic.com/v1/messages","claude-sonnet-4-20250514",true,true),
        new("Gemini","Gemini","https://generativelanguage.googleapis.com/v1beta/openai/chat/completions","gemini-2.5-flash"),
        new("OpenRouter","OpenRouter","https://openrouter.ai/api/v1/chat/completions","openai/gpt-4o-mini"),
        new("Groq","Groq","https://api.groq.com/openai/v1/chat/completions","llama-3.3-70b-versatile"),
        new("xAI","xAI (Grok)","https://api.x.ai/v1/chat/completions","grok-3-mini"),
        new("Mistral","Mistral","https://api.mistral.ai/v1/chat/completions","mistral-small-latest"),
        new("Together","Together","https://api.together.xyz/v1/chat/completions","meta-llama/Llama-3.3-70B-Instruct-Turbo"),
        new("SiliconFlow","SiliconFlow","https://api.siliconflow.cn/v1/chat/completions","Qwen/Qwen2.5-72B-Instruct"),
        new("Qwen","Qwen","https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions","qwen-plus"),
        new("Kimi","Kimi","https://api.moonshot.cn/v1/chat/completions","moonshot-v1-8k"),
        new("Zhipu","Zhipu GLM","https://open.bigmodel.cn/api/paas/v4/chat/completions","glm-4-flash"),
        new("Ollama","Ollama","http://localhost:11434/v1/chat/completions","qwen2.5:7b",false),
        new("LM Studio","LM Studio","http://localhost:1234/v1/chat/completions","local-model",false),
        new("Custom","Custom","","")
    ];

    public static AiProviderPreset? Find(string? preset)
    {
        if(string.IsNullOrWhiteSpace(preset))return null;
        string key=preset.Trim();
        foreach(var p in All)
        {
            if(string.Equals(p.Id,key,StringComparison.OrdinalIgnoreCase) ||
               string.Equals(p.DisplayName,key,StringComparison.OrdinalIgnoreCase))
                return p;
        }
        return key.ToLowerInvariant() switch
        {
            "anthropic" => Find("Claude"),
            "google" => Find("Gemini"),
            "grok" => Find("xAI"),
            "dashscope" or "tongyi" or "通义千问" => Find("Qwen"),
            "moonshot" => Find("Kimi"),
            "glm" or "bigmodel" or "智谱" => Find("Zhipu"),
            "硅基流动" => Find("SiliconFlow"),
            "lmstudio" => Find("LM Studio"),
            _ => null
        };
    }

    public static AiPlannerSettings GetPreset(string preset)
    {
        if(Find(preset) is {} found)
            return new() { ProviderPreset=found.Id, EndpointUrl=found.EndpointUrl, Model=found.DefaultModel };
        return new();
    }
}

internal enum AiDodgePattern { None,EyeCharge,SlimeTeleport }
public sealed record AiSummonStatus(string Item,string Boss,string Condition,string Current)
{
    public long BackpackCount {get;init;}
    internal AiDodgePattern Dodge {get;init;}
}

public sealed record AiContextSnapshot
{
    internal bool IncludeModSearch {get;init;}=true;
    [JsonIgnore] public string WorldKey { get; init; } = "";
    public AdventureStage Stage { get; init; }
    public bool DefeatedMoonLord { get; init; }
    public string StageHeading { get; init; } = "";
    public string DifficultyLabel { get; init; } = "";
    public string EvilBiome { get; init; } = "";
    public bool IsHardmode { get; init; }
    public string WorldPeriod {get;init;}="";
    public IReadOnlyList<AiSummonStatus> CarriedSummons {get;init;}=[];
    public IReadOnlyList<string> DefeatedBosses { get; init; } = [];
    public string InferredClass { get; init; } = "";
    public int MaxLife { get; init; }
    public int MaxMana { get; init; }
    public IReadOnlyList<string>? HousedNpcs {get;init;}
    public string HeldItem {get;init;}="";
    public IReadOnlyList<string> EquippedArmor { get; init; } = [];
    public IReadOnlyList<string> TopWeapons { get; init; } = [];
    public IReadOnlyList<string> EquippedAccessories { get; init; } = [];
    public IReadOnlyList<string> ActiveTodoTitles { get; init; } = [];
    public string CurrentBoardName { get; init; } = "";
    public IReadOnlyList<string> CurrentBoardNodes { get; init; } = [];
    public IReadOnlyList<string> InstalledMods { get; init; } = [];
    public string SummaryLine { get; init; } = "";
}

public sealed record AiChatMessage(string Role,string Content);
public sealed record AiAssistantTurn(bool Success,string? ErrorMessage,string AssistantText,
    IReadOnlyList<string> QuickReplies,AiPlanProposal? Proposal)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AiVerifiedRecipe? VerifiedRecipe {get;init;}
    public AiAgentReceipt? Agent {get;init;}
}
public sealed record AiConnectionTestResult(bool Success,long ElapsedMilliseconds,string Message);
public abstract record AiProposedGoal
{
    public required string Title { get; init; }
    public string Note { get; init; } = "";
    public int RequiredCount { get; init; } = 1;
    public string? ResolvedEntryId { get; init; }
    public WikiIconRef? Icon { get; init; }
    public WikiLinkTarget? LinkTarget { get; init; }
    public int? ItemId { get; init; }
    public int? NpcId { get; init; }
    public bool IsVerifiedEntity => ResolvedEntryId is not null;
}
public sealed record AiProposedNode : AiProposedGoal
{
    public required string LocalKey { get; init; }
    public string? ParentKey { get; init; }
}
public sealed record AiProposedSubTask : AiProposedGoal
{
    public string LocalKey { get; init; } = Guid.NewGuid().ToString("N");
    public string? ParentKey { get; init; }
    public int Depth { get; init; } = 1;
}
public sealed record AiProposedTodo : AiProposedGoal
{
    public IReadOnlyList<AiProposedSubTask> SubTasks { get; init; } = [];
}
public sealed record AiPlanProposal(string BoardTitle,IReadOnlyList<AiProposedNode> Nodes,IReadOnlyList<AiProposedTodo> Todos)
{
    public string ProposalId { get; init; } = Guid.NewGuid().ToString("N");
    public required string WorldKey { get; init; }
}

public enum AiApplyStatus { NotRequested, Empty, Applied, Failed }
public sealed record AiApplyPlanResult(string? CreatedBoardId,string? CreatedBoardName,int CreatedNodeCount,int CreatedTodoCount)
{
    public AiApplyStatus BoardStatus { get; init; }
    public AiApplyStatus TodoStatus { get; init; }
    public string? ErrorMessage { get; init; }
}
