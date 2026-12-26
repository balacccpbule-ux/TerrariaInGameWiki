using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("How can I craft torches?",8)]
    [InlineData("Where can I find a work bench?",36)]
    [InlineData("What do I need to make a work bench?",36)]
    [InlineData("How do you make a torch?",8)]
    [InlineData("HOW   can  i   MAKE   an iron bar?",22)]
    [InlineData("What is the recipe for a torch?",8)]
    [InlineData("火把咋做",8)]
    [InlineData("一根火把怎么合成？",8)]
    [InlineData("怎么才能做火把",8)]
    [InlineData("火把在哪做？",8)]
    [InlineData("火把的配方",8)]
    [InlineData("火把的合成方法",8)]
    [InlineData("请问，制作工作台需要什么？",36)]
    [InlineData("做铁锭需要哪些材料",22)]
    [InlineData("铁锭要什么材料",22)]
    [InlineData("怎么才能制作铁锭",22)]
    [InlineData("魔镜在哪找",50)]
    [InlineData("哪里能找到魔镜",50)]
    [InlineData("What do I need for a workbench?",36)]
    [InlineData("How can I make some torches?",8)]
    [InlineData("How do I craft a torch in Terraria?",8)]
    [InlineData("How do I make a torch please?",8)]
    [InlineData("工作台要怎么做？",36)]
    [InlineData("请问，火把怎么做的啊？",8)]
    [InlineData("怎么做工作台啊",36)]
    [InlineData("铁锭该怎么合成呢",22)]
    [InlineData("请问 铁锭 从哪里获得",22)]
    [InlineData("火把需要什么材料",8)]
    public void NoviceWordingOnlyAssistsItemSearch(string query,int id)
    {
        var engine=PlayerIndex();
        var first=Assert.IsType<SearchHit>(engine.BrowseForPlayer(query,WikiBrowseCategory.All).Hits.FirstOrDefault());
        Assert.Equal("item:"+id,first.EntryId);
        Assert.False(first.Suggested);
        Assert.Empty(engine.Search(query));
        Assert.Empty(engine.BrowseForPlayer(query,WikiBrowseCategory.Bosses).Hits);
        Assert.Empty(engine.BrowseForPlayer(query,WikiBrowseCategory.All,"MagicStorage").Hits);
        Assert.Empty(engine.BrowseForPlayer("#"+query,WikiBrowseCategory.All).Hits);
    }
    [Fact]
    public void PluralTileAliasDoesNotHideTheCraftableItem()
    {
        var engine=PlayerIndex();
        var hits=engine.BrowseForPlayer("Torches",WikiBrowseCategory.All).Hits;
        Assert.Equal("item:8",hits[0].EntryId);
        Assert.Single(hits,h=>h.EntryId=="tile:4");
        Assert.Equal("tile:4",engine.Search("Torches").First().EntryId);
        Assert.Equal("tile:4",engine.BrowseForPlayer("Torches",WikiBrowseCategory.WorldAndMechanics).Hits.First().EntryId);
        Assert.Empty(engine.BrowseForPlayer("Torches",WikiBrowseCategory.All,"MagicStorage").Hits);
        Assert.Equal("item:22",engine.BrowseForPlayer("iron bars",WikiBrowseCategory.All).Hits.First().EntryId);
    }

    [Fact]
    public void LooserMatchesAreAlwaysSuggestionsAndRespectTheCandidatePool()
    {
        var engine=PlayerIndex();
        const string text="Where do I get a magic miror?";
        var guess=Assert.Single(engine.BrowseForPlayer(text,WikiBrowseCategory.Items).Hits);
        Assert.True(guess.Suggested);
        Assert.Equal("item:50",guess.EntryId);
        Assert.Empty(engine.BrowseForPlayer("#"+text,WikiBrowseCategory.Items).Hits);
        Assert.Empty(engine.BrowseForPlayer("@MagicStorage "+text,WikiBrowseCategory.Items).Hits);
        Assert.Empty(engine.Search(text));
        var piggy=new WikiSearchEngine([Item(87,"猪猪存钱罐")],new Pinyin(new StringReader("")));
        var found=Assert.Single(piggy.BrowseForPlayer("存钱罐在哪买",WikiBrowseCategory.Items).Hits);
        Assert.True(found.Suggested);
        Assert.Empty(piggy.BrowseForPlayer("罐在哪买",WikiBrowseCategory.Items).Hits);
    }

    [Fact]
    public void ADisplacedKeystrokeProducesALabelledSuggestionOnly()
    {
        Assert.True(PlayerQuery.Near("trcoh","torch"));
        Assert.True(PlayerQuery.Near("torch","trcoh"));
        Assert.False(PlayerQuery.Near("trcah","torch"));
        Assert.False(PlayerQuery.Near("ward","draw"));
        var row=Assert.Single(PlayerIndex().BrowseForPlayer("trcoh",WikiBrowseCategory.Items).Hits);
        Assert.True(row.Suggested);
        Assert.Equal("item:8",row.EntryId);
    }
}
