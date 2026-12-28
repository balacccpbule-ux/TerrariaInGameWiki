using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiEntry ClassicSword()=>new(){
        Id="item:CalRD/ArkoftheCosmos",Title="Ark of the Cosmos",SourceMod="CalRD",
        Kind=WikiEntryKind.Item,Source=new(WikiOrigin.RuntimeOnly),
        PrimaryIcon=new(WikiIconKind.Item,ModFullName:"CalRD/ArkoftheCosmos",RuntimeId:8912),
        RuntimeData=new(Item:new(8912,"CalRD",501,"Melee",15,15,9,0,0,0,["Fires different homing projectiles based on what biome you're in"],
            [new(1,8912,1,[new(12,4,[])],[823],["At night"])],[],[],null,[]))};

    [Fact] public void ClassicSearchDoesNotRedirectTheModernModOrInstallWikiRoutes()
    {
        var old=ClassicSword();
        var modern=old with {SourceMod="CalamityMod",Id="item:CalamityMod/ArkoftheCosmos"};
        var index=new ModSearchCatalog([modern,old],new Pinyin(TextReader.Null),null);
        foreach(var query in new[]{"@旧灾厄","@灾厄经典版","@1457","@1.4.5.7"}){
            var filter=index.Parse(query+" 鸿蒙方舟");
            Assert.True(filter.Matches("CalRD"));Assert.False(filter.Matches("CalamityMod"));
            Assert.Equal("鸿蒙方舟",filter.Text);
        }
        Assert.False(index.Parse("@灾厄").Matches("CalRD"));
        Assert.True(index.Parse("@灾厄").Matches("CalamityMod"));
        Assert.Empty(ModWikiRegistry.Endpoints("CalRD"));
        Assert.Null(OfflineModGuide.Guide(old with {Id="item:CalRD/DesertMedallion"}));
        var terms=new ModLexicon(root,[old]);
        var cn=terms.Apply(old);
        Assert.Equal("鸿蒙方舟",cn.Title);
        Assert.Contains("宇宙方舟",cn.Aliases);
        Assert.Contains("追踪弹",cn.RuntimeData!.Item!.Tooltip[0]);
        Assert.Equal("玩家译名",terms.Apply(old with {Title="玩家译名"}).Title);
        Assert.Equal("Ark of the Cosmos",old.Title);
        Assert.Equal(501,cn.RuntimeData.Item.Damage);
    }
    [Fact] public void PlaceholderStationUsesUniquePlacingItemAndHonorsOriginalMode()
    {
        var item=ClassicSword() with {Id="item:CalRD/DraedonsForge",Title="Draedon's Forge"};
        var tile=item with {Id="tile:CalRD/DraedonsForge",Title="Classic · 制作站 #829",Kind=WikiEntryKind.Tile,
            RuntimeData=new(Tile:new(829,"CalRD",[8912]))};
        var terms=new ModLexicon(root,[item,tile]);
        Assert.Equal("嘉登熔炉",terms.Apply(tile).Title);
        Assert.Equal("原有名称",terms.Apply(tile with {Title="原有名称"}).Title);
        Assert.Equal(tile.Title,terms.Apply(tile with {RuntimeData=new(Tile:new(829,"CalRD",[8912,1]))}).Title);
        terms.SetMode(ModNameMode.Original);
        Assert.Equal(item.Title,terms.Apply(tile).Title);
    }
    [Fact] public void BasicGuideRequiresNoCuratedSourceAndDoesNotReplaceOriginal()
    {
        var e=ClassicSword() with {SourceMod="SmallExample",Id="item:SmallExample/Example"};
        string Describe(WikiEntry page)=>ModArticle.Describe(page,new WikiRepository([page]),id=>"工作台");
        var text=Describe(e);
        foreach(var part in new[]{"501","工作台","×4","At night"})Assert.Contains(part,text);
        Assert.Empty(e.Summary);
        Assert.Empty(e.Sections);
        Assert.Empty(Describe(e with {SourceMod="Terraria"}));
        Assert.Contains("未查到",Describe(e with {RuntimeData=new(Item:e.RuntimeData!.Item! with {CraftedFrom=[]})}));
        Assert.Contains("可能掉落",Describe(e with {RuntimeData=new(Npc:new(3,"SmallExample",300,8,25,0,true,false,[new(3,12,1,2,.1f,[])],[]))}));
    }
    [Fact] public async Task InsightUsesOnlyBoundedEvidenceAndKeepsPreviousAnswerOnFailure()
    {
        var entry=ClassicSword();
        var request=EntryInsight.Prepare(entry,"1.0.0.8","zh","本局伤害 501");
        var tips=new EntryInsight(root);
        Assert.Null(tips.Read(request));
        int calls=0;
        using var service=Assistant(async(req,ct)=>{
            using var body=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            Assert.False(body.RootElement.TryGetProperty("tools",out _));
            var messages=body.RootElement.GetProperty("messages");
            Assert.Equal(2,messages.GetArrayLength());
            Assert.Equal(request.Evidence,messages[1].GetProperty("content").GetString());
            Assert.DoesNotContain("world-A",request.Evidence);
            Assert.DoesNotContain(FixtureKey,request.Evidence);
            calls++;
            return Reply("<think>not displayed</think>建议先比较不同地形下的弹道。");
        },capture:()=>throw new Exception("No player context"));
        Assert.True(tips.Begin(request,ct=>service.CompleteRawAsync(Settings,request.System,request.Evidence,ct,640)));
        Assert.False(tips.Begin(request,_=>throw new Exception("duplicate")));
        for(int i=0;i<100 && tips.Running!=null;i++){tips.Poll();await Task.Delay(5);}
        Assert.Equal(1,calls);
        string? cached=new EntryInsight(root).Read(request);
        Assert.Equal("建议先比较不同地形下的弹道。",cached);
        Assert.Null(tips.Read(EntryInsight.Prepare(entry,"1.0.0.9","zh","本局伤害 501")));
        Assert.Null(tips.Read(EntryInsight.Prepare(entry,"1.0.0.8","en","本局伤害 501")));
        Assert.Null(tips.Read(EntryInsight.Prepare(entry,"1.0.0.8","zh","本局伤害 502")));
        tips.Begin(request,_=>Task.FromResult<(string?,string?)>((null,"failed")));
        tips.Poll();Assert.True(tips.Failed(request));Assert.Equal(cached,tips.Read(request));
        tips.Begin(request,_=>Task.FromResult<(string?,string?)>(("late reply",null)));
        tips.Cancel();Assert.Null(tips.Poll());Assert.Equal(cached,tips.Read(request));
    }
}
