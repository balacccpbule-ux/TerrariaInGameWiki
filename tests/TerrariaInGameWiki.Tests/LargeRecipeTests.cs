using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public async Task DeepRoutePreservesAllSlotsOldSignaturesAndUndo()
    {
        var entries=Enumerable.Range(1,12).Select(i=>i==12?Item(i,"leaf"):
            Item(i,"tier"+i,null,Recipe(i,1,(i+1,1),(i+1,1)))).ToArray();
        var db=new WikiRepository(entries);
        var route=entries[0].RuntimeData!.Item!.CraftedFrom.Single();
        var full=new RecipeTree(db,entries[0],route,1);
        Assert.Equal(4095,full.Nodes.Count);
        Assert.Equal(11,full.Nodes[^1].Depth);
        Assert.False(full.Limited);
        var old=new RecipeTree(db,entries[0],route,1,legacy:true);
        Assert.True(old.Limited);
        Assert.InRange(old.Nodes.Count,1,256);
        Assert.NotEqual(full.Signature,old.Signature);
        var inv=new Dictionary<int,int>{{2,1}};
        Assert.NotNull(RecipeTree.Progress(db,old.Requirement(1),inv));
        Assert.NotNull(RecipeTree.Progress(db,full.Requirement(4094),inv));
        var service=new PlannerService(root,db,todos);
        service.SelectWorld("large");
        using var job=service.BeginRecipeBuild(1,RecipeRoute.Key(route),signature:full.Signature);
        await job.Work;
        Assert.Empty(service.CurrentBoard.Nodes);
        var added=service.FinishRecipeBuild(job);
        Assert.Equal(4095,added.Count);
        Assert.Equal(4094,service.CurrentBoard.Edges.Count);
        Assert.Equal(4095,added.Select(n=>n.Id).Distinct().Count());
        Assert.True(service.Undo());
        Assert.Empty(service.CurrentBoard.Nodes);
        Assert.True(service.Redo());
        service.SelectWorld("large");
        Assert.Equal(4095,service.CurrentBoard.Nodes.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreparedBuildCannotReplaceChangedBoard(bool swap)
    {
        using var job=planner.BeginRecipeBuild(1,RecipeRoute.Key(GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom.First()));
        await job.Work;
        if(swap)planner.SelectWorld("second");
        else planner.AddNode("preserve",0,0);
        Assert.Throws<InvalidOperationException>(()=>planner.FinishRecipeBuild(job));
        if(swap)Assert.Empty(planner.CurrentBoard.Nodes);
        else Assert.Equal("preserve",Assert.Single(planner.CurrentBoard.Nodes).Title);
        Assert.Empty(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ClosingCompletedBuildLeavesNoBoardOrTempFile()
    {
        using var job=planner.BeginRecipeBuild(1,RecipeRoute.Key(GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom.First()));
        await job.Work;
        job.Dispose();
        Assert.Throws<InvalidOperationException>(()=>planner.FinishRecipeBuild(job));
        Assert.Empty(planner.CurrentBoard.Nodes);
        Assert.Empty(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories));
    }

    [Fact]
    public void AllModeShowsSuppliedBranchesWhileSmartAllowsSingleReveals()
    {
        var b=new PlannerBoard { Nodes=new[]{"a","b","c"}.Select(s=>new PlannerNode{Id=s,Title=s,ItemId=1}).ToList(),
            Edges=[new("1","b","a","原料"),new("2","c","b","原料")] };
        var folds=new PlannerFolds();
        bool Owned(PlannerNode n)=>n.Id=="b";
        Assert.Equal(2,folds.Project(b,Owned).Nodes.Count);
        Assert.Equal(3,folds.Project(b,Owned,false).Nodes.Count);
        Assert.Equal(2,folds.Project(b,Owned).Nodes.Count);
        folds.Show("b",true);
        Assert.Equal(3,folds.Project(b,Owned).Nodes.Count);
        folds.Show("b",false);
        Assert.Equal(2,folds.Project(b,Owned).Nodes.Count);
        Assert.Equal(3,folds.Project(b,_=>false).Nodes.Count);
    }

    [Fact]
    public async Task DroppedTreeMatchesCursorAndAllocatesSharedStock()
    {
        var route=GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom.First();
        var inv=new Dictionary<int,int>{{2,2}};
        using var job=planner.BeginRecipeBuild(1,RecipeRoute.Key(route),inventory:inv,position:(120,175));
        await job.Work;
        var nodes=planner.FinishRecipeBuild(job);
        Assert.Equal((120f,175f),(nodes[0].X,nodes[0].Y));
        Assert.Equal(2,nodes.Where(n=>n.ItemId==2)
            .Sum(n=>RecipeTree.Progress(repo,n.MaterialRequirement!,inv)!.Owned));
    }

    [Fact]
    public async Task CameraWritesCannotUndoAnotherEdit()
    {
        var actions=new List<Action>();
        var errors=new List<string>();
        var task=planner.SaveLargeViewport(11,12,.035f,actions.Add,errors.Add);
        await planner.SaveLargeViewport(21,22,.031f,actions.Add,errors.Add);
        await task;
        foreach(var apply in actions)apply();
        Assert.Equal(.031f,planner.CurrentBoard.Zoom);
        actions.Clear();
        await planner.SaveLargeViewport(99,0,1,actions.Add,errors.Add);
        planner.AddNode("edit",1,1);
        Assert.Single(actions)();
        planner.SelectWorld("world-A");
        Assert.Equal("edit",Assert.Single(planner.CurrentBoard.Nodes).Title);
        Assert.Equal(.031f,planner.CurrentBoard.Zoom);
        Assert.Empty(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories));
        Assert.Empty(errors);
    }

    [Fact]
    public async Task ExpandSingleLeafPreservesRootAndUndo()
    {
        var rootCard=planner.AddNode("目标",200,300,itemId:1);
        using var job=planner.BeginRecipeBuild(0,"",anchor:rootCard.Id);
        await job.Work;
        var added=planner.FinishRecipeBuild(job);
        var board=planner.CurrentBoard;
        Assert.NotEmpty(added);
        Assert.Equal(added.Count+1,board.Nodes.Count);
        Assert.Equal(added.Count,board.Edges.Count);
        Assert.DoesNotContain(added,n=>n.Id==rootCard.Id);
        Assert.True(planner.Undo());
        Assert.Equal(rootCard.Id,Assert.Single(planner.CurrentBoard.Nodes).Id);
    }

    [Fact]
    public void CancelledScanStopsBeforeTraversal()
    {
        var item=GoalEntities.Item(repo,1);
        Assert.Throws<OperationCanceledException>(()=>new RecipeTree(repo,item,item.RuntimeData!.Item!.CraftedFrom.First(),1,
            cancel:new CancellationToken(true)));
    }
}
