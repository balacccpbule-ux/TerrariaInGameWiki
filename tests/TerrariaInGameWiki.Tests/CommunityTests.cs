using Xunit;
using System.Text;
using System.Text.Json;
namespace TerrariaInGameWiki.Tests;
public sealed class CommunityTests
{
    private static CommunityPack Example()=>CommunityReader.Decode(Encoding.UTF8.GetBytes(CommunityReader.Example),false);
    [Fact]
    public void ComparesEachVariantIndependently(){
        var live=new CommunityRuntime();
        live.Keys.Add(9,"Terraria/Wood");live.Keys.Add(23,"Terraria/Gel");
        live.Items.Add("Terraria/Torch",new("item:8","火把",[new(7,8,3,[new(9,1,[]),new(23,1,[])],[],[])]));
        var v=new CommunityRecipe("new",[new("Terraria/Gel",1),new("Terraria/Wood",1)],3);
        var old=v with {Source="old",Output=1};
        var p=Example();var e=p.Items[0] with {Recipes=[v,old]};
        var idx=new CommunityIndex(p with {Items=[e,e]},live);
        Assert.Equal(ReferenceStatus.MaterialsMatch,idx.Checks[v]);Assert.Equal(ReferenceStatus.Different,idx.Checks[old]);
        Assert.Equal(1,idx.Duplicate);Assert.Equal(1,idx.Conflicts);Assert.Equal(1,idx.Matched);
        Assert.Throws<InvalidDataException>(()=>new CommunityIndex(p with {Items=[e,e with {Title="conflict"}]},live));
        Assert.Equal(3,live.Items["Terraria/Torch"].Recipes[0].Stack);
    }
    [Fact]
    public async Task ChangesAreLocalReversibleAndDenyAiOnUpgrade(){
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try{
            var lib=new CommunityLibrary(dir,new());Directory.CreateDirectory(lib.Imports);
            string file=Path.Combine(lib.Imports,"test.json");File.WriteAllText(file,CommunityReader.Example);
            var data=await lib.Preview(file);Assert.Empty(lib.Packs);await lib.Install(data);
            Assert.Empty(lib.Search("火把",ai:true));Assert.Single(lib.Search("torch"));
            await lib.Toggle(lib.Packs[0],true);Assert.Single(lib.Search("火把",ai:true));
            lib=new(dir,new());await lib.Loading;Assert.True(lib.CanAsk);
            await lib.Install(data);Assert.False(lib.CanAsk);
            await lib.Undo();Assert.False(lib.CanAsk);
            await lib.Toggle(lib.Packs[0],false);Assert.Empty(lib.Search(""));
            await lib.Undo();Assert.Single(lib.Search(""));Assert.False(lib.CanAsk);
            await lib.Remove(lib.Packs[0]);Assert.Empty(lib.Packs);Assert.True(File.Exists(file));
            await lib.Undo();Assert.Single(lib.Packs);
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
    [Theory]
    [InlineData("Bad/../../aaa")]
    [InlineData("Torch")]
    [InlineData("x/<a>")]
    public void BadIdsRejected(string id){
        var p=Example();p.Items[0]=p.Items[0] with{Id=id};
        Assert.Throws<InvalidDataException>(()=>CommunityReader.Validate(p));
    }
    [Fact]
    public void WrongFileKindsAndSecretsAreRejectedWithoutEcho(){
        foreach(string json in new[]{"""{"api_key":"private1234"}""","""{"Entry":"a"}""","""{"Entries":{}}"""}){
            var error=Assert.Throws<InvalidDataException>(()=>CommunityReader.Decode(Encoding.UTF8.GetBytes(json),false));
            Assert.DoesNotContain("private1234",error.Message);
        }
        var p=Example();p.Items[0]=p.Items[0] with {Text="sk-privatesecret1234"};
        Assert.Throws<InvalidDataException>(()=>CommunityReader.Validate(p));
    }
    [Fact]
    public void NoGenericHtmlOrExecutableCode(){
        Assert.ThrowsAny<Exception>(()=>CommunityReader.Decode("<script>window.ATLAS_ALLITEMS=fn()</script>"u8,true));
    }
    [Fact]
    public async Task LocalFixtureWhenProvided(){
        var path=Environment.GetEnvironmentVariable("TIGW_ATLAS_FIXTURE");
        if(string.IsNullOrEmpty(path))return;
        var lib=new CommunityLibrary(Path.GetTempPath(),new());
        var pack=await lib.Preview(path);
        Assert.Equal(15483,pack.Rows.Count);
        Assert.Equal(1366,pack.Checks.Count);
        Assert.Equal("FargoSoulsCN2/GodEnchantment",pack.Search("僭越之魂").OrderBy(x=>x.Rank).First().Entry.Id);
        Assert.Contains(pack.Rows["FargowiltasSouls/EternitySoul"].Recipes!,r=>r.Materials.Any(m=>m.Count==30));
    }
    [Fact]
    public void APlainGuideIsPreviewedOnlyForItsItem(){
        FieldNotePack Read(string text)=>ImportHints.Guide(text,"item:8","火把",_=>true,x=>x=="item:1"?"铁镐":null);
        Assert.Equal("记得照明",Read(" 记得照明 ").Text);
        var other=JsonSerializer.Serialize(new FieldNotePack(1,"item:1","not trusted","hello",[]));
        var rejected=Assert.Throws<InvalidDataException>(()=>Read(other));
        Assert.Contains("铁镐",rejected.Message);
        Assert.Throws<InvalidDataException>(()=>Read(JsonSerializer.Serialize(new FieldNotePack(1,"item:8","火把","",[]))));
        Assert.Throws<InvalidDataException>(()=>Read(new string('A',1501)));
    }
    [Theory]
    [InlineData("sk-myfakekeyprivate1123456")]
    [InlineData("OPENAI_API_KEY=do-not-echo")]
    [InlineData("Bearer abcabc")]
    [InlineData("{\"apiKey\":\"oops\"}")]
    [InlineData("<html>do not evaluate</html>")]
    [InlineData("{\"Mod\":\"Mine\",\"Entries\":{}}")]
    public void WrongPastesDoNotLeakIntoGuideOrError(string clip){
        var e=Assert.Throws<InvalidDataException>(()=>ImportHints.Guide(clip,"entry","item",_=>true,_=>null));
        Assert.DoesNotContain(clip,e.Message);
    }
    [Fact]
    public void CommunityToolsRequireAReadOnlyTurn(){
        Assert.DoesNotContain(AgentToolCatalog.Offered(new(),true),x=>x.Name=="search_knowledge");
        var tools=AgentToolCatalog.Offered(new(){CommunityQuery=true},true).ToArray();
        Assert.Contains(tools,x=>x.Name=="search_knowledge");Assert.DoesNotContain(tools,x=>x.Name=="search_web");
        Assert.All(tools,x=>Assert.True(AgentToolCatalog.IsRead(x.Name)));
    }
}
