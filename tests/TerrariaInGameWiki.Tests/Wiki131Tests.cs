using System.Net;
using System.Text.Json;
using TerrariaInGameWiki;
using Xunit;

namespace TerrariaInGameWiki.Tests;
[Collection("Isolated locale")]
public sealed class Wiki131Tests : IDisposable
{
    private readonly string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Wiki131-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(dir,true);
    [Fact]
    public void FoldingIsOptInAndUsingAHiddenToolRestoresIt()
    {
        var p=new ReaderPreferences(dir);
        for(int i=0;i<25;i++)p.Visit();
        Assert.False(p.Folded("Stock"));
        p.ToggleFold();
        for(int i=0;i<19;i++)p.Visit();
        p.Use("Stock");
        p.Visit();
        Assert.True(p.Folded("Route"));
        Assert.False(p.Folded("Stock"));
        var loaded=new ReaderPreferences(dir);
        Assert.True(loaded.Folded("Route"));
        loaded.Use("Route");
        Assert.False(loaded.Folded("Route"));
        loaded.ToggleFold();
        Assert.False(loaded.Folded("Compare"));
    }
    [Fact]
    public void PracticeAndLearnedTipsCanBeSkippedOrResetAcrossSessions()
    {
        var p=new ReaderPreferences(dir);
        Assert.True(p.OfferTour);
        p.FinishTour();
        Assert.False(p.Hint("lookup"));
        Assert.True(p.Hint("lookup"));
        var loaded=new ReaderPreferences(dir);
        Assert.False(loaded.OfferTour);
        Assert.False(loaded.Hint("lookup"));
        Assert.False(loaded.Hint("lookup"));
        loaded.ToggleHints();
        Assert.False(loaded.Hint("planner"));
        Assert.False(loaded.Hint("planner"));
        loaded.Reset();
        Assert.True(loaded.OfferTour);
        Assert.False(loaded.Shortcuts);
    }
    private sealed class Web : HttpMessageHandler
    {
        public List<string> Calls=[];
        public bool Fail,EnglishOnly;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            string path=req.RequestUri!.AbsolutePath;
            Calls.Add(path);
            string text=!EnglishOnly && path=="/zh/api.php"?"非常实用的中文介绍":"Here is a useful English description.";
            return Task.FromResult(new HttpResponseMessage(Fail?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(new {parse=new {title="Example",text="<p>"+text+"</p>",revid=Calls.Count}}))});
        }
    }
    [Fact]
    public void CompareKeepsOriginalLinksAndCopiesOnlyPublicFields()
    {
        var link=new LinkInline("Original",new(EntryId:"test"));
        var page=new WikiEntry{Id="item:Demo/A",Title="物品",SourceMod="Demo",Summary="Old",
            Sections=[new("intro","Intro",[new ParagraphBlock([link])])],
            Source=new(WikiOrigin.OnlineCache,"https://example.org/wiki/Demo?private=dont-copy","123")};
        var zh=page with {Summary="新",Sections=[new("intro","简介",[new ParagraphBlock([new TextInline("译文")])])]};
        var pair=ArticleReview.Compare(zh,page);
        Assert.Contains("Old",pair.Summary);
        Assert.Contains("新",pair.Summary);
        Assert.Single(zh.Sections[0].Blocks);
        Assert.Contains(page.Sections[0].Blocks[0],pair.Sections[0].Blocks);
        string info=ArticleReview.Feedback(page,"1.3.1","2.0",OnlineLookupStatus.Success.ToString());
        Assert.Contains(page.Id,info);
        Assert.Contains("2.0",info);
        Assert.DoesNotContain("private",info);
        Assert.DoesNotContain(page.Summary,info);
    }

    [Fact]
    public async Task ForcedEnglishRefreshKeepsChineseAndRetryCanRecover()
    {
        var entry=new WikiEntry{Id="item:ThoriumMod/ThoriumBar",Title="瑟银锭",EnglishTitle="Thorium Bar",SourceMod="ThoriumMod"};
        var old=WikiL10n.IsChineseProvider;
        var web=new Web();
        using var client=new HttpClient(web);
        var cache=new DiskWikiCache(dir);
        var provider=new MediaWikiOnlineProvider(cache,new WikiRepository([entry]),()=>true,client:client);
        try{
            WikiL10n.IsChineseProvider=()=>true;
            var zh=(await provider.TryEnrichOnlineAsync(entry))!;
            Assert.True((await provider.TryEnrichOnlineDetailedAsync(entry)).FromCache);
            web.EnglishOnly=true;
            var refresh=await provider.RefreshAsync(zh,default);
            Assert.True(refresh.FallbackPreserved);
            Assert.Equal(zh.Summary,refresh.Entry!.Summary);
            Assert.Equal(zh.Summary,cache.Get(entry.Id)!.Summary);
            web.EnglishOnly=false;
            Assert.False((await provider.RefreshAsync(zh,default)).FromCache);
        }finally{WikiL10n.IsChineseProvider=old;}
    }

    [Fact]
    public void CalamityBoxIncludesOfflineAdvice()
    {
        var bag=new WikiEntry{Id="item:CalamityMod/DesertScourgeBag",Title="宝藏袋",SourceMod="CalamityMod",Kind=WikiEntryKind.Item};
        Assert.Contains("荒漠灾虫",OfflineModGuide.Guide(bag)?.Text??"");
        Assert.Null(OfflineModGuide.Guide(bag with {SourceMod="Other"}));
    }
    [Fact]
    public async Task RefreshOnlyOneEntryAndRetainLastGoodBodyOnFailure()
    {
        var e=new WikiEntry{Id="one",Title="永恒之魂",SourceMod="FargowiltasSouls"};
        var web=new Web();
        using var http=new HttpClient(web);
        var cache=new DiskWikiCache(dir);
        var p=new MediaWikiOnlineProvider(cache,new WikiRepository([e]),()=>true,client:http);
        var first=(await p.TryEnrichOnlineAsync(e))!;
        var other=e with {Id="two", Title="泰拉之魂"};
        await p.TryEnrichOnlineAsync(other);
        var refreshed=(await p.RefreshAsync(first,default)).Entry!;
        Assert.Equal("3",refreshed.Source.Version);
        web.Fail=true;
        Assert.NotEqual(OnlineLookupStatus.Success,(await p.RefreshAsync(refreshed,default)).Status);
        Assert.Equal("3",cache.Get(e.Id)!.Source.Version);
        Assert.Equal("2",cache.Get(other.Id)!.Source.Version);
    }

    [Fact]
    public async Task LanguagesHaveSeparateCachesAndUseTheirOwnSites()
    {
        var entry=new WikiEntry{Id="item:ThoriumMod/ThoriumBar",Title="瑟银锭",EnglishTitle="Thorium Bar",SourceMod="ThoriumMod"};
        var old=WikiL10n.IsChineseProvider;
        var web=new Web();
        using var client=new HttpClient(web);
        var cache=new DiskWikiCache(dir);
        var provider=new MediaWikiOnlineProvider(cache,new WikiRepository([entry]),()=>true,client:client);
        try
        {
            WikiL10n.IsChineseProvider=()=>true;
            var zh=(await provider.TryEnrichOnlineAsync(entry))!;
            Assert.Contains("中文",zh.Summary);
            WikiL10n.IsChineseProvider=()=>false;
            Assert.Null(cache.Get(entry.Id));
            Assert.Empty(cache.AllEntries());
            var en=(await provider.TryEnrichOnlineAsync(entry))!;
            Assert.Contains("English",en.Summary);
            WikiL10n.IsChineseProvider=()=>true;
            Assert.Equal(zh.Summary,(await provider.TryEnrichOnlineAsync(entry))!.Summary);
            Assert.Equal(zh.Summary,Assert.Single(cache.AllEntries()).Summary);
            Assert.Equal(new[]{"/zh/api.php","/api.php"},web.Calls);
        }
        finally { WikiL10n.IsChineseProvider=old; }
    }
}
