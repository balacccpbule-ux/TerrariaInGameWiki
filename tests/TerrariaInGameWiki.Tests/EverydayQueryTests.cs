using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("铁锭的合成表")]
    [InlineData("铁锭怎么弄到")]
    [InlineData("铁锭的材料")]
    [InlineData("铁锭从哪来")]
    [InlineData("请问怎么拿到铁锭")]
    [InlineData("铁锭在哪儿有")]
    [InlineData("合成铁锭需要啥材料")]
    [InlineData("哪里能拿到铁锭？")]
    [InlineData("想做铁锭要什么材料")]
    [InlineData("铁锭有什么用")]
    [InlineData("铁锭怎么用")]
    [InlineData("铁锭要怎么搞")]
    [InlineData("铁锭是怎么做的")]
    [InlineData("What is an iron bar used for?")]
    [InlineData("Iron bar crafting recipe")]
    [InlineData("Where are iron bars found?")]
    [InlineData("How can I obtain an iron bar?")]
    [InlineData("Can I craft an iron bar?")]
    [InlineData("Where does an iron bar come from?")]
    [InlineData("Iron bar ingredients")]
    [InlineData("How to use an iron bar?")]
    [InlineData("Where do iron bars come from?")]
    [InlineData("What materials do I need to make an iron bar?")]
    [InlineData("请问一下，如何做一块铁锭？")]
    public void CommonQuestionFramesResolveOnlyWithinTheActivePool(string query)
    {
        var engine=PlayerIndex();
        var result=Assert.Single(engine.BrowseForPlayer(query,WikiBrowseCategory.Items).Hits);
        Assert.Equal("item:22",result.EntryId);
        Assert.False(result.Suggested);
        Assert.Empty(engine.BrowseForPlayer(query,WikiBrowseCategory.Items,"MagicStorage").Hits);
        Assert.Empty(engine.BrowseForPlayer("#"+query,WikiBrowseCategory.All).Hits);
        Assert.Empty(engine.Search(query));
    }

    [Fact]
    public void SingleCharacterNamesNeedAnExactMatchEvenWhenCountingObjects()
    {
        var engine=new WikiSearchEngine([Item(100,"床"),Item(101,"木床"),Item(102,"床单")],new Pinyin(new StringReader("床\tchuang\n窗\tchuang")));
        foreach(var phrase in new[]{"床在哪儿有","怎么做一张床","床的配方","哪里有床"})
            Assert.Equal("item:100",Assert.Single(engine.BrowseForPlayer(phrase,WikiBrowseCategory.Items).Hits).EntryId);
        foreach(var bad in new[]{"哪里有窗","单字不存在怎么用","Q recipe","床要什么和铁锭一起","怎么合成"})
            Assert.Empty(engine.BrowseForPlayer(bad,WikiBrowseCategory.Items).Hits);
    }

    [Fact]
    public void TitlesWithAnArticleAndWholeLiteralNamesTakePrecedence()
    {
        var engine=new WikiSearchEngine([Item(100,"The Glass"),Item(101,"Glass"),Item(102,"Glass Ingredients")],
            new Pinyin(new StringReader("")));
        Assert.Equal("item:100",engine.BrowseForPlayer("How to make The Glass?",WikiBrowseCategory.All).Hits.First().EntryId);
        Assert.Equal("item:102",engine.BrowseForPlayer("Glass Ingredients",WikiBrowseCategory.All).Hits.First().EntryId);
        Assert.Equal("item:101",engine.BrowseForPlayer("How do I get some glass?",WikiBrowseCategory.All).Hits.First().EntryId);
    }
}
