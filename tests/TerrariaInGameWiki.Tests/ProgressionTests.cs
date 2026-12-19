using TerrariaInGameWiki;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public class ProgressionTests
{
    private static readonly Lazy<(WikiRepository Repo,WikiSearchEngine Search)> Data=new(()=>
    {
        string folder=Path.Combine(AppContext.BaseDirectory,"Data");
        using var stream=File.OpenRead(Path.Combine(folder,"zh_vanilla_full.json.gz"));
        var repo=new WikiRepository(WikiBundles.Read(stream,true).Entries);
        using var dictionary=File.OpenText(Path.Combine(folder,"pinyin.tsv"));
        return (repo,new WikiSearchEngine(repo.GetAllSummaries(),new Pinyin(dictionary)));
    });

    [Theory]
    [InlineData("职业配置")]
    [InlineData("职业推荐")]
    [InlineData("zytj")]
    [InlineData("zy")]
    [InlineData("zypz")]
    [InlineData("Class setups")]
    [InlineData("战士 肉前")]
    public void ClassGuideRanksFirst(string query)
    {
        Assert.Equal("wiki:指南:职业设置",Data.Value.Search.Search(query).First().EntryId);
    }

    [Fact]
    public void ShippedGuidePinsAndSeparateBarIdentities()
    {
        var (repo,search)=Data.Value;
        Assert.Equal(new[]{"wiki:指南:职业设置","wiki:指南:游戏进程","wiki:指南:盔甲进程","happiness"},
            search.Browse("",WikiBrowseCategory.Guides,limit:4).Select(h=>h.EntryId));
        Assert.Contains(search.Browse("日耀盔甲",WikiBrowseCategory.Equipment),h=>h.EntryId=="wiki:耀斑盔甲");
        Assert.Equal("wiki:锭",repo.ResolveLink(new(Title:"锭"))?.Id);
        Assert.Equal("吧台",repo.ResolveLink(new(ItemId:1715))?.Title);
        Assert.Equal("铁锭",repo.ResolveLink(new(ItemId:22))?.Title);
        Assert.Equal("木箭",repo.ResolveLink(new(ItemId:40))?.Title);
        Assert.Equal("wiki:箭",repo.ResolveLink(new(Title:"Arrow"))?.Id);
        Assert.DoesNotContain(search.Browse("锭",WikiBrowseCategory.Items),h=>h.EntryId=="wiki:锭");
    }

    [Fact]
    public void TokensMatchSeparateFieldsInEitherOrderAndRespectFilters()
    {
        var a=new WikiEntry {Id="a",Title="阶段攻略",Kind=WikiEntryKind.Guide,Aliases=["战士"],Sections=[new("p","骷髅王前",[])]};
        var b=new WikiEntry {Id="b",Title="骷髅王前",Kind=WikiEntryKind.Boss};
        var search=new WikiSearchEngine([a,b],new Pinyin(new StringReader("")));
        foreach(var query in new[]{"战士 骷髅王前","骷髅王前　战士"})
            Assert.Equal("a",Assert.Single(search.Search(query)).EntryId);
        Assert.Empty(search.Search("战士 骷髅王前",WikiEntryKind.Boss));
        Assert.Contains(search.Search("骷髅王前"),h=>h.EntryId=="a" && h.MatchedReason=="章节标题");
        Assert.NotEmpty(Data.Value.Search.Search("Boss 召唤"));
        Assert.NotEmpty(Data.Value.Search.Search("微光 转化"));
        Assert.NotEmpty(Data.Value.Search.Search("盔甲 召唤"));
    }

    [Fact]
    public void CanonicalNamesRetainAliasesRuntimeTranslationAndOldLinks()
    {
        var (repo,search)=Data.Value;
        foreach(var (id,title,old) in new[]{("item:675","真永夜刃","原版永夜刃"),
            ("item:674","真断钢剑","原版断钢剑"),("buff:80","黑视","灯火管制")})
        {
            Assert.Equal(id,search.Search(title).First().EntryId); Assert.Equal(id,search.Search(old).First().EntryId);
            Assert.Equal(title,search.Search(old).First().Title);
            Assert.Equal(id,repo.GetById("wiki:"+title)!.Id);
        }
        Assert.Equal("item:675",search.Search("zyyr").First().EntryId);
        Assert.Equal("item:675",search.Search("真永夜之刃").First().EntryId);
        Assert.Equal("item:675",search.Search("True Night's Edge").First().EntryId);
        var offline=repo.GetById("item:675")!;
        var translated=offline with {Title="真永夜之刃",Aliases=["模组测试异名"]};
        var merged=new WikiRepository([offline],[translated]);
        Assert.Equal("真永夜之刃",merged.ResolveLink(new(ItemId:675))!.Title);
        Assert.Equal("item:675",merged.ResolveLink(new(Title:"真永夜刃"))!.Id);
        Assert.Equal("item:675",merged.ResolveLink(new(Title:"真永夜之刃"))!.Id);
        Assert.Equal("item:675",merged.ResolveLink(new(Title:"模组测试异名"))!.Id);
        // Legacy Terraria 1.4.4 zh-Hans mistranslations must not overwrite canonical wiki titles at runtime,
        // while remaining searchable as aliases.
        var legacyCases=new[]{
            ("item:674",WikiIconKind.Item,674,"真断钢剑","原版断钢剑"),
            ("item:675",WikiIconKind.Item,675,"真永夜刃","原版永夜刃"),
            ("item:155",WikiIconKind.Item,155,"村正","村正大刀"),
            ("buff:80",WikiIconKind.Buff,80,"黑视","灯火管制"),
            ("buff:207",WikiIconKind.Buff,207,"酒足饭饱","精美毛绒玩具"),
        };
        var legacyOfflines=legacyCases.Select(c=>repo.GetById(c.Item1)!).ToArray();
        var legacyLive=legacyCases.Select(c=>
        {
            var entry=repo.GetById(c.Item1)! with {Title=c.Item5,SourceMod="Terraria"};
            return c.Item1=="buff:80"
                ? entry with {RuntimeData=new(Buff:new(80,"Terraria",c.Item5,"无法视物",true))}
                : entry;
        }).ToArray();
        var legacyMerged=new WikiRepository(legacyOfflines,legacyLive);
        foreach(var (id,kind,vid,canonical,legacy) in legacyCases)
        {
            var resolved=kind==WikiIconKind.Item
                ? legacyMerged.ResolveLink(new(ItemId:vid))
                : legacyMerged.ResolveLink(new(BuffId:vid));
            Assert.NotNull(resolved);
            Assert.Equal(id,resolved!.Id);
            Assert.Equal(canonical,resolved.Title);
            Assert.Equal(id,legacyMerged.ResolveLink(new(Title:legacy))!.Id);
            if(id=="buff:80")
                Assert.Equal("黑视",resolved.RuntimeData!.Buff!.Name);
        }
    }

    [Fact]
    public void StageSuggestionsFavorUnbeatenBossesThenOfficialGear()
    {
        var (repo,_)=Data.Value;
        using var reader=File.OpenText(Path.Combine(AppContext.BaseDirectory,"Data","pinyin.tsv"));
        var pin=new Pinyin(reader);
        var snap=new WorldProgressSnapshot(ProgressionStageId.PreMechBosses,true,new Dictionary<int,bool>{[134]=true},true);
        var advisor=new ProgressionAdvisor(repo,()=>snap,pin);
        var mech=advisor.GetCurrentStageRecommendations();
        Assert.Equal(24,mech.Count); Assert.Equal(24,mech.DistinctBy(h=>h.EntryId).Count());
        Assert.Equal(new[]{125,127,134},mech.Take(3).Select(h=>h.PrimaryIcon!.ResolvedId!.Value));
        Assert.Contains(mech,h=>h.Kind==WikiEntryKind.Item);
        Assert.All(mech,h=>{ Assert.Equal("当前时期推荐·机械 Boss 前",h.MatchedReason); Assert.Equal(pin.InitialLetter(h.Title),h.InitialLetter); });
        Assert.Empty(advisor.GetCurrentStageRecommendations(0));
        var late=snap with {CurrentStage=ProgressionStageId.Endgame};
        Assert.Equal(398,advisor.GetCurrentStageRecommendations(1,late)[0].PrimaryIcon!.ResolvedId);
        var lateItems=advisor.GetCurrentStageRecommendations(20,late).Where(h=>h.Kind==WikiEntryKind.Item);
        Assert.NotEmpty(lateItems); Assert.NotEqual(mech.Where(h=>h.Kind==WikiEntryKind.Item).Select(h=>h.EntryId),lateItems.Select(h=>h.EntryId));
    }

    [Fact]
    public void ResolvesPageAliasesAndGroupMembers()
    {
        var (repo,search)=Data.Value;
        WikiEntry Page(string title)=>Assert.IsType<WikiEntry>(repo.ResolveLink(new(Title:title)));
        Assert.Equal(Page("职业设置").Id,Page(" gUiDe ： 职业 设 置 ").Id);
        Assert.Equal(Page("房屋").Id,Page("住房").Id);
        Assert.Equal(Page("日耀盔甲").Id,Page("耀斑盔甲").Id);
        Assert.Equal(2763,Page("日耀头盔").PrimaryIcon!.VanillaId);
        foreach(var q in new[]{"日耀盔甲","翅膀","房屋"})
            Assert.Contains(search.Search(q,limit:5),hit=>hit.EntryId==Page(q).Id);
        var sword=repo.ResolveLink(new(ItemId:3827))!;
        var bossGuide=Page("职业设置");
        var gear=bossGuide.Sections.SelectMany(s=>s.Blocks).OfType<TableBlock>()
            .SelectMany(t=>t.Rows).SelectMany(row=>row).SelectMany(cell=>cell).OfType<LinkInline>();
        Assert.Contains(gear,l=>l.Target.EntryId==sword.Id && l.LeadingIcon?.VanillaId==3827);
        Assert.Contains(gear,l=>l.Target.ItemId==1121 && l.LeadingIcon?.VanillaId==1121);
    }
}
