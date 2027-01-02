using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public class ModBossLookupTests : IDisposable
{
    private readonly string folder=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"modlookup-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(folder,true);
    private static WikiEntry Boss(string name="StormWeaverHead",string title="风暴编织者",string mod="ThoriumMod")=>new() {
        Id="npc:"+mod+"/"+name,Title=title,SourceMod=mod,Kind=WikiEntryKind.Boss,
        PrimaryIcon=new(WikiIconKind.Npc,ModFullName:mod+"/"+name,RuntimeId:999),
        RuntimeData=new(Npc:new(999,mod,99,12,8,0,true,false,[],[])),Source=new(WikiOrigin.RuntimeOnly) };
    private static HttpResponseMessage Json(object value)=>new(HttpStatusCode.OK) {
        Content=new StringContent(JsonSerializer.Serialize(value),Encoding.UTF8,"application/json") };
    private static HttpResponseMessage Missing()=>Json(new {error=new {code="missingtitle"}});
    private static HttpResponseMessage Page(string title)=>Json(new {parse=new {title,revid=3,text="<p>已从实体页面读取有效的中文说明。</p>"}});
    private static HttpResponseMessage Results(params string[] titles)=>Json(new {query=new {search=titles.Select(title=>new {title})}});
    private sealed class Handler(Func<Dictionary<string,string>,HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<Dictionary<string,string>> Requests {get;}=[];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var parameters=request.RequestUri!.Query.TrimStart('?').Split('&').Select(k=>k.Split('=',2))
                .ToDictionary(k=>k[0],k=>Uri.UnescapeDataString(k[1]));
            parameters["host"]=request.RequestUri.Host;
            Requests.Add(parameters);
            return Task.FromResult(reply(parameters));
        }
    }

    [Theory]
    [InlineData("DevourerofGodsHead","Devourer of Gods")]
    [InlineData("DesertScourgeHead","Desert Scourge")]
    [InlineData("StormWeaverBody","Storm Weaver")]
    [InlineData("AstrumDeusTail","Astrum Deus")]
    [InlineData("SupremeCalamitas","Supreme Calamitas")]
    [InlineData("NamelessDeityBoss","Nameless Deity")]
    [InlineData("PermafrostNPC","Permafrost")]
    [InlineData("HiveMindMain","Hive Mind")]
    [InlineData("StormWeaverHeadClone","Storm Weaver")]
    [InlineData("CalamitasClone","Calamitas Clone")]
    public void CleansRealisticInternalNpcNames(string raw,string clean)
    {
        var candidates=WikiLookupTitles.Candidates(Boss(raw),false);
        Assert.Equal(clean,candidates[0]);
        Assert.Contains("The "+clean,candidates);
        Assert.DoesNotContain("",candidates);
    }
    [Theory]
    [InlineData("亵渎天神，普罗维登斯")]
    [InlineData("亵渎天神、普罗维登斯")]
    public void ChineseNamesRetainBothTitleAndPersonalName(string title)
    {
        var candidates=WikiLookupTitles.Candidates(Boss(title:title),true);
        Assert.Equal(new[]{title,"普罗维登斯","亵渎天神"},candidates);
    }

    [Fact]
    public async Task ExactMissSearchesOnceAndCachesOnlyTheMatchedEntity()
    {
        // Exercise an English-only site. Thorium has its own Chinese endpoint as of 1.3.1.
        var e=Boss(mod:"SpiritMod");
        var handler=new Handler(q=>{
            if(q["action"]=="query")
            {
                Assert.Equal("search",q["list"]); Assert.Equal("3",q["srlimit"]); Assert.Equal("0",q["srnamespace"]);
                Assert.Equal("Storm Weaver",q["srsearch"]);
                return Results("Storm Weaver/Gallery","Storm Weaver Trophy","Ancient Storm Weaver");
            }
            return q["page"]=="Ancient Storm Weaver" ? Page(q["page"]) : Missing();
        });
        using var http=new HttpClient(handler);
        var cache=new DiskWikiCache(folder);
        var provider=new MediaWikiOnlineProvider(cache,new WikiRepository([e]),()=>true,client:http);
        var got=await provider.TryEnrichOnlineDetailedAsync(e);
        Assert.Equal(OnlineLookupStatus.Success,got.Status);
        Assert.Same(e.RuntimeData,got.Entry!.RuntimeData);
        Assert.Equal("3",got.Entry.Source.Version);
        Assert.Null(cache.Get(e.Id)!.RuntimeData);
        Assert.Single(handler.Requests,q=>q["action"]=="query");
        Assert.DoesNotContain(handler.Requests,q=>q.GetValueOrDefault("page")?.Contains("Trophy")==true);
        int count=handler.Requests.Count;
        Assert.Equal(got.Entry.Source,(await provider.TryEnrichOnlineAsync(e))!.Source);
        Assert.Equal(count,handler.Requests.Count);
        Assert.Equal(OnlineLookupStatus.AlreadyHasContent,(await provider.TryEnrichOnlineDetailedAsync(got.Entry)).Status);
    }

    [Fact]
    public async Task CommunitySearchSelectsOnlyTheCorrectModFolder()
    {
        var e=Boss("NamelessDeityBoss","无名之神","NoxusBoss");
        var target="Wrath of the Gods/Nameless Deity of Light";
        var h=new Handler(q=>{
            if(q["action"]=="query")
            {
                Assert.Contains("prefix:Wrath of the Gods/",q["srsearch"]);
                return Results("Other Mod/Nameless Deity","Wrath of the Gods/Nameless Deity/History",target);
            }
            Assert.StartsWith("Wrath of the Gods/",q["page"]);
            return q["page"]==target ? Page(target) : Missing();
        });
        using var http=new HttpClient(h);
        var p=new MediaWikiOnlineProvider(new DiskWikiCache(folder),new WikiRepository([e]),()=>true,client:http);
        var r=await p.TryEnrichOnlineDetailedAsync(e);
        Assert.Equal(OnlineLookupStatus.Success,r.Status);
        Assert.Contains("Wrath_of_the_Gods/Nameless_Deity_of_Light",r.Entry!.Source.WikiUrl);
    }

    [Fact]
    public async Task DistinguishesDisabledUnsupportedNotFoundAndCancel()
    {
        var e=Boss();
        bool enabled=false;
        var h=new Handler(q=>q["action"]=="query"?Results("Random unrelated sword","Storm Weaver/策略"):Missing());
        using var http=new HttpClient(h);
        var p=new MediaWikiOnlineProvider(new DiskWikiCache(folder),new WikiRepository([e]),()=>enabled,client:http);
        Assert.Equal(OnlineLookupStatus.Disabled,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        enabled=true;
        Assert.Equal(OnlineLookupStatus.UnsupportedMod,(await p.TryEnrichOnlineDetailedAsync(e with {SourceMod="NoSite"})).Status);
        Assert.Equal(OnlineLookupStatus.NetworkOrRateLimited,(await p.TryEnrichOnlineDetailedAsync(e,new CancellationToken(true))).Status);
        Assert.Empty(h.Requests);
        var miss=await p.TryEnrichOnlineDetailedAsync(e);
        Assert.Equal(OnlineLookupStatus.NotFound,miss.Status); Assert.Same(e,miss.Entry);
        Assert.Null(new DiskWikiCache(folder).Get(e.Id));
    }

    [Theory]
    [InlineData(403)]
    [InlineData(429)]
    public async Task AccessRefusalStopsTheEntireOperationAndHonorsHostBackoff(int status)
    {
        var e=Boss(mod:"InfernumMode");
        var h=new Handler(_=>{
            var response=new HttpResponseMessage((HttpStatusCode)status);
            response.Headers.RetryAfter=new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(1));
            return response;
        });
        using var client=new HttpClient(h);
        var p=new MediaWikiOnlineProvider(new DiskWikiCache(folder),new WikiRepository([e]),()=>true,client:client);
        Assert.Equal(OnlineLookupStatus.NetworkOrRateLimited,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        Assert.Equal(OnlineLookupStatus.NetworkOrRateLimited,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        Assert.Single(h.Requests);
        Assert.Equal("infernummod.wiki.gg",h.Requests[0]["host"]);
    }

    [Fact]
    public async Task ConfiguredApiSearchAndSevenDayCacheWorkForUnlistedMod()
    {
        var e=Boss("Astrageldn","示例","Extra");
        var config=Path.Combine(folder,"custom_mod_wikis.json");
        File.WriteAllText(config,"""{"Extra":["https://extra.example/w/api.php"]}""");
        var h=new Handler(q=>{
            Assert.Equal("extra.example",q["host"]);
            return q["action"]=="query"?Results("Astrageldon","An unrelated item"):
                q["page"]=="Astrageldon"?Page("Astrageldon"):Missing();
        });
        using var http=new HttpClient(h);
        var time=DateTimeOffset.UtcNow;
        var p=new MediaWikiOnlineProvider(new DiskWikiCache(folder,()=>time),new WikiRepository([e]),()=>true,ModWikiRegistry.Load(config),null,http);
        var first=await p.TryEnrichOnlineDetailedAsync(e);
        Assert.Equal(OnlineLookupStatus.Success,first.Status);
        Assert.Equal("https://extra.example/w/index.php?title=Astrageldon",first.Entry!.Source.WikiUrl);
        int attempts=h.Requests.Count;
        time=time.AddDays(7).AddSeconds(-1);
        Assert.Equal(OnlineLookupStatus.Success,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        Assert.Equal(attempts,h.Requests.Count);
        time=time.AddSeconds(1);
        Assert.Equal(OnlineLookupStatus.Success,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        Assert.Equal(attempts*2,h.Requests.Count);
    }

    [Fact]
    public async Task CancellationDuringFallbackNeverParsesOrCachesAResult()
    {
        var e=Boss();
        using var cancel=new CancellationTokenSource();
        var h=new Handler(q=>{
            if(q["action"]!="query") return Missing();
            cancel.Cancel();
            return Results("Storm Weaver Prime");
        });
        using var http=new HttpClient(h);
        var cache=new DiskWikiCache(folder);
        var p=new MediaWikiOnlineProvider(cache,new WikiRepository([e]),()=>true,client:http);
        var r=await p.TryEnrichOnlineDetailedAsync(e,cancel.Token);
        Assert.Equal(OnlineLookupStatus.NetworkOrRateLimited,r.Status);
        Assert.Same(e,r.Entry);
        Assert.Equal("query",h.Requests[^1]["action"]);
        Assert.Null(cache.Get(e.Id));
    }

    [Fact]
    public async Task TransportFailureCanUseTheOtherRegisteredHost()
    {
        var e=Boss(mod:"InfernumMode");
        var h=new Handler(q=>q["host"]=="infernummod.wiki.gg"
            ? throw new HttpRequestException("connection unavailable")
            : Page("Storm Weaver"));
        using var client=new HttpClient(h);
        var p=new MediaWikiOnlineProvider(new DiskWikiCache(folder),new WikiRepository([e]),()=>true,client:client);
        Assert.Equal(OnlineLookupStatus.Success,(await p.TryEnrichOnlineDetailedAsync(e)).Status);
        Assert.Equal(new[]{"infernummod.wiki.gg","calamitymod.wiki.gg"},h.Requests.Select(q=>q["host"]));
    }

    [Fact]
    public void RegistryIncludesModsAndLoadsCustomRoutesWithoutMutatingBuiltIns()
    {
        foreach(var mod in "Terraria CalamityMod InfernumMode CatalystMod CalamityHunt HuntOfTheOldGod NoxusBoss ThoriumMod Fargowiltas FargowiltasSouls SpiritMod SpiritReforged Redemption ModOfRedemption StarsAbove SOTS Spooky Aequus Consolaria Remnants VitalityMod HomewardJourney ContinentOfJourney".Split())
            Assert.NotEmpty(ModWikiRegistry.Endpoints(mod));
        Assert.Equal(new[]{"infernummod.wiki.gg","calamitymod.wiki.gg"},ModWikiRegistry.Endpoints("InfernumMode").Select(u=>new Uri(u).Host));
        var file=Path.Combine(folder,"custom_mod_wikis.json");
        Assert.Empty(ModWikiRegistry.Load(file).GetEndpoints("Extra"));
        File.WriteAllText(file,"""
            {"Extra":["http://site.example/api.php","https://localhost/api.php","https://127.0.0.1/api.php",
                      "https://name:pass@site.example/api.php","https://site.example/news","https://site.example/w/api.php",
                      "https://custom.wiki.gg/","https://site.example/w/api.php"],
             "ThoriumMod":["https://mirror.example/api.php"],"Broken":7}
            """);
        var registry=ModWikiRegistry.Load(file);
        Assert.Equal(new[]{"https://site.example/w/api.php","https://custom.wiki.gg/api.php"},registry.GetEndpoints("extra"));
        Assert.Equal("https://mirror.example/api.php",registry.GetEndpoints("ThoriumMod")[0]);
        Assert.Empty(ModWikiRegistry.Endpoints("Extra"));
        File.WriteAllText(file,"{broken");
        Assert.NotEmpty(ModWikiRegistry.Load(file).GetEndpoints("ThoriumMod"));
    }
}
