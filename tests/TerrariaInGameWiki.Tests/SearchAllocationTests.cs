using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void MissesDoNotAllocatePredicatesForEveryModEntry()
    {
        var engine=new WikiSearchEngine(Enumerable.Range(1,4096).Select(id=>
            Item(id,"箱子 "+id) with {Aliases=["Example chest "+id],EnglishTitle="Chest "+id,Summary="A small test chest."}),
            new Pinyin(new StringReader("箱\txiang\n子\tzi\n")));
        string[] inputs=["How do I craft the unattainable thing","zzzzqqqqpp","怎么合成不存在的目标","@Terraria unknown label"];
        foreach(var input in inputs)Assert.Empty(engine.BrowseForPlayer(input,WikiBrowseCategory.All).Hits);
        int hits=0;
        long start=GC.GetAllocatedBytesForCurrentThread();
        foreach(var input in inputs)hits+=engine.BrowseForPlayer(input,WikiBrowseCategory.All).Hits.Count;
        long allocation=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine($"4 searches × 4096 entries allocated {allocation} bytes");
        Assert.Equal(0,hits);
        Assert.InRange(allocation,0,256*1024);
    }

    [Fact]
    public void FastRankingStillHandlesFullPinyinFragmentsMultipleWordsAndAlternativeNames()
    {
        var engine=new WikiSearchEngine([
            Item(91,"木箱") with {EnglishTitle="Wooden Chest",Aliases=["Small container"],Summary="Stores equipment."},
            Item(92,"铁箱") with {EnglishTitle="Iron Chest",Aliases=["Large container"]},
            Item(93,"铁锭") with {EnglishTitle="Iron Bar"}
        ],new Pinyin(new StringReader("木\tmu\n箱\txiang\n铁\ttie\n锭\tding\n")));
        foreach(string phrase in new[]{"mx","muxia","uxian","smallcont","equipment","wood chest","container small"})
            Assert.Equal("item:91",Assert.Single(engine.Search(phrase)).EntryId);
        Assert.Equal(2,engine.Search("tie").Count);
        Assert.Equal(2,engine.Search("container").Count);
        Assert.Equal("item:92",Assert.Single(engine.Search("iron chest")).EntryId);
        Assert.Equal("item:93",Assert.Single(engine.Search("td")).EntryId);
        Assert.Empty(engine.Search("iron equipment"));
    }
}
