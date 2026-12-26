using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("生成工作台的合成树",true,10)]
    [InlineData("制作2个工作台需要多少木材？",true,20)]
    [InlineData("How do I craft a work bench?",false,10)]
    [InlineData("Add a work bench recipe to my planner",false,10)]
    [InlineData("How much wood do I need to make 2 work benches?",false,20)]
    [InlineData("How do I craft a work bench with 3 Wood?",false,10)]
    public async Task VerifyTheItemEvenWhenATileHasTheSameName(string question,bool zh,int wood)
    {
        var old=WikiL10n.IsChineseProvider;
        WikiL10n.IsChineseProvider=()=>zh;
        try
        {
            string target=zh?"工作台":"Work Bench",input=zh?"木材":"Wood";
            var bench=Item(36,target,null,Recipe(36,1,(9,10)));
            var furniture=new WikiEntry{Id="tile:18",Title=target,Kind=WikiEntryKind.Tile};
            var catalog=new WikiRepository([bench,furniture,Item(9,input)]);
            using var ai=Assistant((_,_)=>Task.FromResult(Reply("Unknown.")),catalog);
            var result=await ai.ChatAsync(Settings with{AdviceOnly=true},question,AiChatMode.FullK);
            Assert.True(result.Success,result.ErrorMessage);
            Assert.Equal("item:36",result.VerifiedRecipe?.ProductId);
            Assert.Equal(wood,Assert.Single(result.VerifiedRecipe!.Materials).Needed);
            Assert.Contains(input+"×"+wood,result.AssistantText);
            Assert.Equal(zh,result.AssistantText.Any(c=>c is >= '\u4e00' and <= '\u9fff'));
            Assert.Empty(planner.CurrentBoard.Nodes);
            Assert.Empty(todos.GetTasks());
        }
        finally{WikiL10n.IsChineseProvider=old;}
    }

    [Fact]
    public async Task VerificationPrefersBuildingOverRecyclingUnlessAskedForRecycling()
    {
        var recycle=Recipe(22,1,(12,4)) with {Index=1,ReclaimsBuildingParts=true,StableKey="reverse"};
        var build=Recipe(22,1,(11,3)) with {Index=2,StableKey="smelt"};
        var items=new WikiRepository([Item(22,"铁锭",null,recycle,build),Item(12,"铁栅栏"),Item(11,"铁矿")]);
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("Unknown.")),items);
        var result=await ai.ChatAsync(Settings,"铁锭的配方是什么？",AiChatMode.FullK);
        Assert.Equal("smelt",result.VerifiedRecipe?.Key);
        var asked=await ai.ChatAsync(Settings,"用铁栅栏可以合成铁锭吗？",AiChatMode.FullK);
        Assert.Equal("reverse",asked.VerifiedRecipe?.Key);
    }

    [Theory]
    [InlineData("How do I craft 10 torches?",10)]
    [InlineData("How can I make 20 torches?",20)]
    [InlineData("I carry 8 gel, how do I make a torch?",null)]
    [InlineData("What is the recipe for the torch?",null)]
    [InlineData("I have a torch x7? How do I craft 4 torches?",4)]
    public void ParseEnglishOutputRatherThanCarriedAmount(string question,int? expected)
    {
        Assert.Equal(expected,RecipeOutputCount.Read(question,Item(8,"Torch"),true));
    }

    [Fact]
    public void TileAliasDoesNotHideAPluralCraftingItem()
    {
        var tile=new WikiEntry{Id="tile:4",Title="Torch",Kind=WikiEntryKind.Tile,Aliases=["Torches"]};
        var item=Item(8,"Torch");
        var names=new AiEntityNames(new WikiRepository([item,tile]));
        Assert.Same(item,Assert.Single(names.Mentions("craft 10 torches",WikiEntryKind.Item)));
        Assert.Same(tile,Assert.Single(names.Mentions("Torches")));
        Assert.Empty(names.Mentions("torcheson",WikiEntryKind.Item));
        var literal=Item(8001,"Torches");
        var modded=new AiEntityNames(new WikiRepository([item,tile,literal]));
        Assert.Same(literal,Assert.Single(modded.Mentions("Torches",WikiEntryKind.Item)));
    }

    [Fact]
    public void TheFirstTwoLinesExplainTheDifferenceBetweenTheRequestedAndActualOutput()
    {
        var recipe=new AiVerifiedRecipe("item:8","key","火把","Terraria",12,
            [new("凝胶",4,0,[]),new("木材",4,0,["针叶木"])],[],[],false){
                RequestedOutput=10,Steps=[new(0,-1,"item:8","key","火把",4,12,[],[],[])]};
        string question="我想制作10支火把，怎么合成？";
        string answer=new AiRouteOptions([recipe],null).Answer(recipe,question);
        string? preview=AiShortAnswer.Preview(answer,question);
        Assert.NotNull(preview);
        Assert.Contains("4 次",preview);
        Assert.Contains("火把×12",preview);
        Assert.Contains("凝胶×4",preview);
        Assert.Contains("木材×4",preview);
        Assert.Contains("10",preview);
        Assert.True(preview.Split('\n').Length<=2);
    }

    [Theory]
    [InlineData("Is Minecraft fun?")]
    [InlineData("Can you explain how this mod's crafting tab works?")]
    [InlineData("What is a crafting station?")]
    [InlineData("Which weapon should I make first?")]
    public async Task OpenQuestionsAboutCraftingDoNotTurnIntoAnUnrelatedRecipe(string question)
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("Open answer.")));
        var result=await ai.ChatAsync(Settings,question,AiChatMode.FullK);
        Assert.Null(result.VerifiedRecipe);
        Assert.Contains("Open answer.",result.AssistantText);
    }
}
