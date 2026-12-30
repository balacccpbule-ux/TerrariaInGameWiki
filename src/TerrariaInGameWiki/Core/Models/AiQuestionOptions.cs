namespace TerrariaInGameWiki;

public sealed record AiQuestionOptions(int Topic=-1,int Depth=0)
{
    internal static readonly string[] Topics=["接下来做什么？","这身先换哪件？","家里能做什么？","下个 Boss 怎么准备？","这件值得留吗？","安排今天的计划"];
    internal static readonly string[] Goals=[
        "根据当前进度，给我一个探索方向。",
        "保留当前玩法，结合身上装备和库存，优先建议换哪一件？",
        "核对个人库存、附近箱子和魔法存储，哪些装备的材料已够？还要什么制作条件？",
        "结合当前进度、难度和装备，下一场首领战先准备什么？",
        "结合当前玩法和实际合成用途，这件物品值得留吗？",
        "结合待办和库存，选一件今天值得做的事。"];
    internal static readonly string[] Levels=["给点方向","帮我比较","展开攻略","智能"];
    internal static readonly string[] Details=["只给一条简短提示，不透露后续首领和奖励。",
        "给一个省事方案和一个提升更大的方案，说明取舍。",
        "在防剧透设置允许的范围内，列出来源、库存缺口和步骤。","根据本轮问题自动选择回答方式。"];
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BoardId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BoardName {get;init;}
    public bool Automatic {get;init;}
    public bool FactOnly {get;init;}
    internal const int AutoDepth=3;
    internal AiQuestionOptions Resolve(string text)
    {
        if(SafeDepth!=AutoDepth)return this;
        string q=text.Trim().ToLowerInvariant();
        bool Has(params string[] words)=>words.Any(w=>q.Contains(w,StringComparison.Ordinal));
        bool avoid=Has("别剧透","不要剧透","不剧透","无剧透","暗示","只提示","no spoiler","without spoiler","don't spoil","hint");
        bool compare=Has("对比","比较","区别","取舍","哪个好","哪个更","还是","二选一","换哪","哪个强","哪把好","compare"," vs ","versus","better","which one","which should"," or ");
        bool guide=Has("攻略","流程","详细","怎么合成","合成树","合成路线","怎么做","缺什么","缺哪些","哪些材料","准备","配装","规划","怎么打","步骤",
            "walkthrough","step by step","how to craft","how do i craft","recipe","loadout","prepare","plan ","how to beat","how do i beat");
        bool hint=avoid || (!compare && !guide && Has("提示","方向","探索","下一步","接下来","what next","explore"));
        int depth=hint?0:compare?1:guide?2:0;
        return this with {Topic=-1,Depth=depth,Automatic=true,FactOnly=!hint&&!compare&&!guide};
    }
    internal int SafeTopic=>Topic>=0 && Topic<Topics.Length?Topic:-1;
    internal int SafeDepth=>Depth>=0 && Depth<Levels.Length?Depth:0;
    // Full chat is always free-form, including profiles written by the old topic picker.
    internal AiQuestionOptions ForMode(AiChatMode mode)=>mode==AiChatMode.FullK
        ? this with {Topic=-1,Depth=SafeDepth} : new(SafeTopic,SafeDepth==AutoDepth?0:SafeDepth){BoardId=BoardId,BoardName=BoardName};
    internal string Caption=>(Automatic?"智能 → ":"")+(FactOnly?"简答":SafeTopic<0?Levels[SafeDepth]:Topics[SafeTopic]+"  ·  "+Levels[SafeDepth]);
    internal string Description=>FactOnly?"直接回答当前问题，不额外展开攻略或泄露后续进度。":(SafeTopic<0?"":Goals[SafeTopic]+"\n")+Details[SafeDepth];
    internal string Block=>WikiL10n.IsChinese?"【本轮提问选项】"+Caption+"\n"+Description:
        "[Reply style] "+(SafeTopic<0?"":Goals[SafeTopic]+"\n")+(FactOnly?"Answer briefly without spoilers.":SafeDepth switch{
            1=>"Compare the options and explain tradeoffs.",2=>"Give sources, missing items and practical steps within the spoiler limit.",
            _=>"Give just the next hint without spoilers."});
    internal string Question(string raw)=>string.IsNullOrWhiteSpace(raw) && SafeTopic>=0?Topics[SafeTopic]:raw;
}
internal sealed record AiAskProfile(bool Direct=false,AiQuestionOptions? Options=null);
