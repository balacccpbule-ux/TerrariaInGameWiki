using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using TerrariaInGameWiki;
using Xunit;
using Xunit.Abstractions;

namespace TerrariaInGameWiki.Tests;

[Collection("Isolated locale")]
public sealed class OnlineWikiTests(ITestOutputHelper output) : IDisposable
{
    private readonly string folder=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"online-"+Guid.NewGuid().ToString("N"))).FullName;
    private const string Html="""
        <div class="mw-parser-output"><div class="navbox"><p>隐藏导航</p></div><p>这是一份 <b>中文指南</b>，参见
        <a href="/zh/wiki/泰拉刃">泰拉刃</a> 与 <a href="https://example.org/wiki/External">站外说明</a>。</p>
        <div class="mw-heading"><h2>行为</h2></div><ul><li>第一阶段</li><li>第二阶段</li></ul>
        <table class="infobox"><tbody><tr><th>类别</th><td>武器</td></tr></tbody></table>
        <h2>历史</h2><h3>旧版本</h3><p>隐藏历史</p><h2>备注</h2><p>后续有效段落。</p></div>
        """;

    [Theory]
    [InlineData("Terraria","terraria.wiki.gg",2)]
    [InlineData("calamitymod","calamitymod.wiki.gg",2)]
    [InlineData("ThoriumMod","thoriummod.wiki.gg",2)]
    [InlineData("Fargowiltas","fargosmods.wiki.gg",2)]
    [InlineData("FargowiltasSouls","fargosmods.wiki.gg",2)]
    public void RoutesAreOrderedAndScoped(string mod,string host,int count)
    {
        var sites=ModWikiRegistry.Endpoints(mod);
        Assert.Equal(count,sites.Count);
        Assert.All(sites,s=>Assert.Equal(host,new Uri(s).Host));
        if(count==2) Assert.EndsWith("/zh/api.php",sites[0]);
        Assert.Equal("/api.php",new Uri(sites[^1]).AbsolutePath);
        Assert.Empty(ModWikiRegistry.Endpoints("Unknown"));
    }

    [Fact]
    public void HtmlPreservesLinksFactsAndSections()
    {
        var item=new WikiEntry { Id="terra-blade",Title="泰拉刃",PrimaryIcon=new(WikiIconKind.Item,757) };
        var (summary,sections)=MediaWikiHtml.Convert(Html,new Uri("https://terraria.wiki.gg/zh/wiki/Test"),s=>s=="泰拉刃"?item:null);
        Assert.Contains("中文指南",summary);
        Assert.Equal(new[]{"简介","行为","备注"},sections.Select(s=>s.Heading));
        var runs=Assert.IsType<ParagraphBlock>(sections[0].Blocks[0]).Inlines;
        var link=Assert.Single(runs.OfType<LinkInline>());
        Assert.Equal(757,link.LeadingIcon?.VanillaId);
        Assert.Equal("terra-blade",link.Target.EntryId);
        Assert.Contains(runs, r=>r is TextInline {Bold:true});
        Assert.Contains(sections[1].Blocks,b=>b is InfoboxBlock);
        Assert.Contains(sections[1].Blocks,b=>b is ListBlock { Items.Count: 2 });
    }

    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; }=[];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Assert.NotEmpty(req.Headers.UserAgent);
            Requests.Add(req.RequestUri!);
            return Task.FromResult(respond(req));
        }
    }
    private static HttpResponseMessage Json(string obj) => new(HttpStatusCode.OK) {
        Content=new StringContent(obj,Encoding.UTF8,"application/json") };

    private static WikiEntry LiveSoul(int defense = 100) => new()
    {
        Id="item:FargowiltasSouls/EternitySoul", Title="永恒之魂", EnglishTitle="Soul of Eternity",
        SourceMod="FargowiltasSouls", Kind=WikiEntryKind.Item, Source=new(WikiOrigin.RuntimeOnly),
        PrimaryIcon=new(WikiIconKind.Item, ModFullName:"FargowiltasSouls/EternitySoul",RuntimeId:5955),
        RuntimeData=new(Item:new(5955,"FargowiltasSouls",0,"",0,1,0,defense,1,0,
            ["增加防御力"],[],[],[],null,[]) { Accessory=true })
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChineseOverviewSurvivesEnglishWikiAndDiskCache(bool cacheHit)
    {
        const string text="The Soul of Eternity is a craftable accessory.";
        var handler = new Handler(_ => Json(JsonSerializer.Serialize(new {
            parse=new {title="Soul of Eternity",text=$"<p>{text}</p><h2>Notes</h2><p>More information.</p>",revid=123}
        })));
        using var http=new HttpClient(handler);
        MediaWikiOnlineProvider Open(IWikiRepository repo)=>new(new DiskWikiCache(folder),repo,()=>true,client:http);
        if(cacheHit)
        {
            var old=LiveSoul(80);
            await Open(new WikiRepository([old])).TryEnrichOnlineAsync(old);
        }
        var live=LiveSoul();
        var repo=new WikiRepository([live]);
        var entry=(await Open(repo).TryEnrichOnlineAsync(live))!;
        var preview=LocalArticle.Present(entry,null,repo,NoStock,_=>"");
        var visible=preview.Entry;
        Assert.True(preview.Brief);
        Assert.NotNull(preview.ToggleLabel);
        Assert.Equal(LocalArticle.Present(live,null,repo,NoStock,_=>"").Entry.Summary,visible.Summary);
        Assert.Same(entry,LocalArticle.Present(entry,null,repo,NoStock,_=>"",expanded:true).Entry);
        Assert.Contains("防御 +100",visible.Summary);
        Assert.Contains("饰品",visible.Summary);
        Assert.Equal(WikiOrigin.RuntimeOnly,visible.Source.Origin);
        Assert.Same(live.RuntimeData,visible.RuntimeData);
        Assert.Empty(visible.Sections);
        Assert.Equal(text,entry.Summary);
        Assert.Equal("Notes",entry.Sections[1].Heading);
        Assert.True(WikiTranslationService.NeedsTranslation(entry,"zh-Hans"));
        Assert.Equal(text,new DiskWikiCache(folder).Get(live.Id)!.Summary);
        Assert.Single(handler.Requests);
    }

    private static IReadOnlyDictionary<int,int> NoStock()=>throw new InvalidOperationException("Unexpected inventory scan");

    [Fact]
    public void LocalOverviewDoesNotReplaceChineseWikiOrEnglishClientsOrUnmatchedWebPages()
    {
        var live=LiveSoul();
        var repo=new WikiRepository([live]);
        var chinese=live with {Summary="击败 Boss 后可在 NPC 处购买。",Source=new(WikiOrigin.OnlineCache)};
        var english=chinese with {Summary="Soul of Eternity is a powerful accessory."};
        var web=english with {Id="online:FargowiltasSouls:Other",RuntimeData=null};
        Assert.Same(chinese,LocalArticle.Present(chinese,null,repo,NoStock,_=>"").Entry);
        Assert.Same(web,LocalArticle.Present(web,null,repo,NoStock,_=>"").Entry);
        var previous=WikiL10n.IsChineseProvider;
        try
        {
            WikiL10n.IsChineseProvider=()=>false;
            var view=LocalArticle.Present(english,null,repo,NoStock,_=>"");
            Assert.Same(english,view.Entry);
            Assert.Null(view.ToggleLabel);
        }
        finally { WikiL10n.IsChineseProvider=previous; }
    }

    [Fact]
    public void PreservesLocalChineseTextUntilTranslatedAndRespectsExplicitOriginal()
    {
        var local=LiveSoul() with {Summary="本地中文说明"};
        var repo=new WikiRepository([local]);
        var web=local with {Summary="The 永恒之魂 is a powerful craftable accessory.",Source=new(WikiOrigin.OnlineCache)};
        var draft=web with {Sections=[new("notes","备注",[new ParagraphBlock([new TextInline("第一段已翻译")])])]};
        WikiTranslationView partial=new(draft,new(){[0]=WikiChapterState.Pending,[1]=WikiChapterState.Ready});
        var translated=draft with {Summary="已翻译的完整介绍"};
        WikiTranslationView full=new(translated,new(){[0]=WikiChapterState.Ready,[1]=WikiChapterState.Ready});
        Assert.Equal(local.Summary,LocalArticle.Present(web,null,repo,NoStock,_=>"").Entry.Summary);
        var pending=LocalArticle.Present(web,partial,repo,NoStock,_=>"");
        Assert.Equal(local.Summary,pending.Entry.Summary);
        Assert.Same(draft.Sections,pending.Entry.Sections);
        Assert.Same(translated,LocalArticle.Present(web,full,repo,NoStock,_=>"").Entry);
        Assert.Same(web,LocalArticle.Present(web,full,repo,NoStock,_=>"",preferOriginal:true).Entry);
    }

    [Fact]
    public async Task EnrichFallsBackMergesAndReusesDiskCache()
    {
        var entry=new WikiEntry { Id="item:Example",Title="合成示例",EnglishTitle="Example",SourceMod="CalamityMod",
            RuntimeData=new(Buff:new(42,"CalamityMod","示例","说明",false)),Source=new(WikiOrigin.RuntimeOnly) };
        var repo=new WikiRepository([entry]);
        var handler=new Handler(r=>r.RequestUri!.AbsolutePath.StartsWith("/zh/")
            ?Json("""{"error":{"code":"missingtitle"}}""")
            :Json(JsonSerializer.Serialize(new {parse=new {title="Example",text=Html,revid=123}})));
        using var http=new HttpClient(handler);
        var provider=new MediaWikiOnlineProvider(new DiskWikiCache(folder),repo,()=>true,client:http);
        var got=await provider.TryEnrichOnlineAsync(entry);
        Assert.Same(entry.RuntimeData,got!.RuntimeData);
        Assert.Equal(entry.Id,got.Id);
        Assert.Equal(WikiOrigin.OnlineCache,got.Source.Origin);
        Assert.Equal("123",got.Source.Version);
        Assert.Contains("/wiki/Example",got.Source.WikiUrl);
        Assert.NotEmpty(got.Sections);
        Assert.True(handler.Requests.Count>=2);
        Assert.Equal("/api.php",handler.Requests[^1].AbsolutePath);
        var fresh=new MediaWikiOnlineProvider(new DiskWikiCache(folder),repo,()=>true,client:http);
        int count=handler.Requests.Count;
        Assert.Equal(got.Summary,(await fresh.TryEnrichOnlineAsync(entry))?.Summary);
        Assert.Same(got,await fresh.TryEnrichOnlineAsync(got));
        Assert.Equal(count,handler.Requests.Count);
    }

    [Fact]
    public async Task MissingLanguageRedirectUsesRegisteredEnglishApi()
    {
        var entry=new WikiEntry{Id="calamity:test",Title="Murasama",SourceMod="CalamityMod"};
        var handler=new Handler(req=>{
            if(req.RequestUri!.AbsolutePath=="/api.php")
                return Json(JsonSerializer.Serialize(new {parse=new {title="Murasama",text=Html,revid=2}}));
            var redirect=new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location=new Uri("//calamitymod.wiki.gg",UriKind.Relative);
            return redirect;
        });
        using var http=new HttpClient(handler);
        var provider=new MediaWikiOnlineProvider(new DiskWikiCache(folder),new WikiRepository([entry]),()=>true,client:http);
        Assert.Equal(WikiOrigin.OnlineCache,(await provider.TryEnrichOnlineAsync(entry))?.Source.Origin);
        Assert.Equal(new[]{"/zh/api.php","/api.php"},handler.Requests.Select(u=>u.AbsolutePath));
        await provider.TryEnrichOnlineAsync(entry with {Id="another"});
        Assert.Equal(new[]{"/zh/api.php","/api.php","/api.php"},handler.Requests.Select(u=>u.AbsolutePath));
        await provider.RefreshAsync(entry,default);
        Assert.Equal(2,handler.Requests.Count(u=>u.AbsolutePath=="/zh/api.php"));
    }

    [Fact]
    public async Task DisabledCancelledOrDeniedLookupKeepsRuntimeEntry()
    {
        var e=new WikiEntry{Id="item:xyz",Title="示例"};
        var handler=new Handler(_=>new(HttpStatusCode.Forbidden));
        using var http=new HttpClient(handler);
        var repo=new WikiRepository([e]);
        bool enabled=false;
        var provider=new MediaWikiOnlineProvider(new DiskWikiCache(folder),repo,()=>enabled,client:http);
        Assert.Same(e,await provider.TryEnrichOnlineAsync(e));
        enabled=true;
        Assert.Same(e,await provider.TryEnrichOnlineAsync(e,new CancellationToken(true)));
        Assert.Empty(handler.Requests);
        Assert.Same(e,await provider.TryEnrichOnlineAsync(e));
        Assert.Same(e,await provider.TryEnrichOnlineAsync(e));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void FullBundleLoadsAndHasAlignedEntities()
    {
        var file=Path.Combine(AppContext.BaseDirectory,"Data","zh_vanilla_full.json.gz");
        using var stream=File.OpenRead(file);
        long memory=GC.GetTotalMemory(true), allocated=GC.GetAllocatedBytesForCurrentThread();
        var timer=Stopwatch.StartNew();
        var bundle=WikiBundles.Read(stream,true);
        timer.Stop();
        long allocations=GC.GetAllocatedBytesForCurrentThread()-allocated;
        long retained=GC.GetTotalMemory(true)-memory;
        var entries=bundle.Entries;
        output.WriteLine($"Entries={entries.Count}, bytes={stream.Length}, parse_ms={timer.Elapsed.TotalMilliseconds:F1}, allocated_MiB={allocations/1048576.0:F1}, retained_MiB={retained/1048576.0:F1}");
        Assert.True(entries.Count>=300);
        Assert.Equal(entries.Count,entries.Select(e=>e.Id).Distinct().Count());
        Assert.All(entries,e=>{
            Assert.NotEmpty(e.Sections);
            Assert.StartsWith("https://terraria.wiki.gg/",e.Source.WikiUrl);
            Assert.False(string.IsNullOrEmpty(e.Source.Version));
        });
        Assert.Contains(entries,e=>e.Id=="terra-blade" && e.PrimaryIcon?.VanillaId==757);
        Assert.Contains(entries,e=>e.Kind==WikiEntryKind.Boss && e.Aliases.Contains("铁长直") && e.PrimaryIcon?.VanillaId==134);
        Assert.Contains(entries,e=>e.Kind==WikiEntryKind.Biome);
        GC.KeepAlive(entries);
    }
    public void Dispose()=>Directory.Delete(folder,true);
}
