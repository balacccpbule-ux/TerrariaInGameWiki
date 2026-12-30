using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private (PlannerService Board,WikiRepository Repo,Func<int,string> Key) MultiTree()
    {
        var db=new WikiRepository([
            Item(10,"Blade",null,Recipe(10,1,(11,1),(12,2)),Recipe(10,1,(13,4),(12,1),(13,2))),
            Item(11,"Edge",null,Recipe(11,1,(12,2),(13,1))),
            Item(12,"Soul"),Item(13,"Ore"),
            Item(14,"Charm",null,Recipe(14,1,(12,2),(13,2))),
            Item(15,"Crown",null,Recipe(15,1,(10,1),(14,1)))]);
        var board=new PlannerService(root,db,todos);
        board.SelectWorld("forest");
        return (board,db,id=>RecipeRoute.Key(GoalEntities.Item(db,id).RuntimeData!.Item!.CraftedFrom[0]));
    }

    [Fact] public async Task SameOrNestedGoalIsNavigationOnlyAndDoesNotPolluteUndo()
    {
        var (p,db,key)=MultiTree();
        var edge=p.GenerateSelectedRecipeTree(11,key(11))[0];
        p.UpdateNode(edge.Id,note:"keep");
        p.MoveNode(edge.Id,777,123);
        p.AddText("memo",4,8,edge.Id);
        var old=p.CurrentBoard;
        var blade=p.GenerateSelectedRecipeTree(10,key(10))[0];
        var merged=p.CurrentBoard;
        var reused=merged.Nodes.Single(n=>n.ItemId==11);
        Assert.Equal(edge.Id,reused.Id);
        Assert.Equal((777f,123f,"keep"),(reused.X,reused.Y,reused.Note));
        Assert.Equal(old.Texts,merged.Texts);
        Assert.Equal(5,merged.Nodes.Count);
        Assert.Equal(4,merged.Edges.Count);
        Assert.All(merged.Nodes.Where(n=>n!=blade),n=>Assert.Equal("item:10",n.MaterialRequirement?.Position?.Root));
        int rev=p.Revision;
        using var job=p.BeginRecipeBuild(10,key(10));
        var result=await job.Work;
        Assert.Null(result.File);
        Assert.Equal(blade.Id,Assert.Single(p.FinishRecipeBuild(job)).Id);
        Assert.True(job.Located);
        Assert.Equal(edge.Id,Assert.Single(p.GenerateSelectedRecipeTree(11,key(11))).Id);
        Assert.Equal(rev,p.Revision);
        Assert.True(p.Undo());
        Assert.Equal(old.Nodes,p.CurrentBoard.Nodes);
        Assert.True(p.Redo());
        p.SelectWorld("forest");
        Assert.Equal(merged.Nodes,p.CurrentBoard.Nodes);
        Assert.Empty(todos.GetTasks());
        using var stale=p.BeginRecipeBuild(10,key(10),signature:"out-of-date");
        await Assert.ThrowsAsync<InvalidOperationException>(async ()=>await stale.Work);
    }

    [Fact] public void SeparateGoalsEstimateIndependentlyButEachTreeCanOnlySpendStockOnce()
    {
        var (p,db,key)=MultiTree();
        p.GenerateSelectedRecipeTree(11,key(11));
        var blade=p.GenerateSelectedRecipeTree(10,key(10))[0];
        var charm=p.GenerateSelectedRecipeTree(14,key(14))[0];
        var board=p.CurrentBoard;
        var forest=new PlannerForest(board);
        var stock=new Dictionary<int,int>{{12,2}};
        int Credit(PlannerNode n)=>n.MaterialRequirement is {} part?RecipeTree.Progress(db,part,stock)!.Owned:stock.GetValueOrDefault(n.ItemId??0);
        bool Ready(PlannerNode n)=>Credit(n)>=n.Count;
        Assert.Equal((1,2),forest.Progress(blade.Id,Ready));
        Assert.Equal((1,2),forest.Progress(charm.Id,Ready));
        var same=board.Nodes.Where(n=>n.ItemId==12).ToList();
        Assert.Equal(3,same.Count);
        Assert.Equal(2,same.Where(n=>forest.Scope(n)==blade.Id).Sum(Credit));
        Assert.Equal(2,same.Where(n=>forest.Scope(n)==charm.Id).Sum(Credit));
        Assert.NotEqual(same[0].Id,same[2].Id);
        var direct=new PlannerFirstLevel();
        var projection=direct.Project(board,2,db);
        Assert.True(direct.Compact);
        Assert.Equal(6,projection.Nodes.Count);
        Assert.Equal(6,projection.Nodes.Select(n=>(n.X,n.Y)).Distinct().Count());
        Assert.Equal(board.Nodes,p.CurrentBoard.Nodes);
        var filtered=PlannerBranches.Missing(board,Ready);
        Assert.Single(filtered.Nodes,n=>n.ItemId==12);
        Assert.Equal((1,2),forest.Progress(blade.Id,Ready));
        Assert.Equal((1,2),forest.Progress(charm.Id,Ready));
        var combined=p.GenerateSelectedRecipeTree(15,key(15));
        Assert.Equal(9,p.CurrentBoard.Nodes.Count);
        Assert.Equal(8,p.CurrentBoard.Edges.Count);
        Assert.Single(new PlannerForest(p.CurrentBoard).Goals);
        Assert.Equal(2,combined.Where(n=>n.ItemId==12).Sum(Credit));
    }

    [Fact] public void ManualReservationsAreAlsoLocalAndStationsAreNotIngredients()
    {
        PlannerNode N(string id)=>new(){Id=id,Title=id,Count=2,ItemId=12};
        var source=new PlannerBoard{Nodes=[N("a"),N("b"),N("x"),N("y"),N("z"),N("station")],
            Edges=[new("1","x","a","原料"),new("2","y","a","原料"),new("3","z","b","原料"),new("4","station","a","工作站")]};
        var forest=new PlannerForest(source);
        var stock=new PlannerReservations(forest);
        bool Ready(PlannerNode n)=>stock.Credit(n,2)>=n.Count;
        Assert.Equal((1,2),forest.Progress("a",Ready));
        Assert.Equal((1,1),forest.Progress("b",Ready));
    }

    [Fact] public void DifferentRecipesQuantitiesBoardsAndIndependentBranchesDoNotCoalesce()
    {
        var (p,db,key)=MultiTree();
        var first=p.GenerateSelectedRecipeTree(10,key(10))[0];
        string alt=RecipeRoute.Key(GoalEntities.Item(db,10).RuntimeData!.Item!.CraftedFrom[1]);
        Assert.NotEqual(first.Id,p.GenerateSelectedRecipeTree(10,alt)[0].Id);
        Assert.NotEqual(first.Id,p.GenerateSelectedRecipeTree(10,key(10),2)[0].Id);
        Assert.Equal(3,new PlannerForest(p.CurrentBoard).Goals.Count);
        p.CreateBoard("side");
        Assert.NotEqual(first.Id,p.GenerateSelectedRecipeTree(10,key(10))[0].Id);
        Assert.Single(new PlannerForest(p.CurrentBoard).Goals);
    }

    [Fact] public void ExpandingAPreExistingCardAlsoReusesTheIndependentIngredient()
    {
        var (p,_,key)=MultiTree();
        var edge=p.GenerateSelectedRecipeTree(11,key(11))[0];
        var anchor=p.AddNode("Blade",2000,50,itemId:10);
        var result=p.ToggleNodeRecipeTree(anchor.Id);
        Assert.True(result.Expanded);
        Assert.Equal(1,result.ChangedCount);
        Assert.Contains(p.CurrentBoard.Edges,e=>e.FromNodeId==edge.Id && e.ToNodeId==anchor.Id);
        Assert.Equal(5,p.CurrentBoard.Nodes.Count);
    }

    [Fact] public void DifferentSubrecipeIsASeparateGoalAndItsSlotsAreNeverRewritten()
    {
        var (p,db,key)=MultiTree();
        var alt=RecipeRoute.Key(GoalEntities.Item(db,10).RuntimeData!.Item!.CraftedFrom[1]);
        var original=p.GenerateSelectedRecipeTree(10,alt);
        p.GenerateSelectedRecipeTree(15,key(15));
        var board=p.CurrentBoard;
        Assert.Equal(2,new PlannerForest(board).Goals.Count);
        Assert.Equal(original,board.Nodes.Take(original.Count));
        Assert.Equal(2,board.Nodes.Count(n=>n.ItemId==10));
    }

    [Fact] public void LocatingNestedCardDoesNotPermanentlyReopenManualOrAutomaticFolds()
    {
        var (p,_,key)=MultiTree();
        var blade=p.GenerateSelectedRecipeTree(10,key(10))[0];
        p.ToggleNodeRecipeTree(blade.Id);
        var board=p.CurrentBoard;
        int revision=p.Revision;
        var state=new PlannerFolds();
        Assert.Single(state.Project(board,n=>true).Nodes);
        var edge=Assert.Single(p.GenerateSelectedRecipeTree(11,key(11)));
        state.RevealPath(new PlannerForest(board),edge.Id);
        var view=state.Project(board,n=>true);
        Assert.Contains(view.Nodes,n=>n.Id==edge.Id);
        Assert.True(state.IsFolded(edge.Id));
        state.Show(blade.Id,false);
        Assert.Single(state.Project(board,n=>true).Nodes);
        Assert.True(p.CurrentBoard.Nodes.Single(n=>n.Id==blade.Id).RecipeCollapsed);
        Assert.Equal(revision,p.Revision);
    }

    [Fact] public void BoundedAgentTreesCanAlsoReuseAnIngredientWithoutSlotMetadata()
    {
        var (p,_,_)=MultiTree();
        var old=p.GenerateRecipeTree(11)[0];
        var blade=p.GenerateRecipeTree(10)[0];
        Assert.Equal(5,p.CurrentBoard.Nodes.Count);
        Assert.Contains(p.CurrentBoard.Edges,e=>e.FromNodeId==old.Id && e.ToNodeId==blade.Id);
        Assert.Equal(old.Id,Assert.Single(p.GenerateRecipeTree(11)).Id);
    }
}
