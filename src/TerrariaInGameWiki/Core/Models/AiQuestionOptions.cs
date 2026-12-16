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
    internal static readonly string[] Levels=["给点方向","帮我比较","展开攻略"];
    internal static readonly string[] Details=["只给一条简短提示，不透露后续首领和奖励。",
        "给一个省事方案和一个提升更大的方案，说明取舍。",
        "在防剧透设置允许的范围内，列出来源、库存缺口和步骤。"];
    internal int SafeTopic=>Topic>=0 && Topic<Topics.Length?Topic:-1;
    internal int SafeDepth=>Depth>=0 && Depth<Levels.Length?Depth:0;
    // Full chat is always free-form, including profiles written by the old topic picker.
    internal AiQuestionOptions ForMode(AiChatMode mode)=>new(mode==AiChatMode.FullK?-1:SafeTopic,SafeDepth);
    internal string Caption=>SafeTopic<0?Levels[SafeDepth]:Topics[SafeTopic]+"  ·  "+Levels[SafeDepth];
    internal string Description=>(SafeTopic<0?"":Goals[SafeTopic]+"\n")+Details[SafeDepth];
    internal string Block=>"【本轮提问选项】"+Caption+"\n"+Description;
    internal string Question(string raw)=>string.IsNullOrWhiteSpace(raw) && SafeTopic>=0?Topics[SafeTopic]:raw;
}
internal sealed record AiAskProfile(bool Direct=false,AiQuestionOptions? Options=null);
