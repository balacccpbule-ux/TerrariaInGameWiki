using Xunit;
namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public async Task CapturedChestsAndPersonalQuantitiesComeFromTheSameWorldUpdate()
    {
        using var ai=Assistant((_,_)=>throw new Exception());
        slots.Add((4,12)); // Five of the ten units in the captured chest have since moved to the player.
        ai.Agent.GetWorkstationStorage=()=>new WorkstationStorage("本地",[],1,new Dictionary<int,ChestMaterial>{{4,new(4,"矿石",10)}})
            {PersonalAtCapture=new Dictionary<int,int>{{4,7}}};
        var w=Workspace(ai);await w.CaptureWorkshopInputs(default);
        Assert.Equal(17L,w.CountForClaim(repo.GetById("item:4")!,false,false)!.Value.Count);
    }

    [Fact]
    public void ASharedBatchOutputIsAllocatedOnceAndDoesNotBecomeOwnedInventory()
    {
        var entries=new WikiRepository([Item(10,"成品",null,Recipe(10,1,(11,1),(12,1))),
            Item(11,"左件",null,Recipe(11,1,(13,1))),Item(12,"右件",null,Recipe(12,1,(13,1))),
            Item(13,"中间物",null,Recipe(13,2,(14,3))),Item(14,"矿石")]);
        var root=entries.GetById("item:10")!;
        var tree=new RecipeTree(entries,root,root.RuntimeData!.Item!.CraftedFrom[0],1);
        var states=tree.Allocate(new Dictionary<int,int>{{14,3}});
        var pairs=tree.Nodes.Select((n,i)=>(n,s:states[i])).ToArray();
        Assert.Equal(new[]{1,0},pairs.Where(p=>p.n.Item.Id=="item:13").Select(p=>p.s.Crafts));
        Assert.Equal(new[]{0,1},pairs.Where(p=>p.n.Item.Id=="item:13").Select(p=>p.s.FromPlanned));
        Assert.Equal(0,pairs.Where(p=>p.n.Item.Id=="item:13").Sum(p=>p.s.Owned));
        Assert.Equal(3,pairs.Where(p=>p.n.Item.Id=="item:14").Sum(p=>p.s.Needed));
    }

    [Fact]
    public void OneStockIsSharedAcrossSiblingRecipesAndOwnedIntermediatesReleaseTheirInputs()
    {
        var entries=new WikiRepository([Item(10,"成品",null,Recipe(10,1,(11,1),(12,1))),
            Item(11,"左件",null,Recipe(11,1,(13,3))),Item(12,"右件",null,Recipe(12,1,(13,4))),Item(13,"矿石")]);
        var service=new TodoService(root,entries,inventory,advisor);
        var board=new PlannerService(root,entries,service);
        service.SelectWorld("bill");board.SelectWorld("bill");
        IReadOnlyDictionary<int,int> stock=new Dictionary<int,int>{{13,5}};
        service.RouteInventory=()=>stock;
        string key=RecipeRoute.Key(entries.GetById("item:10")!.RuntimeData!.Item!.CraftedFrom[0]);
        var task=service.AddSelectedRecipeTask(10,key);
        var children=task.SubTasks.Where(s=>s.TargetItemId==13).ToArray();
        Assert.Equal(2,children.Length);
        Assert.Equal(new[]{3,2},children.Select(s=>service.EvaluateSubTaskProgress(s).OwnedCount));
        var tree=board.GenerateSelectedRecipeTree(10,key);
        var needs=tree.Where(n=>n.ItemId==13).Select(n=>n.MaterialRequirement!).ToArray();
        Assert.Equal(new int?[]{3,2},needs.Select(n=>RecipeRoute.Credit(entries,n,stock)));
        stock=new Dictionary<int,int>{{11,1},{13,5}};
        Assert.Equal(new[]{0,4},children.Select(s=>service.EvaluateSubTaskProgress(s).RequiredCount));
        Assert.Equal(new[]{0,4},children.Select(s=>service.EvaluateSubTaskProgress(s).OwnedCount));
    }
}