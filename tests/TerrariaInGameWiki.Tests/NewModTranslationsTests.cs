using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class NewModTranslationsTests : IDisposable
{
    private readonly string dir=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"new-mod-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(dir,true);
    private static readonly AiPlannerSettings Auto=new(){
        AiEnabled=true,AutoTranslateWiki=true,Model="mock",ProviderPreset="LM Studio",EndpointUrl="http://127.0.0.1:1234/v1"};
    private static WikiEntry Item(string mod="Added",string name="Red Glove",string tip="Heals 5%")=>new(){
        Id=$"item:{mod}/Glove",SourceMod=mod,Title=name,Kind=WikiEntryKind.Item,
        RuntimeData=new(Item:new(777,mod,0,"",5,20,3,1,1,20,[tip],[],[],[],null,[]))};

    private readonly List<string> prompts=[];
    private Task<(string?,string?)> Mock(AiPlannerSettings cfg,string system,string raw,CancellationToken token,int? maxTokens)
    {
        prompts.Add(raw);
        using var json=JsonDocument.Parse(raw);
        bool french=system.Contains("French");
        var rows=json.RootElement.GetProperty("lines").EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.GetString() switch {
            "Red Glove"=>french?"Gant rouge":"红手套",
            "Heals 5%"=>french?"Soigne 5%":"恢复 5%",
            _=>"新 "+x.Value.GetString()
        });
        return Task.FromResult<(string?,string?)>((JsonSerializer.Serialize(rows),null));
    }
    [Fact] public void InstallDetectionSurvivesReloadsAndDoesNotBackfill()
    {
        var scan=new NewModTranslations(dir,Mock);
        Assert.Empty(scan.Observe(["Terraria","ModLoader","Existing"],true));
        Assert.Empty(scan.Observe(["Existing","TerrariaInGameWiki","Manual"],false));
        Assert.Empty(scan.Observe(["Manual","Existing"],true));
        Assert.Equal(new[]{"Added"},new NewModTranslations(dir,Mock).Observe(["Existing","Added","Manual"],true));
        Assert.Equal(new[]{"Added"},scan.Observe(["Existing","Added","Manual"],true));
        Assert.Empty(scan.Observe(["Existing","Manual"],true));
        Assert.Equal(new[]{"Added"},scan.Observe(["Existing","Manual","Added"],true));
    }
    [Fact] public async Task ChecksOnlyMissingRuntimeFieldsAndReusesCache()
    {
        var e=Item();var existing=Item("Existing","Secret");var native=Item("Native","已有名称","已有说明");
        var terms=new ModLexicon(dir,[e,existing,native,Item("Other") with {RuntimeData=null}]);
        var scan=new NewModTranslations(dir,Mock);
        var fields=await scan.Run(["Added","Native","Other"],terms,Auto,"zh-Hans",default);
        Assert.False(scan.Progress.Failed);
        Assert.Equal(2,scan.Progress.Done);
        Assert.DoesNotContain("Secret",Assert.Single(prompts));
        var display=terms.Snapshot(fields);
        Assert.Equal("红手套",display.Apply(e).Title);
        Assert.Empty(display.Missing(e));
        Assert.Contains("Red Glove",display.Apply(e).Aliases);
        Assert.Equal("Red Glove",e.Title);
        Assert.Throws<InvalidDataException>(()=>display.Export("Added"));
        var fresh=new NewModTranslations(dir,Mock);
        fields=await fresh.Run(["Added"],terms,Auto,"zh-Hans",default);
        Assert.Single(prompts);Assert.Equal(0,fresh.Progress.Requests);
        Assert.Equal("红手套",terms.Snapshot(fields).Apply(e).Title);
        terms.Edit(e.Id,"自定义","手手");
        Assert.Equal("自定义",terms.Snapshot(fields).Apply(e).Title);
        var changed=Item(tip:"Heals 8%");
        fields=await fresh.Run(["Added"],new ModLexicon(dir,[changed]),Auto,"zh-Hans",default);
        Assert.Equal(2,prompts.Count);Assert.Equal(1,fresh.Progress.Done);
        Assert.DoesNotContain("Heals 5%",prompts.Last());
        Assert.False(fields.Entries[e.Id].ContainsKey("Heals 5%"));
    }
    [Fact] public async Task PreferencesAndManualEditingTakePriority()
    {
        var e=Item();var terms=new ModLexicon(dir,[e]);
        var scan=new NewModTranslations(dir,Mock);
        foreach(var s in new[]{Auto with {AutoTranslateNewMods=false},Auto with {AutoTranslateWiki=false},
            Auto with {AiEnabled=false},Auto with {Model="",EndpointUrl="",ApiKey=""}})
            await scan.Run(["Added"],terms,s,"zh-Hans",default);
        terms.SetMode(ModNameMode.Original);
        await scan.Run(["Added"],terms,Auto,"zh-Hans",default);
        terms.SetMode(ModNameMode.Chinese);
        terms.Import(new(1,"Added",new(){{e.Id,new("社区名",[],new(){{"Heals 5%","恢复5%"}})}}));
        await scan.Run(["Added"],terms,Auto,"zh-Hans",default);
        Assert.Empty(prompts);
    }
    [Fact] public async Task RuntimeFallbackUsesTranslatedPlacingItemInsteadOfSendingTileIds()
    {
        var e=Item();
        var tile=new WikiEntry{Id="tile:Added/Glove",Title="Added · 物块 #699",Kind=WikiEntryKind.Tile,
            SourceMod="Added",RuntimeData=new(Tile:new(699,"Added",[777]))};
        var terms=new ModLexicon(dir,[e,tile]);
        var scan=new NewModTranslations(dir,Mock,"zh-Hans");
        var fields=await scan.Run(["Added"],terms,Auto,"fr",default);
        Assert.DoesNotContain("#699",Assert.Single(prompts));
        Assert.Equal("Gant rouge",terms.Snapshot(fields).Apply(tile).Title);
    }
    [Fact] public async Task TargetChangesDoNotMixLanguages()
    {
        var e=Item();var terms=new ModLexicon(dir,[e]);
        var scan=new NewModTranslations(dir,Mock);
        foreach(var lang in new[]{"zh-Hans","fr","zh-Hans"}){
            var fields=await scan.Run(["Added"],terms,Auto,lang,default);
            var view=terms.Snapshot(fields).Apply(e);
            Assert.Equal(lang=="fr"?"Gant rouge":"红手套",view.Title);
            Assert.Contains(lang=="fr"?"Soigne 5%":"恢复 5%",view.RuntimeData!.Item!.Tooltip.Single());
        }
        Assert.Equal(2,prompts.Count);
        await scan.Run(["Added"],terms,Auto,"en-US",default);
        Assert.Equal(2,prompts.Count);
    }
    [Fact] public async Task BadBatchStopsAndRetryRestartsAtCheckpoint()
    {
        var items=Enumerable.Range(0,15).Select(i=>Item(name:"Glove "+i) with {Id="item:Added/Glove"+i}).ToArray();
        var terms=new ModLexicon(dir,items);
        int calls=0;
        var scan=new NewModTranslations(dir,(cfg,sys,raw,ct,n)=>++calls==1?Mock(cfg,sys,raw,ct,n):
            Task.FromResult<(string?,string?)>((null,"offline")));
        AutoModFields? preview=null;
        await scan.Run(["Added"],terms,Auto,"zh-Hans",default,fields=>preview=fields);
        Assert.Equal(12,preview!.Entries.Count);
        Assert.True(scan.Progress.Failed);Assert.Equal(24,scan.Progress.Done);
        var retry=new NewModTranslations(dir,Mock);
        var saved=await retry.Run(["Added"],terms,Auto,"zh-Hans",default);
        Assert.Equal(15,saved.Entries.Count);Assert.Equal(6,retry.Progress.Done);Assert.Equal(1,retry.Progress.Requests);
    }
    [Fact] public async Task NeverPublishesChangedNumbersOrCancelledWork()
    {
        var terms=new ModLexicon(dir,[Item()]);
        var scan=new NewModTranslations(dir,(a,b,c,d,e)=>Task.FromResult<(string?,string?)>((JsonSerializer.Serialize(new[]{"红手套","恢复 8%"}.Select((s,i)=>(s,i)).ToDictionary(x=>x.i,x=>x.s)),null)));
        Assert.Empty((await scan.Run(["Added"],terms,Auto,"zh-Hans",default)).Entries);
        Assert.True(scan.Progress.Failed);
        using var stop=new CancellationTokenSource();
        var cancel=new NewModTranslations(dir,(a,b,c,d,e)=>{stop.Cancel();return Mock(a,b,c,d,e);});
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>cancel.Run(["Added"],terms,Auto,"zh-Hans",stop.Token));
        var fresh=new NewModTranslations(dir,Mock);
        await fresh.Run(["Added"],terms,Auto,"zh-Hans",default);
        Assert.Equal(2,fresh.Progress.Done);
    }
}
