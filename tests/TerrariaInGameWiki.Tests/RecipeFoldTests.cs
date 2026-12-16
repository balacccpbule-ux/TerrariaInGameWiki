using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Fact] public void OrdinaryGeneratedTreeCanFoldAndExpandWithoutDuplicatingIngredients()
    {
        var root=planner.GenerateRecipeTree(1)[0];
        var board=planner.CurrentBoard;
        Assert.True(planner.IsRecipeTreeExpanded(root.Id));
        Assert.False(planner.ToggleNodeRecipeTree(root.Id).Expanded);
        Assert.Single(PlannerService.VisibleBoard(planner.CurrentBoard).Nodes);
        Assert.True(planner.ToggleNodeRecipeTree(root.Id).Expanded);
        Assert.Equal(board.Nodes.Select(n=>n.Id),planner.CurrentBoard.Nodes.Select(n=>n.Id));
        Assert.Equal(board.Edges,planner.CurrentBoard.Edges);
    }

    [Fact] public void AutomaticFoldsReopenWhenSuppliesDisappearAndForgetTemporaryExceptions()
    {
        var root=planner.GenerateRecipeTree(1)[0];
        var board=planner.CurrentBoard;
        var state=new PlannerFolds();
        bool Supplied(PlannerNode n)=>n.Id==root.Id;
        var initial=state.Project(board,Supplied);
        Assert.Single(initial.Nodes);
        Assert.Same(initial,state.Project(board,Supplied));
        Assert.True(state.IsFolded(root.Id));
        state.Show(root.Id,true);
        Assert.Equal(board.Nodes.Count,state.Project(board,Supplied).Nodes.Count);
        Assert.Equal(board.Nodes.Count,state.Project(planner.CurrentBoard,Supplied).Nodes.Count);
        Assert.False(state.IsFolded(root.Id));
        Assert.Equal(board.Nodes.Count,state.Project(board,_=>false).Nodes.Count);
        Assert.Single(state.Project(board,Supplied).Nodes);
        Assert.False(root.RecipeCollapsed);
    }

    [Fact] public void SharedInputsStayAvailableAndManualFoldsSurviveAnAutomaticFold()
    {
        var nodes=planner.GenerateRecipeTree(1);
        var root=nodes[0];var branch=nodes.Single(n=>n.ItemId==2);
        var other=planner.AddNode("另一个目标",100,200);
        var share=planner.AddEdge(branch.Id,other.Id)!;
        planner.ToggleNodeRecipeTree(branch.Id);
        var board=planner.CurrentBoard;
        var state=new PlannerFolds();
        var folded=state.Project(board,n=>n.Id==root.Id);
        Assert.Contains(share,folded.Edges);
        Assert.Contains(folded.Nodes,n=>n.Id==branch.Id);
        Assert.DoesNotContain(folded.Nodes,n=>n.ItemId==4);
        state.Show(root.Id,true);
        var expanded=state.Project(board,n=>n.Id==root.Id);
        Assert.Contains(expanded.Nodes,n=>n.ItemId==3);
        Assert.DoesNotContain(expanded.Nodes,n=>n.ItemId==4);
        Assert.True(state.IsFolded(branch.Id));
    }

    [Fact] public void CompletionFoldsInTheViewWithoutChangingTheSavedProgress()
    {
        var root=planner.GenerateRecipeTree(1)[0];
        planner.SetNodeStatusWithCascade(root.Id,PlannerNodeStatus.Done);
        var state=new PlannerFolds();
        Assert.Single(state.Project(planner.CurrentBoard,_=>false).Nodes);
        state.Show(root.Id,true);
        Assert.True(state.Project(planner.CurrentBoard,_=>false).Nodes.Count>1);
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal(PlannerNodeStatus.Done,n.Status));
        planner.SetNodeStatusWithCascade(root.Id,PlannerNodeStatus.Pending);
        Assert.Equal(planner.CurrentBoard.Nodes.Count,state.Project(planner.CurrentBoard,_=>false).Nodes.Count);
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal(PlannerNodeStatus.Pending,n.Status));
    }

    [Fact] public void CollapseRetainsEditsAnnotationsAndManualConnectionsAcrossReload()
    {
        var key=RecipeRoute.Key(repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom[1]);
        var nodes=planner.GenerateSelectedRecipeTree(1,key);
        var label=planner.AddNode("手写提示",30,40);
        var edge=planner.AddStyledEdge(label.Id,nodes[0].Id,PlannerEdgeStyle.Plain)!;
        planner.UpdateNode(nodes[1].Id,note:"留给下一次合成");
        var text=planner.AddText("备注",4,7,nodes[1].Id);
        Assert.False(planner.ToggleNodeRecipeTree(nodes[0].Id).Expanded);
        Assert.Equal(3,planner.CurrentBoard.Nodes.Count);
        Assert.Contains(edge,planner.CurrentBoard.Edges);
        var visible=PlannerService.VisibleBoard(planner.CurrentBoard);
        Assert.Equal(2,visible.Nodes.Count);
        Assert.Equal(edge,Assert.Single(visible.Edges));
        Assert.Empty(visible.Texts);
        planner.SelectWorld("world-A");
        Assert.False(planner.IsRecipeTreeExpanded(nodes[0].Id));
        Assert.True(planner.ToggleNodeRecipeTree(nodes[0].Id).Expanded);
        Assert.Equal("留给下一次合成",planner.CurrentBoard.Nodes.Single(n=>n.Id==nodes[1].Id).Note);
        Assert.Equal(text,Assert.Single(planner.CurrentBoard.Texts));
        Assert.Equal(3,planner.CurrentBoard.Nodes.Count);
    }

    [Fact] public void SharedMaterialSurvivesFoldingAndUndoRestoresAllLinks()
    {
        string key=RecipeRoute.Key(repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom[1]);
        var nodes=planner.GenerateSelectedRecipeTree(1,key);
        var other=planner.AddNode("另一个目标",500,120);
        var shared=planner.AddEdge(nodes[1].Id,other.Id)!;
        planner.ToggleNodeRecipeTree(nodes[0].Id);
        var visible=PlannerService.VisibleBoard(planner.CurrentBoard);
        Assert.Equal(3,visible.Nodes.Count);Assert.Equal(shared,Assert.Single(visible.Edges));
        Assert.True(planner.Undo());Assert.Equal(2,PlannerService.VisibleBoard(planner.CurrentBoard).Edges.Count);
    }

    [Fact] public void MissingSelectedRecipeNeverSubstitutesTheFirstRegisteredRoute()
    {
        var item=repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!;
        var nodes=planner.GenerateSelectedRecipeTree(1,RecipeRoute.Key(item.CraftedFrom[1]));
        planner.RemoveNode(nodes[1].Id);item.CraftedFrom.RemoveAt(1);
        Assert.Equal(0,planner.ToggleNodeRecipeTree(nodes[0].Id).ChangedCount);
        Assert.Single(planner.CurrentBoard.Nodes);
    }
}
