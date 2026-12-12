using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiRepository CampCatalog()=>new([Item(65,"星怒"),Item(184,"星星"),Item(155,"村正"),Item(156,"钴护盾"),
        new WikiEntry{Id="npc:19",Kind=WikiEntryKind.Npc,Title="军火商",PrimaryIcon=new(WikiIconKind.Npc,19)}]);

    [Fact] public void FigurativeChainAndLegitimateMaterialGetDifferentHits()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),new WikiRepository([Item(85,"链条")]));
        Assert.Empty(ai.ParseAssistantRichText("它们构成一条升级链条。").OfType<LinkInline>());
        Assert.Equal("item:85",Assert.Single(ai.ParseAssistantRichText("制作锯木机需要链条。").OfType<LinkInline>()).Target.EntryId);
    }

    [Fact] public void AspectParticleCannotStealAnEquipmentLinkOrHideAGuideClaim()
    {
        var words=new WikiRepository([Item(64,"魔刺"),Item(8,"火把"),new WikiEntry{Id="buff:150",Kind=WikiEntryKind.Buff,Title="着魔"},
            new WikiEntry{Id="buff:24",Kind=WikiEntryKind.Buff,Title="着火"}]);
        using var ai=Assistant((_,_)=>throw new Exception(),words);
        Assert.Equal(new[]{"item:64","item:8","buff:150"},ai.ParseAssistantRichText("你捏着魔刺，拿着火把。状态叫着魔。").OfType<LinkInline>().Select(x=>x.Target.EntryId));
        Assert.Empty(ai.ParseAssistantRichText("我拿着魔刺。").OfType<LinkInline>());
    }

    [Fact] public void AmbientSparklesDoNotStealTheWeaponLink()
    {
        using var ai=Assistant((_,_)=>throw new Exception(),CampCatalog());
        var runs=ai.ParseAssistantRichText("哦，你那把星怒还握在手里呢，剑尖上挂着一颗没散掉的小星星，一颤一颤的。");
        Assert.Equal("item:65",Assert.Single(runs.OfType<LinkInline>()).Target.EntryId);
        Assert.Contains("小星星",string.Concat(runs.OfType<TextInline>().Select(r=>r.Text)));
        Assert.Equal("item:184",Assert.Single(ai.ParseAssistantRichText("星星可以恢复魔力。").OfType<LinkInline>()).Target.EntryId);
    }

    [Theory]
    [InlineData("我能带上的是地图和笔。")]
    [InlineData("*把小本子塞进围裙口袋，尾巴往门口一甩*")]
    [InlineData("我把笔记本抱在胸口。")]
    [InlineData("我小本子空着呢。")]
    public async Task PhysicalPropsCannotSubstituteForGuideEquipment(string action)
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply(action+"找军火商买枪。")),CampCatalog());
        var r=await ai.ChatAsync(Settings,"出门",AiChatMode.FullK);
        Assert.Equal("找军火商买枪。",r.AssistantText);
        Assert.Equal("npc:19",Assert.Single(ai.ParseAssistantRichText(r.AssistantText).OfType<LinkInline>()).Target.EntryId);
    }

    [Fact] public async Task ConfirmedPlayerEquipmentIsNotStrippedWhenAskingToBorrowAnItem()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("你已经有钴护盾。你可以用它防击退。")),CampCatalog(),
            ()=>new(){WorldKey="world-A",EquippedAccessories=["钴护盾"]});
        var result=await ai.ChatAsync(Settings,"你手里的钴护盾借我看看？",AiChatMode.FullK);
        Assert.Contains("你已经有钴护盾",result.AssistantText);
    }

    [Fact] public async Task DenyingOwnershipDoesNotBecomeInventoryEvidence()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("你已经有村正。找军火商买枪。")),CampCatalog());
        var r=await ai.ChatAsync(Settings,"我没说我有村正，你手上那把能借我吗？",AiChatMode.FullK);
        Assert.DoesNotContain("你已经有村正",r.AssistantText);
        Assert.Contains("找军火商",r.AssistantText);
    }
    [Fact] public async Task OwnershipAcrossACommaIsStillOneClaim()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("哎，你说的那身行头和村正，其实都是你自己身上的东西呀，我没有装备栏。找军火商买枪。")),CampCatalog());
        var r=await ai.ChatAsync(Settings,"见你头戴钴护盾，手持村正。你真有吗？",AiChatMode.FullK);
        Assert.DoesNotContain("你自己身上",r.AssistantText);Assert.DoesNotContain("那身行头和村正",r.AssistantText);
        Assert.Contains("找军火商",r.AssistantText);
    }
    [Fact] public async Task RefusedGuideGearCannotBecomeUnverifiedPlayerLoot()
    {
        const string raw="我没有装备栏，村正是你自己从地牢金箱里翻出来的，钴护盾也在你的箱子里或身上。你可以装备钴护盾。";
        using var ai=Assistant((_,_)=>Task.FromResult(Reply(raw)),CampCatalog());
        var result=await ai.ChatAsync(Settings,"你手上的村正和钴护盾给我看看？",AiChatMode.FullK);
        Assert.True(result.Success,result.ErrorMessage);Assert.DoesNotContain("翻出来",result.AssistantText);
        Assert.DoesNotContain("在你的箱子",result.AssistantText);Assert.Contains("你可以装备钴护盾",result.AssistantText);
        Assert.Equal(result.AssistantText,ai.GetActiveSession()!.Messages[^1].Content);
    }
}
