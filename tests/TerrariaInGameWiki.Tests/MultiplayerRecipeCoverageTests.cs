using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncedEmptyChestAndUnobservedChestHaveDistinctToolAndRecipeEvidence(bool open)
    {
        using var ai=Assistant((_,_)=>throw new Exception());
        ai.Agent.GetWorkstationStorage=()=>new WorkstationStorage("测试",[],open?1:0,new Dictionary<int,ChestMaterial>()){
            Scope=open?ChestCoverage.OpenOnly:ChestCoverage.Unobserved,PersonalAtCapture=new Dictionary<int,int>{{4,4}}};
        var workspace=Workspace(ai);await workspace.CaptureWorkshopInputs(default);
        var evidence=Do(workspace,"check_inventory_items",new{items=new[]{new{entry="矿石",count=24}}}).GetProperty("items")[0];
        var storage=evidence.GetProperty("station_chests");
        if(open)Assert.Equal(0,storage.GetInt32());else Assert.Equal(System.Text.Json.JsonValueKind.Null,storage.ValueKind);
        Assert.Equal(4,evidence.GetProperty("known_owned").GetInt32());Assert.Equal(System.Text.Json.JsonValueKind.Null,evidence.GetProperty("missing").ValueKind);
        var route=new AiVerifiedRecipe("sword","key","试验剑","Terraria",1,[new("叶绿锭",24,4,[])],[],[],true){
            SyncedChestCount=open?1:0,Steps=[new(0,-1,"sword","key","试验剑",1,1,[],[],[new AiStepMaterial("叶绿锭",24,4,0,0){ObservedChestStock=open?0:null}])]};
        var options=new AiRouteOptions([route],null);
        var mat=AgentJson.Of(options.ProviderFacts()).GetProperty("choices")[0].GetProperty("steps")[0].GetProperty("materials")[0];
        Assert.Equal(storage.ValueKind,mat.GetProperty("station_chests").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null,mat.GetProperty("exact_shortfall").ValueKind);
        Assert.Contains(open?"当前箱实有0、本步分配0，其他箱存未知":"箱存未知",route.RouteText());
    }
    [Fact]
    public void UnobservedChestsNeverBecomeAnExactShortageInAnAnswer()
    {
        var route=new AiVerifiedRecipe("sword","key","试验剑","Terraria",1,[new("叶绿锭",24,4,[])],[],[],true){
            Steps=[new(0,-1,"sword","key","试验剑",1,1,[],[],[new("叶绿锭",24,4,0,0)])]};
        string answer=new AiRouteOptions([route],null).Answer(route,"合成路线");
        Assert.Contains("未知",route.Summary());
        Assert.DoesNotContain("箱子0",answer);
        Assert.DoesNotContain("还缺20",answer);
        Assert.Contains("个人4",answer);
    }
}