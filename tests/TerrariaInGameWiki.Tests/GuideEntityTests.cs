using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiRepository GuideCatalog()=>new([
        Item(37,"护目镜"),Item(8,"火把"),Item(4876,"森林晶塔"),Item(1574,"商人"),Item(4917,"洞穴晶塔"),
        new WikiEntry{Id="npc:22",Title="向导",EnglishTitle="Guide",Kind=WikiEntryKind.Npc,PrimaryIcon=new(WikiIconKind.Npc,22)},
        new WikiEntry{Id="npc:17",Title="商人",Kind=WikiEntryKind.Npc,PrimaryIcon=new(WikiIconKind.Npc,17)},
        new WikiEntry{Id="npc:38",Title="爆破专家",Kind=WikiEntryKind.Npc,PrimaryIcon=new(WikiIconKind.Npc,38)},
        new WikiEntry{Id="npc:160",Title="松露人",Kind=WikiEntryKind.Npc,PrimaryIcon=new(WikiIconKind.Npc,160)}]);

    [Fact] public void UnmarkedAndBoldGuideRowsLinkTheCorrectObjects()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),GuideCatalog());
        var rows=ai.ParseAssistantRichText("• **森林晶塔** → 商人，放森林\n• 洞穴晶塔 → 爆破专家，放地下洞穴。");
        Assert.Equal(new[]{"item:4876","npc:17","item:4917","npc:38"},rows.OfType<LinkInline>().Select(r=>r.Target.EntryId));
        Assert.All(rows.OfType<LinkInline>(),r=>Assert.NotNull(r.LeadingIcon));
    }

    [Theory]
    [InlineData("*推了推[[护目镜]]* 你可以戴护目镜。")]
    [InlineData("*尾巴竖起来，护目镜后眼睛亮得像点了火把* 你可以戴护目镜。")]
    [InlineData("我的装备是护目镜。你可以戴护目镜。")]
    [InlineData("（扶了扶护目镜）你可以戴护目镜。")]
    [InlineData("我有一副护目镜。你可以戴护目镜。")]
    [InlineData("这副护目镜是我的。你可以戴护目镜。")]
    [InlineData("我戴着一副护目镜，你可以戴护目镜。")]
    public async Task InvalidGuideEquipmentIsRemovedBeforeStorageWhilePlayerAdviceSurvives(string reply)
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply(reply)),GuideCatalog());
        var turn=await ai.ChatAsync(Settings,"装备怎么用？",AiChatMode.FullK);
        Assert.True(turn.Success,turn.ErrorMessage);
        Assert.Equal("你可以戴护目镜。",turn.AssistantText);
        Assert.Equal(turn.AssistantText,ai.GetActiveSession()!.Messages[^1].Content);
        var links=ai.ParseAssistantRichText(turn.AssistantText).OfType<LinkInline>();
        Assert.Equal("item:37",Assert.Single(links).Target.EntryId);
    }
    [Fact] public void ExplicitMarkersDoNotCreateFakeEntitiesOrOverrideAComparison()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),GuideCatalog());
        var rows=ai.ParseAssistantRichText("眼睛亮得像 [[火把]] 一样。\n*你可以戴护目镜*。未知：[[火把不存在]]。\n蘑菇晶塔 → 蘑菇人。\n挂画《商人》。");
        Assert.Equal(new[]{"item:37","npc:160","item:1574"},rows.OfType<LinkInline>().Select(r=>r.Target.EntryId));
    }

    [Fact] public async Task APlayerMentionCannotLicenseAFollowingGuideClaim()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("你戴着护目镜时我也戴着护目镜。去找商人购买森林晶塔。")),GuideCatalog());
        var answer=await ai.ChatAsync(Settings,"查询",AiChatMode.FullK);
        Assert.Equal("去找商人购买森林晶塔。",answer.AssistantText);
    }
    [Fact] public async Task OldAssistantClaimsAreNotReplayedAsFactsAndTheUserQuoteSurvives()
    {
        const string playerQuote="你刚说「我戴着护目镜」，这是真的吗？";
        using var ai=Assistant(async(req,ct)=>{
            using var doc=System.Text.Json.JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var history=doc.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            Assert.DoesNotContain(history,m=>m.GetProperty("role").GetString()=="assistant" &&
                m.GetProperty("content").GetString()!.Contains("我戴着护目镜"));
            Assert.Equal(playerQuote,history[^1].GetProperty("content").GetString());
            return Reply("我是百科向导，没有游戏角色的装备栏。");
        },GuideCatalog());
        var turn=await ai.ChatAsync(Settings,ai.CaptureContext(),[new("assistant","我戴着护目镜。"),new("user",playerQuote)]);
        Assert.True(turn.Success,turn.ErrorMessage);
    }

    [Fact] public async Task FilteringDialoguePreservesTheStructuredProposal()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("我推了推护目镜。你可以戴护目镜。\n"+PlanJson)),GuideCatalog());
        var result=await ai.ChatAsync(Settings,"给我个方案",AiChatMode.FullK);
        Assert.Equal("你可以戴护目镜。",result.AssistantText);Assert.NotNull(result.Proposal);
        Assert.NotEmpty(result.Proposal!.Nodes);Assert.Equal(result.Proposal.ProposalId,ai.GetActiveSession()!.Messages[^1].Proposal?.ProposalId);
    }

    [Fact] public void AnAsideMayDescribeThePlayerWithoutGivingTheGuideEquipment()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),GuideCatalog());
        var runs=ai.ParseAssistantRichText("*看向你刚摆好的森林晶塔* 森林晶塔好像暂时买不到。");
        Assert.Contains(runs.OfType<TextInline>(),i=>i.Text.Contains("你刚摆好的森林晶塔"));
        Assert.Equal("item:4876",Assert.Single(runs.OfType<LinkInline>()).Target.EntryId);
    }

    [Fact] public async Task AReplyWithOnlyFictionalEquipmentProducesANeutralAnswer()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("*扶了扶自己的护目镜*")),GuideCatalog());
        var result=await ai.ChatAsync(Settings,"你戴的什么？",AiChatMode.MinimalL);
        Assert.DoesNotContain("护目镜",result.AssistantText);
        Assert.Contains("没有游戏角色的装备栏",result.AssistantText);
        Assert.Equal(result.AssistantText,ai.ForMode(AiChatMode.MinimalL).GetActiveSession()!.Messages[^1].Content);Assert.Null(ai.GetActiveSession());
        Assert.Empty(ai.ParseAssistantRichText(result.AssistantText).OfType<LinkInline>());
        Assert.Equal("npc:22",Assert.Single(ai.ParseAssistantRichText("我是你的向导。去找向导查配方。").OfType<LinkInline>()).Target.EntryId);
    }

    [Fact] public void LegitimateFirstPersonAdviceAndQuotedPlayerEquipmentArePreserved()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),GuideCatalog());
        var rows=ai.ParseAssistantRichText("我建议你装备护目镜。你的背包里有火把。");
        Assert.Equal(new[]{"item:37","item:8"},rows.OfType<LinkInline>().Select(r=>r.Target.EntryId));
        Assert.Empty(ai.ParseAssistantRichText("*尾巴晃了晃* 眼睛亮得像火把。").OfType<LinkInline>());
    }
}
