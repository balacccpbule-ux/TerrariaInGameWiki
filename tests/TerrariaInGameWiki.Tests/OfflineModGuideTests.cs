using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class OfflineModGuideTests : IDisposable
{
    private readonly string dir=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"wiki-local-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(dir,true);
    private static WikiEntry Item(string key="GrandFlareGun",string title="Grand Flare Gun",string mod="ThoriumMod")=>new(){
        Id=$"item:{mod}/{key}",SourceMod=mod,Title=title,Kind=WikiEntryKind.Item,
        PrimaryIcon=new(WikiIconKind.Item,ModFullName:mod+"/"+key,RuntimeId:7777),
        Source=new(WikiOrigin.RuntimeOnly),
        RuntimeData=new(Item:new(7777,mod,0,"",5,20,3,1,1,20,["Requires Storm Flares to function","Can change in 5 seconds"],
            [new(1,7777,1,[new(2,3,[])],[4],[]){StableKey="old-route"}],[],[],null,[]))};

    [Fact] public void OfflineFieldsDoNotChangeRawTextOrRecipes()
    {
        var e=Item();var terms=new ModLexicon(dir,[e]);var both=terms.Apply(e);
        Assert.Equal("辉耀信号枪",both.Title);
        Assert.Equal("内置中文",both.Names!.Origin);
        Assert.Contains(e.Title,both.Aliases);
        Assert.Contains("大信号枪",both.Aliases);
        Assert.Equal("需要装填风暴信号弹  /  Requires Storm Flares to function",both.RuntimeData!.Item!.Tooltip[0]);
        Assert.Equal("Requires Storm Flares to function",e.RuntimeData!.Item!.Tooltip[0]);
        Assert.Same(e.RuntimeData.Item.CraftedFrom,both.RuntimeData.Item.CraftedFrom);
        Assert.Equal("Can change in 5 seconds",terms.Missing(e).Single());
        Assert.False(terms.HasTranslation(e));
        Assert.Empty(Directory.GetFiles(dir));
        terms.SetMode(ModNameMode.Chinese);
        var cn=terms.Apply(e);
        Assert.Equal("需要装填风暴信号弹",cn.RuntimeData!.Item!.Tooltip[0]);
        var search=new WikiSearchEngine([cn],new Pinyin(new StringReader("")));
        foreach(string q in new[]{"大信号枪","辉耀信号枪","Grand Flare Gun","#Storm Flares","#风暴信号弹"})
            Assert.Equal(e.Id,search.Search("@ThoriumMod "+q).Single().EntryId);
        terms.SetMode(ModNameMode.Original);
        Assert.Same(e,terms.Apply(e));
    }

    [Fact] public void NameOverridesRemainReversibleAndNativeTitlesWin()
    {
        var e=Item();var terms=new ModLexicon(dir,[e]);
        Assert.Equal("模组自带译名",terms.Apply(e with{Title="模组自带译名"}).Title);
        terms.Import(new(1,e.SourceMod,new(){{e.Id,new("大家的译名",[])}}));
        Assert.Equal("大家的译名",terms.Apply(e).Title);
        terms.Edit(e.Id,"我的译名","");
        Assert.Equal("我的译名",terms.Apply(e).Title);
        Assert.Contains("辉耀信号枪",terms.Apply(e).Aliases);
        terms.Edit(e.Id,"","");terms.ClearShared(e.SourceMod);
        Assert.Equal("辉耀信号枪",terms.Apply(e).Title);
    }

    [Fact] public void MatchingIsScopedAndDoesNotInventEntries()
    {
        var e=Item(mod:"OtherMod");var terms=new ModLexicon(dir,[e]);
        Assert.Null(OfflineModGuide.Start(e.SourceMod));
        Assert.Same(e,terms.Apply(e));Assert.Single(terms.Raw);
        Assert.Null(OfflineModGuide.Find(e with{Id=Item().Id}));
        Assert.Null(OfflineModGuide.Find(Item() with{Kind=WikiEntryKind.Npc}));
        Assert.Equal("",OfflineModGuide.Name(Item("Chair","New Thorium Chair")));
        Assert.Equal("瑟银椅",OfflineModGuide.Name(Item("ThoriumChair","Thorium Chair")));
        Assert.Equal("",OfflineModGuide.Name(Item("ThoriumChair","Thorium Chair","CalamityMod")));
        Assert.Null(OfflineModGuide.Field("ThoriumMod","Requires Storm Flares to function at night"));
        Assert.Null(OfflineModGuide.Guide(e));
        Assert.Equal("交响伤害提高 17%",OfflineModGuide.Field("ThoriumMod","17% increased symphonic damage"));
        Assert.Null(OfflineModGuide.Field("ThoriumMod","17% increased symphonic damage while airborne"));
        Assert.Null(OfflineModGuide.Field("ThoriumMod","-10% increased symphonic damage"));
    }

    [Fact] public void RelatedPagesHaveTypedIdsFromTheSameMod()
    {
        var keys=OfflineModGuide.Keys.ToHashSet(StringComparer.Ordinal);
        foreach(var id in keys){
            string mod=id.Split(':')[1].Split('/')[0];
            var entry=Item(mod:mod) with {Id=id,Kind=id.StartsWith("npc:")?WikiEntryKind.Boss:WikiEntryKind.Item};
            var note=OfflineModGuide.Find(entry)!;
            Assert.True(ModLexicon.Han(note.Name),id);
            foreach(string link in note.Links.Concat(OfflineModGuide.Start(mod)!.Links)){
                Assert.Contains(link,keys);
                Assert.Contains(":"+mod+"/",link);
            }
            Assert.DoesNotContain(id,note.Links);
        }
        Assert.Contains("大师之魂",OfflineModGuide.Guide(Item("EternitySoul","Soul of Eternity","FargowiltasSouls"))!.Text);
        Assert.Contains("地牢守卫",OfflineModGuide.Guide(Item("SuspiciousSkull","Suspicious Skull","Fargowiltas"))!.Text);
    }
}
