using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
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
