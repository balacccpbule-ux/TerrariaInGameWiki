using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void OnlyExplicitProviderSelectionCanOverrideRankedCandidates()
    {
        var first=new AiVerifiedRecipe("item:1",new string('A',64),"目标","Terraria",1,[],[],[],false);
        var second=first with {Key=new string('B',64)};
        var options=new AiRouteOptions([first,second],null);
        Assert.Same(first,options.Select("玩家备注 "+second.Key));
        Assert.Same(first,options.Select("{\"recipe_key\": [1]}"));
        Assert.Same(first,options.Select("{\"recipe_key\":\"unknown\"}"));
        Assert.Same(second,options.Select("引用 "+first.Key+"\n```json\n{\"recipe_key\":\""+second.Key+"\"}\n```"));
    }

    [Fact]
    public async Task NamedOwnerAndContinuationUseTheOriginalRegistration()
    {
        var baseRecipe=Recipe(1,1,(2,1),(3,1)) with {Index=12,StableKey="vanilla"};
        var alt=Recipe(1,1,(2,1),(4,1)) with {Index=13,Owner="FixtureMod",StableKey="alternate"};
        var other=alt with {Index=14,Owner="AnotherMod",StableKey="other"};
        var items=new WikiRepository([Item(1,"幽灵靴",null,baseRecipe,other,alt),Item(2,"赫尔墨斯靴"),Item(3,"火箭靴"),Item(4,"云朵瓶")]);
        slots.AddRange([(2,1),(4,1)]);
        using var ai=Assistant((_,_)=>throw new Exception(),items);
        var w=Workspace(ai);await w.CaptureWorkshopInputs(default);var names=new AiEntityNames(items);
        string question="赫尔墨斯靴和云朵瓶能合成幽灵靴吗？";
        var vanilla=w.VerifyRecipes("原版配方："+question,names.Mentions(question).ToArray(),null)!;
        var missing=Assert.Single(vanilla.Choices);
        Assert.False(missing.Ready);Assert.Contains("云朵瓶不用于",vanilla.Answer(missing,question));
        var mod=w.VerifyRecipes("FixtureMod 的配方："+question,names.Mentions(question).ToArray(),null)!;
        var correct=Assert.Single(mod.Choices);Assert.True(correct.Ready);Assert.Equal("alternate",correct.Key);
        Assert.Equal(correct.Key,Assert.Single(w.VerifyRecipes("这条配方现在够吗？",[],correct)!.Choices).Key);
        Assert.Empty(w.VerifyRecipes("这条配方现在够吗？",[],correct with {Key="removed"})!.Choices);
    }

    [Fact]
    public async Task OrdinaryAdviceSeparatesHeldWornCarriedAndUnsyncedChests()
    {
        var names=new AiEntityNames(repo);
        using var ai=Assistant((_,_)=>throw new Exception());
        var w=Workspace(ai);ai.Agent.GetBackpack=()=>[new(0,3,"木材",2)];
        await w.CaptureFactInputs(true,default);
        var ctx=new AiContextSnapshot{HeldItem="木材",EquippedAccessories=["中间件"]};
        string Check(string s)=>AiPlayerAttribution.Verify(s,"下一步做什么？",names,ctx,w,[]);
        Assert.Equal("当前手持的是木材。",Check("你手里拿着矿石。"));
        Assert.Equal("当前装备栏中未查到矿石。",Check("你已经戴着矿石。"));
        Assert.Equal("你戴着中间件。",Check("你戴着中间件。"));
        Assert.Contains("木材有 2 个",Check("你的背包里有木材 9 个。"));
        Assert.Contains("未同步",Check("你的箱子里有矿石。"));
        Assert.Equal("如果先拾取矿石，你的背包里有矿石就能用。",Check("如果先拾取矿石，你的背包里有矿石就能用。"));
    }

    [Theory]
    [InlineData(true,true,"已为护士分配住房")]
    [InlineData(true,false,"没有查到护士已分配的住房")]
    [InlineData(false,false,"入住状态尚未核实")]
    public void HousingAdviceDistinguishesConfirmedAbsentAndUnavailable(bool snapshot,bool housed,string expected)
    {
        var names=new AiEntityNames(new WikiRepository([new WikiEntry{Id="npc:nurse",Kind=WikiEntryKind.Npc,Title="护士"}]));
        var context=new AiContextSnapshot{HousedNpcs=snapshot?(housed?["护士"]:[]):null};
        string Check(string s)=>AiHousingFacts.Verify(s,"护士在哪？",names,context);
        Assert.Contains(expected,Check("护士已经入住了。"));
        Assert.Contains(expected,AiHousingFacts.Verify("大概吧。","护士已经入住了吗？一句话。",names,context));
        Assert.Equal("护士可以治疗玩家。",Check("护士可以治疗玩家。"));
        Assert.Equal("如果有合适住房，护士已经入住时就能去找她。",Check("如果有合适住房，护士已经入住时就能去找她。"));
    }

    [Fact]
    public void ShortAnswersRetainActualAnswerAfterGreetingAndHeading()
    {
        const string text="好的。\n【商店】找哥布林工匠买。\n他也出售工匠作坊。\n先到洞穴找到他。";
        Assert.Equal("找哥布林工匠买。",AiShortAnswer.Preview(text,"一句话，找谁买？"));
        Assert.Null(AiShortAnswer.Preview(text,"详细说说在哪里买。"));
        Assert.Null(AiShortAnswer.Preview("找哥布林工匠买。","一句话，找谁买？"));
    }
}
