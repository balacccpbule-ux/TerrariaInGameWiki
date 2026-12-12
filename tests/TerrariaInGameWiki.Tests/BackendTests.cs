using TerrariaInGameWiki;
using Xunit;
using System.IO.Compression;

namespace TerrariaInGameWiki.Tests;

public class BackendTests : IDisposable
{
    private readonly string folder = Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "scratch-" + Guid.NewGuid().ToString("N"))).FullName;
    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);
    private static List<WikiEntry> Entries()
    {
        using var stream = File.OpenRead(Data("zh_vanilla_seed.json"));
        return WikiBundles.Read(stream).Entries;
    }

    [Theory]
    [InlineData("tlr","泰拉刃")]
    [InlineData("tailaren","泰拉刃")]
    [InlineData("TERRA BlADE","泰拉刃")]
    [InlineData("泰拉","泰拉刃")]
    [InlineData("yld","叶绿锭")]
    [InlineData("yl","叶绿锭")]
    [InlineData("yelv","叶绿锭")]
    [InlineData("yelu","叶绿锭")]
    [InlineData("Chlorophyte","叶绿锭")]
    [InlineData("xrq","血肉墙")]
    [InlineData("xuerouqiang","血肉墙")]
    [InlineData("rs","血肉墙")]
    [InlineData("roushan","血肉墙")]
    [InlineData("肉山","血肉墙")]
    public void SearchFindsExpectedFirst(string query,string title)
    {
        using var dict = File.OpenText(Data("pinyin.tsv"));
        var index = new WikiSearchEngine(Entries(), new Pinyin(dict));
        Assert.Equal(title, index.Search(query).First().Title);
        Assert.Empty(index.Search(query, WikiEntryKind.Guide, "MissingMod"));
    }

    [Fact]
    public void ExactTitleOutranksAliasAndPrefix()
    {
        using var dict = new StringReader("");
        var entries = new[] { new WikiEntry { Id="1", Title="ABCX" }, new WikiEntry {Id="2", Title="Else",Aliases=["Abc"]}, new WikiEntry {Id="3",Title="abc"} };
        var index = new WikiSearchEngine(entries,new Pinyin(dict));
        Assert.Equal(new[]{"3","2","1"}, index.Search("ABC").Select(h=>h.EntryId));
        Assert.Single(index.Search("ABC",limit:1));
    }

    [Fact]
    public void SeedRoundTripsAllNodeTypesAndResolvesLinks()
    {
        var entries = Entries();
        Assert.True(entries.Count >= 20);
        var repo = new WikiRepository(entries);
        Assert.Equal(entries.Count, repo.GetAllSummaries().Count());
        var ast = new HashSet<Type>();
        void Visit(WikiBlock block)
        {
            ast.Add(block.GetType());
            IEnumerable<WikiInline> inlines = block switch {
                ParagraphBlock p => p.Inlines, ListBlock l => l.Items.SelectMany(x=>x),
                InfoboxBlock i => i.Rows.SelectMany(r=>r.Value), TableBlock t => t.Rows.SelectMany(r=>r).SelectMany(c=>c),
                _ => [] };
            foreach(var node in inlines) {
                ast.Add(node.GetType());
                if(node is LinkInline link) Assert.NotNull(repo.ResolveLink(link.Target));
            }
            if(block is CalloutBlock c) foreach(var child in c.Body) Visit(child);
        }
        foreach(var e in entries) foreach(var s in e.Sections) foreach(var b in s.Blocks) Visit(b);
        Assert.Equal(10,ast.Count);
        using var bytes = new MemoryStream();
        using(var zip = new GZipStream(bytes, CompressionMode.Compress,true))
            System.Text.Json.JsonSerializer.Serialize(zip,new WikiBundleFile { Entries=entries },WikiBundles.Json);
        bytes.Position=0;
        Assert.Equal(entries.Count,WikiBundles.Read(bytes,true).Entries.Count);
        Assert.Throws<InvalidDataException>(()=>WikiBundles.Read(new MemoryStream("{\"schemaVersion\":99,\"entries\":[]}"u8.ToArray())));
    }

    [Fact]
    public void LinkResolutionSupportsOfflineAndModIdentities()
    {
        var entries=Entries();
        entries.Add(new WikiEntry { Id="buff:example", Title="示例", Kind=WikiEntryKind.Buff,
            PrimaryIcon=new(WikiIconKind.Buff,null,"Example/Buff",42),SourceMod="Example" });
        var repo=new WikiRepository(entries);
        Assert.Equal("泰拉刃",repo.ResolveLink(new(ItemId:757))?.Title);
        Assert.Equal("血肉墙",repo.ResolveLink(new(NpcId:113))?.Title);
        Assert.Equal("血肉墙",repo.ResolveLink(new(Title:"肉山"))?.Title);
        Assert.Equal("示例",repo.ResolveLink(new(ModFullName:"Example/Buff"))?.Title);
        Assert.Equal("示例",repo.ResolveLink(new(BuffId:42))?.Title);
        Assert.Null(repo.ResolveLink(new(EntryId:"missing")));
    }

    [Fact]
    public void RuntimeMergePreservesOfflinePageAndStableLinks()
    {
        var live = new WikiEntry { Id="item:757", Title="Terra Blade", Kind=WikiEntryKind.Item,
            PrimaryIcon=new(WikiIconKind.Item,757,null,757), Source=new(WikiOrigin.RuntimeOnly) };
        var repo = new WikiRepository(Entries(),[live]);
        var offline = repo.GetById("terra-blade");
        Assert.NotNull(offline);
        Assert.NotEmpty(offline.Sections);
        Assert.Same(offline,repo.GetById("item:757"));
        Assert.Same(offline,repo.ResolveLink(new(ItemId:757)));
        Assert.Equal(20,repo.GetAllSummaries().Count());
    }

    [Fact]
    public void HistoryBranchesCapsAndPersistsBookmarks()
    {
        var entries=Entries();
        var repo=new WikiRepository(entries);
        var path=Path.Combine(folder,"bookmarks.json");
        var history=new WikiHistoryManager(repo,2,path);
        foreach(var e in entries.Take(3)) history.NavigateTo(new(EntryId:e.Id));
        Assert.Equal(2,history.RecentHistory.Count);
        Assert.Equal(entries[1].Id,history.GoBack()?.Id);
        Assert.False(history.CanGoBack);
        Assert.Equal(entries[2].Id,history.GoForward()?.Id);
        history.GoBack();
        history.NavigateTo(new(EntryId:entries[3].Id));
        Assert.False(history.CanGoForward);
        history.ToggleBookmark(entries[0].Id);
        Assert.True(new WikiHistoryManager(repo,2,path).IsBookmarked(entries[0].Id));
    }

    [Fact]
    public void CacheExpiresAndPreservesRichContent()
    {
        var now=DateTimeOffset.UtcNow;
        var cache=new DiskWikiCache(folder,()=>now);
        var entry=Entries()[0];
        cache.Put(entry,TimeSpan.FromHours(1));
        Assert.Equal(entry.Title,cache.Get(entry.Id)?.Title);
        now=now.AddHours(1);
        Assert.Null(cache.Get(entry.Id));
    }

    public void Dispose()=>Directory.Delete(folder,true);
}
