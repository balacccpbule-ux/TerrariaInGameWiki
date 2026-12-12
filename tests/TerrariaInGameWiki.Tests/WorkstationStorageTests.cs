using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WorkshopStation Bench(int x,int y)=>new(new(x,y,2,2),18,[18]);
    private static WorkshopChest Box(int x,int y,int count)=>new(new(x,y,2,2),[new(3,"木材",count)]);

    [Fact] public void ExactHalfOpenSquareIncludesCornerAndCountsChestOnlyOnce()
    {
        var station=Bench(100,100);
        Assert.True(station.Bounds.Covers(Box(70,70,1).Bounds));
        Assert.True(station.Bounds.Covers(Box(129,129,1).Bounds));
        Assert.False(station.Bounds.Covers(Box(130,100,1).Bounds));Assert.False(station.Bounds.Covers(Box(69,100,1).Bounds));
        var stock=WorkstationStorage.Collect("单人",[station,Bench(101,100)],[Box(90,85,4),Box(90,85,4),Box(70,70,7),Box(164,100,100)]);
        Assert.Equal(2,stock.ChestCount);Assert.Equal(11,stock.Items[3].Count);
    }

    [Fact] public void RecipeGroupsShareFiniteStacksAndCanReassignFlexibleIngredients()
    {
        Ingredient[] requirements=[new(1,4,[2]),new(1,4,[])];
        Assert.False(RecipeMaterials.Covers(requirements,new Dictionary<int,int>{{1,4},{2,3}}));
        Assert.True(RecipeMaterials.Covers(requirements,new Dictionary<int,int>{{1,4},{2,4}}));
        Assert.False(RecipeMaterials.Covers([new(1,3,[]),new(1,3,[])],new Dictionary<int,int>{{1,4}}));
    }

    [Fact] public async Task CraftQuestionAutomaticallyGetsChestMaterialsRecipeAndAccurateDeficit()
    {
        var shared=Recipe(4,1,(3,9)) with {Index=29,Stations=[18],Conditions=["雨天"]};
        var wrongBench=shared with {Index=30,ResultId=2,Stations=[17]};
        var wood=Item(3,"木材");
        wood=wood with {RuntimeData=new(Item:wood.RuntimeData!.Item! with {UsedIn=[shared,wrongBench]})};
        var dictionary=new WikiRepository([wood,Item(4,"营地工具"),Item(2,"错误工作站物品")]);
        int reads=0,rounds=0;slots.Add((3,3));
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var body=doc.RootElement;
            if(++rounds==1)
            {
                string context=body.GetProperty("messages").EnumerateArray().Select(m=>m.GetProperty("content").GetString())
                    .Single(s=>s?.StartsWith("本轮游戏实测的工作区")==true)!;
                using var parsed=JsonDocument.Parse(context[(context.IndexOf('\n')+1)..]);var report=parsed.RootElement;
                var candidate=Assert.Single(report.GetProperty("material_ready_recipes").EnumerateArray());
                Assert.Equal("营地工具",candidate.GetProperty("result").GetProperty("title").GetString());
                Assert.Equal("雨天",candidate.GetProperty("conditions")[0].GetString());
                Assert.Equal(7,report.GetProperty("materials").GetProperty("items")[0].GetProperty("chest_count").GetInt32());
                return Calls(("q","check_inventory_items",new {items=new[]{new {entry="item:3",count=12}}}));
            }
            var inventory=Output(body,"q").GetProperty("items")[0];
            Assert.Equal(3,inventory.GetProperty("personal").GetInt32());Assert.Equal(7,inventory.GetProperty("station_chests").GetInt32());
            Assert.Equal(10,inventory.GetProperty("owned").GetInt32());Assert.Equal(2,inventory.GetProperty("missing").GetInt32());
            return Reply("工作台附近有足够木材，雨天可制作。");
        },dictionary);
        ai.Agent.GetWorkstationStorage=()=>{reads++;return WorkstationStorage.Collect("单人",[Bench(10,10)],[Box(20,20,7)]);};
        var turn=await ai.ChatAsync(Settings,"用箱子里的材料可以做什么？",AiChatMode.FullK);
        Assert.True(turn.Success,turn.ErrorMessage);Assert.Equal(1,reads);Assert.Equal(2,rounds);Assert.Null(turn.Agent!.Undo);
        Assert.Empty(todos.GetTasks());
    }

    [Fact] public async Task EndpointWithoutToolSupportStillReceivesMeasuredStorage()
    {
        int n=0,reads=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var data=doc.RootElement;Assert.Contains(data.GetProperty("messages").EnumerateArray(),m=>m.GetProperty("content").GetString()!.Contains("本轮游戏实测的工作区材料"));
            if(++n==1)return new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest){Content=new StringContent("model does not support tools")};
            Assert.False(data.TryGetProperty("tools",out _));return Reply("箱中有木材。");});
        ai.Agent.GetWorkstationStorage=()=>{reads++;return WorkstationStorage.Collect("单人",[Bench(0,0)],[Box(7,7,2)]);};
        Assert.True((await ai.ChatAsync(Settings,"箱子里都有什么",AiChatMode.MinimalL)).Success);
        Assert.Equal(1,reads);Assert.Equal(2,n);
    }

    [Fact] public void ExactLookupAndPaginatedListShareStoryGateAndDistinctSources()
    {
        var future=Item(4956,"天顶剑");var wood=Item(3,"木材");
        using var ai=Assistant((_,_)=>throw new Exception(),new WikiRepository([wood,future]));
        ai.Agent.GetWorkstationStorage=()=>new("多人：未打开的箱子数量未知",[Bench(0,0)],1,
            new Dictionary<int,ChestMaterial>{{3,new(3,"木材",3)},{4956,new(4956,"天顶剑",1)}});
        var work=Workspace(ai,AdventureStage.PreBoss,true);
        var report=Do(work,"get_workstation_storage",new {limit=1});
        Assert.Equal(1,report.GetProperty("material_kinds").GetInt32());
        Assert.DoesNotContain("4956",report.ToString());Assert.Contains("未知",report.GetProperty("coverage").GetString());
        Assert.True(Do(work,"check_inventory_items",new {items=new[]{new {entry="item:4956"}}}).TryGetProperty("error",out _));
    }

    [Fact]
    public void StationStorageIsRegisteredAsAReadOnlyAgentTool()
    {
        using var ai=Assistant((_,_)=>throw new Exception());
        var result=Do(Workspace(ai),"get_workstation_storage",new{});
        Assert.True(result.TryGetProperty("coverage",out _),result.ToString());
        Assert.False(result.TryGetProperty("error",out _));
    }
}
