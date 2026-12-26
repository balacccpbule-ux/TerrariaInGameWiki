using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void PendingStockDistinguishesUnseenChestsFromZeroWithoutTakingCreditAwayFromTheBag()
    {
        var task=todos.AddItemTask(1,3,true);
        var sub=task.SubTasks[0];
        var bag=new Dictionary<int,int>{{2,2}};
        var pending=KnownMaterialCounts.DuringScan(bag);
        todos.RouteInventory=()=>pending;
        bag[2]=999;
        var step=todos.EvaluateSubTaskProgress(sub);
        Assert.Equal(2,step.OwnedCount);
        Assert.Equal(ChestCoverage.Scanning,step.Coverage);
        Assert.False(step.IsReady);
        Assert.NotNull(step.UnconfirmedLabel);
        Assert.Contains(KnownMaterialCounts.DisplayLabel(ChestCoverage.Scanning),step.UnconfirmedLabel);
        Assert.NotEqual(KnownMaterialCounts.DisplayLabel(ChestCoverage.Unobserved),
            KnownMaterialCounts.DisplayLabel(ChestCoverage.Scanning));
        Assert.Null(pending.Breakdown);
        todos.RouteInventory=()=>KnownMaterialCounts.DuringScan(bag);
        var enough=todos.EvaluateSubTaskProgress(sub);
        Assert.True(enough.IsReady);
        Assert.Null(enough.UnconfirmedLabel);
        todos.RouteInventory=()=>new Dictionary<int,int>{{2,3}};
        var final=todos.EvaluateSubTaskProgress(sub);
        Assert.Equal(ChestCoverage.Complete,final.Coverage);
        Assert.Null(final.UnconfirmedLabel);
        Assert.False(final.IsReady);
    }

    [Fact]
    public void PlainMaterialUsesTheWorkshopButOrdinaryGoalTracksPersonalStock()
    {
        var task=todos.AddItemTask(1,3,true);
        var sub=task.SubTasks[0];
        Assert.Null(sub.MaterialRequirement);
        var work=new WorkstationStorage("",[],1,new Dictionary<int,ChestMaterial>{{2,new(2,"部件",4)}})
        {
            PersonalAtCapture=new Dictionary<int,int>{{2,2}},
            Backpack=new Dictionary<int,int>{{2,2}},
            ModStock=new Dictionary<string,Dictionary<int,int>>{{"MagicStorage",new(){{2,4}}}}
        };
        slots.Add((2,2));
        var stock=new KnownMaterialCounts(new(){{1,3},{2,6}},ChestCoverage.Complete){Breakdown=work};
        todos.RouteInventory=()=>stock;
        Assert.False(todos.EvaluateProgress(task).IsReady);
        var ready=todos.EvaluateSubTaskProgress(sub);
        Assert.True(ready.IsReady);
        Assert.Equal(6,ready.OwnedCount);
        Assert.Contains("×4",ready.Sources);
        Assert.Contains("×2",ready.Sources);
        var partial=work with {Scope=ChestCoverage.OpenOnly};
        todos.RouteInventory=()=>new KnownMaterialCounts(new(){{2,4}},ChestCoverage.OpenOnly){Breakdown=partial};
        var incomplete=todos.EvaluateSubTaskProgress(sub);
        Assert.NotNull(incomplete.UnconfirmedLabel);
        Assert.DoesNotContain("未核实",incomplete.Sources);
        Assert.DoesNotContain("unverified",incomplete.Sources);
        Assert.False(task.IsCompleted);
        todos.RouteInventory=()=>new KnownMaterialCounts(new(){{2,2}},ChestCoverage.OpenOnly);
        var now=todos.EvaluateSubTaskProgress(sub);
        Assert.False(now.IsReady);
        Assert.Equal(2,now.OwnedCount);
        Assert.Equal(ChestCoverage.OpenOnly,now.Coverage);
        Assert.NotNull(now.UnconfirmedLabel);
        Assert.Null(todos.EvaluateProgress(new TodoTask{Title="回家",Kind=TodoTaskKind.Custom}).UnconfirmedLabel);
    }

    [Fact]
    public void CombinedStockDoesNotTrustStaleModIdsOrCountTheBagTwice()
    {
        var moved=new InventorySnapshotProvider(()=>new[]{(101,1),(100,50)},name=>name=="Example/Ingot"?101:null);
        var service=new TodoService(root,repo,moved,advisor);
        service.SelectWorld("world-B");
        service.RouteInventory=()=>new Dictionary<int,int>{{100,99},{101,4}};
        var task=new TodoSubTask{TargetItemId=100,TargetModItemFullName="Example/Ingot",Title="mod ingot",
            RequiredCount=5,Kind=TodoTaskKind.GatherItem};
        var found=service.EvaluateSubTaskProgress(task);
        Assert.Equal(4,found.OwnedCount);
        Assert.False(found.IsReady);
        Assert.Equal(0,service.EvaluateSubTaskProgress(task with { TargetModItemFullName="Missing/Item" }).OwnedCount);
    }
}
