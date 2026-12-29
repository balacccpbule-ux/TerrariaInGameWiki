using Xunit;

namespace TerrariaInGameWiki.Tests;

public class ModSearchTests
{
    private static WikiEntry Entry(string mod,string id,string title,WikiEntryKind kind=WikiEntryKind.Item) =>
        new(){Id=id,SourceMod=mod,Title=title,Kind=kind};
    private static readonly Dictionary<string,string> Names = new()
    {
        ["CalamityMod"]="Calamity Mod", ["CalamityModMusic"]="Calamity Mod Music",
        ["Demo"]="深海 工坊", ["Other"]="Deep Sea", ["Second"]="Deep Sky"
    };
    private static WikiSearchEngine Build(Func<bool>? enabled=null) =>
        new([
            Entry("Terraria","base","天顶剑"),
            Entry("CalamityMod","item","海星") with { PrimaryIcon=new(WikiIconKind.Item,RuntimeId:9001) },
            Entry("CalamityMod","fish","海鱼",WikiEntryKind.Npc),
            Entry("CalamityMod","boss","海王",WikiEntryKind.Boss),
            Entry("CalamityMod","luck","好运",WikiEntryKind.Buff),
            Entry("CalamityMod","rock","石头",WikiEntryKind.Tile),
            Entry("CalamityModMusic","theme","海洋"),
            Entry("Demo","mod","天顶剑"),
            Entry("Other","sea","海星"),
            Entry("Second","sky","彩虹")
        ],new Pinyin(new StringReader("海\thai\n星\txing\n深\tshen\n工\tgong\n坊\tfang\n天\ttian\n顶\tding\n剑\tjian\n")),enabled??(()=>true),Names);

    [Fact]
    public void OverhaulAliasRequiresTheAddonAndDoesNotShadowCalamity(){
        Assert.Empty(Build().BrowseForPlayer("@灾厄大修",WikiBrowseCategory.All).Hits);
        var engine=new WikiSearchEngine([Entry("CalamityMod","a","苍穹破晓"),Entry("CalamityOverhaul","b","苍穹破晓")],
            new Pinyin(new StringReader("")),()=>true,Names);
        Assert.Equal("b",Assert.Single(engine.BrowseForPlayer("@灾厄大修 苍穹破晓",WikiBrowseCategory.All).Hits).EntryId);
        Assert.Equal("b",Assert.Single(engine.BrowseForPlayer("@大修",WikiBrowseCategory.All).Hits).EntryId);
        Assert.Equal("a",Assert.Single(engine.BrowseForPlayer("@灾厄",WikiBrowseCategory.All).Hits).EntryId);
    }

    [Theory]
    [InlineData(" @CalamityMod ")]
    [InlineData("＠灾厄")]
    [InlineData("calamity MOD")]
    [InlineData("灾厄")]
    [InlineData("@Calamity")]
    public void FullSourceEnumeratesEveryKindWithoutAddonLeakage(string key)
    {
        var engine=Build();
        var hits=engine.BrowseForPlayer(key,WikiBrowseCategory.All);
        Assert.Equal(5,hits.Count);
        Assert.Equal("CalamityMod",hits.Source!.Id);
        Assert.All(hits.Hits,h=>Assert.Equal("CalamityMod",h.SourceMod));
        Assert.Equal(5,hits.Hits.Select(h=>h.Kind).Distinct().Count());
    }

    [Fact]
    public void DirectoryListsActualSourcesAndKeepsSelectedKeyword()
    {
        var engine=Build();
        var menu=engine.BrowseForPlayer("@",WikiBrowseCategory.All);
        Assert.Equal(6,menu.Count);
        Assert.Equal(10,menu.Choices.Sum(c=>c.Count));
        Assert.Equal(5,menu.Choices.Single(c=>c.Id=="CalamityMod").Count);
        Assert.Empty(menu.Hits);
        var partial=engine.BrowseForPlayer("@deep 海",WikiBrowseCategory.All);
        Assert.Equal(2,partial.Choices.Length);
        var key=partial.Select(partial.Choices.Single(s=>s.Name=="Deep Sea"));
        Assert.Equal("@Other 海",key);
        Assert.Equal("sea",Assert.Single(engine.BrowseForPlayer(key,WikiBrowseCategory.All).Hits).EntryId);
        Assert.Equal("theme",Assert.Single(engine.Search("@Calamity Mod Music")).EntryId);
        Assert.Equal("mod",Assert.Single(engine.Search("@深海 工坊 tdj")).EntryId);
        Assert.Equal("mod",Assert.Single(engine.Search("@shenhaigongfang")).EntryId);
        Assert.Equal("base",Assert.Single(engine.Search("@原版 tdj")).EntryId);
        Assert.Equal(2,engine.Search("tdj").Count);
        Assert.Empty(engine.Search("@不存在"));
        Assert.Empty(engine.Search("@???"));
    }

