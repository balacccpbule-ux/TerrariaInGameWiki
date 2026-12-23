using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

[CollectionDefinition("Isolated locale",DisableParallelization=true)]
public sealed class IsolatedLocaleCollection {}

[Collection("Isolated locale")]
public sealed class OfflinePlayerTests
{
    [Fact]
    public void GroupingPromotesExactItemAcrossPagesAndRestoresAllTargets()
    {
        SearchHit Row(string id,WikiEntryKind kind=WikiEntryKind.Tile,string mod="A")=>new(id,"Torch","",kind,mod,null,10,"");
        var tiles=Enumerable.Range(0,51).Select(i=>Row("tile:"+i)).ToArray();
        SearchHit[] raw=[..tiles, Row("item",WikiEntryKind.Item),Row("B1",mod:"B"),Row("B2",mod:"B"),
            Row("effect") with {DescriptionMatch="Light"}];
        var source=new PlayerSearchResults(raw,[],null,"Torch",false);
        var groups=new TileGroups();
        var view=groups.Reset(source);
        Assert.Equal("item",view.Hits[0].EntryId);
        Assert.Equal([0,51,2,0],view.Hits.Select(h=>h.TileVariants));
        Assert.Equal(raw.Length,view.MatchCount);
        groups.Toggle("tile:0");
        var expanded=groups.Toggle("B1");
        Assert.Equal(raw.Select(h=>h.EntryId).Order(),expanded.Hits.Where(h=>h.TileVariants==0).Select(h=>h.EntryId).Order());
        Assert.True(expanded.Hits[1].Expanded);
        Assert.Equal(view.Count,groups.Reset(source).Count);
        Assert.Same(source,groups.Reset(source,false));
        Assert.Equal("tile:0",source.Hits[0].EntryId);
    }

    private static WikiEntry Torch()=>new(){
        Id="item:8",Title="火把",Kind=WikiEntryKind.Item,EnglishTitle="Torch",Summary="火把可以照明。",
        PrimaryIcon=new(WikiIconKind.Item,8),Source=new(WikiOrigin.Offline,"https://example.org/torch"),
        Sections=[new("intro","简介",[new ParagraphBlock([new TextInline("中文原文")])])],
        RuntimeData=new(Item:new(8,"Terraria",0,"",0,1,1,1,0,1,[],
            [new(1,8,3,[new(23,1,[]),new(9,1,[100])],[],[])],[],[],null,[]))};

    [Fact]
    public void EnglishGuideUsesTheLoadedRecipeAndLeavesTranslationKeysAndLinksUntouched()
    {
        var old=WikiL10n.IsChineseProvider;
        try
        {
            WikiL10n.IsChineseProvider=()=>false;
            var source=Torch();
            WikiEntry Mat(string name,int id)=>new(){Id="item:"+id,Title=name,PrimaryIcon=new(WikiIconKind.Item,id),Kind=WikiEntryKind.Item};
            var repo=new WikiRepository([source,Mat("Gel",23),Mat("Wood",9)]);
            var e=repo.GetById(source.Id)!;
            Assert.Equal("Torch",e.Title);
            Assert.Equal(e,repo.ResolveLink(new(Title:"火把")));
            var stock=new Dictionary<int,int>{{23,1}};
            WikiEntry Preview()=>LocalArticle.Preview(e,repo,stock,id=>"Loom")!;
            var view=Preview();
            Assert.Contains("Makes 3",view.Summary);
            Assert.Contains("Missing · Any wood ×1",view.Summary);
            Assert.DoesNotContain("火把",view.Summary);
            Assert.Empty(view.Sections);
            Assert.Equal("简介",e.Sections.Single().Heading);
            Assert.Equal(source.Source,view.Source);
            Assert.Equal(source.Summary,e.Summary);
            stock[100]=1;
            Assert.Contains("Materials ready",Preview().Summary);
            Assert.Null(LocalArticle.Preview(e with {SourceMod="SampleMod"},repo,stock,_=>""));
            Assert.Null(LocalArticle.Preview(e with {Source=new(WikiOrigin.OnlineCache)},repo,stock,_=>""));
            WikiL10n.IsChineseProvider=()=>true;
            Assert.Null(LocalArticle.Preview(e,repo,stock,_=>""));
        }
        finally {WikiL10n.IsChineseProvider=old;}
    }

    [Fact]
    public void MissingRowsUseTheSameLimitedStockAndAlternativeGroupsAsTheBestRecipe()
    {
        var item=Torch();
        WikiRecipe a=new(1,8,1,[new(2,14,[])],[],[]), b=new(2,8,1,[new(2,3,[4]),new(2,4,[])],[10],[]);
        item=item with {RuntimeData=new(Item:item.RuntimeData!.Item! with {CraftedFrom=[a,b]})};
        var stock=new WorkstationStorage("all",[],1,new Dictionary<int,ChestMaterial>{{4,new(4,"Ore",2)}})
            {PersonalAtCapture=new Dictionary<int,int>{{2,3}}};
        var world=new WorldProgressSnapshot(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>(),true);
        var pick=Assert.Single(LoadoutAdvisor.Suggest([item],false,PlayerClassRole.Mixed,world,new HashSet<int>(),stock,false,true));
        Assert.Equal(b,pick.Recipe);
        Assert.Equal(2L,pick.Missing);
        Assert.Equal(pick.Missing,pick.Shortages.Sum(i=>(long)i.Stack));
        Assert.All(pick.Shortages,i=>Assert.True(i.Stack>0));
    }

    [Fact]
    public void EveryBundledHeadingHasAnEnglishLookupAndBossesHaveFieldNotes()
    {
        using var file=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Data","zh_vanilla_full.json.gz"));
        using var gzip=new GZipStream(file,CompressionMode.Decompress);
        using var json=JsonDocument.Parse(gzip);
        int supplemental=0,notes=0;
        foreach(var x in json.RootElement.GetProperty("entries").EnumerateArray())
        {
            var raw=new WikiEntry{Id=x.GetProperty("id").GetString()!,Title=x.GetProperty("title").GetString()!,
                EnglishTitle=x.GetProperty("englishTitle").GetString()!};
            var local=EnglishFieldNotes.WithTitle(raw);
            if(local!=raw)supplemental++;
            Assert.False(string.IsNullOrWhiteSpace(local.EnglishTitle),raw.Id);
            if(EnglishFieldNotes.Note(local).Length>0)notes++;
            else Assert.NotEqual("Boss",x.GetProperty("kind").GetString());
        }
        Assert.True(supplemental>=680);
        Assert.True(notes>=70);
    }
}
