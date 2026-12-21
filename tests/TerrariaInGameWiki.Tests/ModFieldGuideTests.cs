using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class ModFieldGuideTests : IDisposable
{
    private readonly string dir=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"wiki-terms-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(dir,true);
    private static WikiEntry Item(string mod="TestMod",int id=7777,string title="Red Glove")=>new(){
        Id=$"item:{mod}/Glove",SourceMod=mod,Title=title,Kind=WikiEntryKind.Item,
        PrimaryIcon=new(WikiIconKind.Item,ModFullName:mod+"/Glove",RuntimeId:id),
        Source=new(WikiOrigin.RuntimeOnly),
        RuntimeData=new(Item:new(id,mod,8,"Melee",5,20,3,1,1,20,["Heals 5%","No regeneration"],
            [new(1,id,1,[new(2,3,[])],[4],["At night"]){StableKey="source-key"}],[],[],null,[]))};
    private static MachineTerms Gloss(WikiEntry e)=>new(ModText.Hash(e),new(){
        [e.Title]="赤手套",["Heals 5%"]="回复5%",["No regeneration"]="无再生",["Melee"]="近战",["At night"]="夜间"});
    [Fact] public void DisplayPersistsButGameTextAndRecipeIdentityAreIntact()
    {
        var e=Item();var t=new ModLexicon(dir,[e]);
        Assert.Equal(5,t.Missing(e).Length);
        t.Cache(new Dictionary<string,MachineTerms>{{e.Id,Gloss(e)}});
        Assert.Empty(t.Missing(e));
        var both=t.Apply(e);
        Assert.Equal("赤手套",both.Title);
        Assert.Contains("Red Glove",both.Aliases);
        Assert.Contains("回复5%  /  Heals 5%",both.RuntimeData!.Item!.Tooltip);
        t.SetMode(ModNameMode.Chinese);
        var fresh=new ModLexicon(dir,[e]);
        var cn=fresh.Apply(e).RuntimeData!.Item!;
        Assert.Equal("近战",cn.DamageType);Assert.Equal("夜间",cn.CraftedFrom[0].Conditions.Single());
        Assert.Equal("source-key",cn.CraftedFrom[0].StableKey);
        fresh.SetMode(ModNameMode.Original);
        Assert.Equal(e.Title,fresh.Apply(e).Title);
        Assert.Equal(e.RuntimeData!.Item!.Tooltip,fresh.Apply(e).RuntimeData!.Item!.Tooltip);
        var changed=e with {RuntimeData=new(Item:e.RuntimeData.Item with{Tooltip=["Heals 10%"]})};
        Assert.Contains("Heals 10%",fresh.Missing(changed));
        Assert.Null(fresh.Apply(changed).Names);
    }
    [Fact] public void PrecedenceAndRemovalWorkAcrossRestarts()
    {
        var e=Item();var cn=Item("Other",7788,"官方译名");
        var t=new ModLexicon(dir,[e,cn]);
        t.Cache(new Dictionary<string,MachineTerms>{{e.Id,Gloss(e)}});
        foreach(var x in new[]{e,cn})
            t.Import(new(1,x.SourceMod,new(){{x.Id,new("社区译名",["红手套"])}}));
        Assert.Equal("官方译名",t.Apply(cn).Title);
        Assert.Equal("社区译名",t.Apply(e).Title);
        t.Edit(e.Id,"个人译名","手手、手手，手套");
        var loaded=new ModLexicon(dir,[e,cn]);
        Assert.Equal("个人译名",loaded.Apply(e).Title);
        Assert.Equal(2,loaded.Personal(e.Id)!.Aliases.Length);
        loaded.ClearShared("TestMod");loaded.Edit(e.Id,"","");
        Assert.Equal("赤手套",loaded.Apply(e).Title);
        Assert.NotNull(loaded.Shared(cn.Id));
    }
    [Fact] public void SearchScopesCollisionsAndKeepsOriginalDescriptions()
    {
        var a=Item();var b=Item("Other",9999);
        var t=new ModLexicon(dir,[a,b]);var search=new WikiSearchEngine([a,b],new Pinyin(new StringReader("")));
        t.Cache(new Dictionary<string,MachineTerms>{{a.Id,Gloss(a)}});
        foreach(var e in new[]{a,b})t.Edit(e.Id,"","吸血爪");
        t.SetMode(ModNameMode.Chinese);
        var all=new[]{t.Apply(a),t.Apply(b)};search.RefreshTerms(all);
        Assert.Equal(2,search.Search("吸血爪").Count);
        Assert.Equal(a.Id,search.Search("@TestMod 吸血爪").Single().EntryId);
        Assert.Equal(a.Id,search.Search("@TestMod #Heals").Single().EntryId);
        Assert.Equal(a.Id,search.Search("#回复").Single().EntryId);
        Assert.Equal(2,search.Search("Red Glove").Count);
        var repo=new WikiRepository([]);repo.RefreshTerms(all);
        Assert.Null(repo.ResolveLink(new(Title:"吸血爪")));
        Assert.Equal(a.Id,repo.ResolveLink(new(ItemId:7777))!.Id);
        Assert.Empty(new WikiSearchEngine(all,new Pinyin(new StringReader("")),()=>false).BrowseForPlayer("吸血爪",WikiBrowseCategory.All).Hits);
    }
    [Fact] public void VanillaBundleNamesUseIconsAndCanonicalNamesWin()
    {
        var wall=new WikiEntry{Id="wiki:w",Title="血肉墙",PrimaryIcon=new(WikiIconKind.Npc,113),Kind=WikiEntryKind.Boss};
        var e=Item();var t=new ModLexicon(dir,[wall,e]);t.Edit(e.Id,"血肉墙","");
        var repo=new WikiRepository([t.Apply(e),t.Apply(wall)]);
        Assert.Equal(wall.Id,repo.ResolveLink(new(Title:"肉山"))!.Id);
        Assert.Equal(wall.Id,repo.ResolveLink(new(Title:"血肉墙"))!.Id);
    }
    [Fact] public void PacksAreScopedPreviewedAndKeepLocalEdits()
    {
        var e=Item();var t=new ModLexicon(dir,[e]);
        t.Edit(e.Id,"手套","红爪");t.Cache(new Dictionary<string,MachineTerms>{{e.Id,Gloss(e)}});
        var json=t.Export(e.SourceMod,true);
        Assert.DoesNotContain("Heals",t.Export(e.SourceMod));
        var read=t.Preview(json,e.SourceMod);
        Assert.True(read.Entries[e.Id].IncludesSuggestions);
        Assert.Null(t.Shared(e.Id));
        Assert.Throws<InvalidDataException>(()=>t.Preview(json,"Other"));
        Assert.Throws<InvalidDataException>(()=>t.Preview(json.Replace("/Glove","/Wrong"),e.SourceMod));
        Assert.Throws<InvalidDataException>(()=>t.Preview(json.Replace("回复5%","回复50%"),e.SourceMod));
        Assert.Throws<InvalidDataException>(()=>t.Edit(e.Id,"[i:1]",""));
        t.Edit(e.Id,"本地","");t.Import(read);
        Assert.Equal("本地",t.Apply(e).Title);Assert.Contains("红爪",t.Apply(e).Aliases);
    }
    [Fact] public void BrokenFileIsNeverOverwritten()
    {
        var e=Item();string path=Path.Combine(dir,"ModTerms.json");File.WriteAllText(path,"not-json");
        var t=new ModLexicon(dir,[e]);Assert.NotNull(t.Warning);
        Assert.Throws<InvalidDataException>(()=>t.Edit(e.Id,"新名",""));
        Assert.Equal("not-json",File.ReadAllText(path));
    }
    [Theory]
    [InlineData("{\"0\":\"回复50%\"}")]
    [InlineData("{\"0\":\"回复5\"}")]
    [InlineData("{\"1\":\"回复5%\"}")]
    [InlineData("{\"0\":\"回复5%\",\"1\":\"额外\"}")]
    [InlineData("{\"0\":\"Heals 5%\"}")]
    public void RejectsUnverifiedOutput(string raw)=>Assert.Throws<InvalidDataException>(()=>ModText.Parse(raw,["Heals 5%"]));
    [Fact] public void AcceptsWrapperAndPreservesFields()
    {
        var result=ModText.Parse("{\"lines\":{\"1\":\"造成{0}点伤害\",\"0\":\"回复5％\"}}",["Heals 5%","Deals {0} damage"]);
        Assert.Equal("回复5％",result["Heals 5%"]);
        Assert.Equal("造成{0}点伤害",result["Deals {0} damage"]);
    }
    [Fact] public void PromptOnlyUsesRelevantTermsFromSameModAndVanilla()
    {
        var target=Item();
        var vanilla=new WikiEntry{Id="v",Title="烈火手套",EnglishTitle="Fire Gauntlet"};
        var foreign=new WikiEntry{Id="x",Title="另一个模组",EnglishTitle="Cold Moon",SourceMod="Other"};
        var terms=new ModText.Glossary(target.SourceMod,[vanilla,foreign]);
        var result=ModText.Prompt(target,["Cannot use with Fire Gauntlet or Cold Moon"],terms);
        Assert.Contains("烈火手套",result);Assert.DoesNotContain("另一个模组",result);
        Assert.Empty(terms.Matches("Fire Gauntlets"));
    }
    [Fact] public void PartialCacheDoesNotDiscardEarlierFields()
    {
        var e=Item();var t=new ModLexicon(dir,[e]);
        t.Cache(new Dictionary<string,MachineTerms>{{e.Id,new(ModText.Hash(e),new(){{e.Title,"手套"}})}});
        t.Cache(new Dictionary<string,MachineTerms>{{e.Id,new(ModText.Hash(e),new(){{"Heals 5%","回复5%"}})}});
        Assert.Equal("手套",t.Apply(e).Title);
        Assert.DoesNotContain("Heals 5%",t.Missing(e));
    }
    [Fact] public void SoftWrapKeepsChanceAndHealInOneCheckedSentence()
    {
        string[] lines=["Critical strikes have a 20% chance to heal you for","5% of the damage dealt","No regeneration"];
        var segments=ModText.TooltipSegments(lines).ToArray();
        Assert.Equal(2,segments.Length);
        Assert.True(ModText.PreservesValues(segments[0],"暴击有20%几率恢复相当于伤害5%的生命值"));
        Assert.False(ModText.PreservesValues(segments[0],"暴击有20%几率恢复生命值"));
        Assert.Equal(lines[2],segments[1]);
    }
    [Fact] public void NoArticleShowsGameSourcesAndUnknownMechanics()
    {
        var e=Item();var r=new WikiRepository([e]);
        var facts=ModDossier.Facts(e,r);
        Assert.Contains("合成 1",facts);Assert.Contains("×3",facts);
        var other=e with{RuntimeData=new(Item:e.RuntimeData!.Item! with {CraftedFrom=[]})};
        Assert.Contains("获取方式待确认",ModDossier.Facts(other,r));
        var question=ModDossier.Research(e.SourceMod,3,e);
        Assert.Contains(e.Id,question);Assert.Contains("@TestMod",question);Assert.Contains("待确认",question);
    }
    [Fact] public void NpcAndBuffTermsUseIndependentStableIds()
    {
        var a=new WikiEntry{Id="npc:Mo/One",SourceMod="Mo",Title="One",Kind=WikiEntryKind.Boss,
            RuntimeData=new(Npc:new(12,"Mo",10,1,2,0,true,false,[new(12,21,1,1,1,["At night"])],[]))};
        var b=new WikiEntry{Id="buff:Mo/One",SourceMod="Mo",Title="One",Kind=WikiEntryKind.Buff,
            RuntimeData=new(Buff:new(45,"Mo","One","Stronger",false))};
        var terms=new ModLexicon(dir,[a,b]);terms.SetMode(ModNameMode.Chinese);
        terms.Import(new(1,"Mo",new(){{a.Id,new("首领",[],new(){{"At night","夜间"}})},{b.Id,new("增益",[],new(){{"Stronger","更强"}})}}));
        Assert.Empty(terms.Missing(a));Assert.Empty(terms.Missing(b));
        Assert.Equal("夜间",terms.Apply(a).RuntimeData!.Npc!.Drops[0].Conditions[0]);
        var buff=terms.Apply(b).RuntimeData!.Buff!;Assert.Equal("增益",buff.Name);Assert.Equal("更强",buff.Description);
        Assert.Contains("首领",ModText.Prompt(a,["One"],new("Mo",[terms.Apply(a)])));
    }
}