    [Fact]
    public void RestrictionsAreIntersectedBeforeRankingOrTakingLimits()
    {
        bool on=true;
        var engine=Build(()=>on);
        Assert.Equal("item",Assert.Single(engine.Search("@灾厄 hx",limit:1)).EntryId);
        Assert.Equal("fish",Assert.Single(engine.Browse("@灾厄 海",WikiBrowseCategory.Npcs)).EntryId);
        Assert.Empty(engine.Browse("@灾厄",WikiBrowseCategory.All,"Other"));
        Assert.Equal(5,engine.BrowseForPlayer("@灾厄",WikiBrowseCategory.All,"Other").Count);
        Assert.Equal("sea",Assert.Single(engine.BrowseForPlayer("",WikiBrowseCategory.All,"Other").Hits).EntryId);
        Assert.Contains(9001,engine.MatchItemIds("@灾厄 hx",[9001]));
        Assert.Empty(engine.MatchItemIds("@原版",[9001]));
        on=false;
        Assert.Empty(engine.BrowseForPlayer("@灾厄",WikiBrowseCategory.All).Hits);
        Assert.Equal("Terraria",Assert.Single(engine.BrowseForPlayer("@",WikiBrowseCategory.All).Choices).Id);
        Assert.Empty(engine.Browse("@Calamity",WikiBrowseCategory.Items));
        Assert.Empty(engine.MatchItemIds("@Calamity",[9001]));
    }

    [Fact]
    public void LargeModIncludesLastEntryAndLateBookmark()
    {
        var count=1025;
        var engine=new WikiSearchEngine(Enumerable.Range(0,count)
            .Select(i=>Entry("LargeMod",$"page{i}",$"Entry{i:D4}")),new Pinyin(new StringReader("")));
        var hits=engine.BrowseForPlayer("@large",WikiBrowseCategory.All).Hits;
        Assert.Equal(count,hits.Count);
        Assert.Equal("page1024",hits.Last().EntryId);
        Assert.Equal(count,hits.Select(h=>h.EntryId).Distinct().Count());
        Assert.Equal("page1024",Assert.Single(engine.BrowseForPlayer("@large Entry",WikiBrowseCategory.All,bookmarks:["page1024"]).Hits).EntryId);
        Assert.Equal(8,engine.Browse("@large",WikiBrowseCategory.All,limit:8).Count);
        Assert.Empty(engine.Search("@large",limit:0));
    }

    [Fact]
    public void RepeatedDisplayNamesStaySelectableByIdAndMissingModsHaveNoPlaceholder()
    {
        var engine=new WikiSearchEngine([Entry("First","a","Apple"),Entry("Second","b","Orange")],
            new Pinyin(new StringReader("")),()=>true,new Dictionary<string,string>{
                ["First"]="Two Words",["Second"]="Two Words",["NoEntries"]="Empty"
            });
        var menu=engine.BrowseForPlayer("@Two Words",WikiBrowseCategory.All);
        Assert.Equal(2,menu.Choices.Length);
        Assert.Equal(2,engine.BrowseForPlayer("@",WikiBrowseCategory.All).Count);
        Assert.Equal("b",Assert.Single(engine.Search(menu.Select(menu.Choices.Single(c=>c.Id=="Second")))).EntryId);
        Assert.Empty(engine.Search("@Empty"));
    }

    [Fact]
    public void BareNameNeverHidesAnExactItemTitle()
    {
        var engine=new WikiSearchEngine([Entry("Terraria","a","Candy"),Entry("Candy","b","Apple")],new Pinyin(new StringReader("")));
        Assert.Equal("a",Assert.Single(engine.Search("candy")).EntryId);
        Assert.Equal("b",Assert.Single(engine.Search("@candy")).EntryId);
    }
}
