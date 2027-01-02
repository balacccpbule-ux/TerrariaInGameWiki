using Xunit;
namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void Planner131CraftStatusRespectsCarriedStationConditionAndQuantity()
    {
        var recipe=new WikiRecipe(3,2,1,[new(1,2,[3])],[17],["night"]);
        var bag=new Dictionary<int,int>{{3,4}};
        RouteCheck Check(bool adjacent,bool? night,bool listed=false)=>RouteCheck.Evaluate(recipe,2,bag,bag,_=>adjacent,_=>night,listed);
        Assert.Equal(BoardCraft.Ready,Check(true,true,true).BoardState);
        Assert.Equal(BoardCraft.Station,Check(false,true).BoardState);
        Assert.Equal(BoardCraft.Condition,Check(true,false).BoardState);
        Assert.Equal(BoardCraft.Unknown,Check(true,null).BoardState);
        Assert.Equal(BoardCraft.Unknown,Check(true,true).BoardState);
        bag[3]=2;
        Assert.Equal(BoardCraft.TakeOut,Check(true,true,true).BoardState);
    }

    [Fact]
    public void Planner131BatchIsOneUndoWithLinksAndAnnotations()
    {
        var n=planner.AddNode("A",14,17);
        var m=planner.AddNode("B",99,5);
        var link=planner.AddEdge(n.Id,m.Id);
        var bound=planner.AddText("my note",5,6,n.Id);
        string[] ids=[n.Id,m.Id];
        int revision=planner.Revision;
        planner.RemoveNodes(ids);
        Assert.Equal(revision+1,planner.Revision);
        Assert.Empty(planner.CurrentBoard.Nodes);
        Assert.Null(Assert.Single(planner.CurrentBoard.Texts).BoundNodeId);
        Assert.True(planner.Undo());
        Assert.Equal(link,Assert.Single(planner.CurrentBoard.Edges));
        Assert.Equal(bound,Assert.Single(planner.CurrentBoard.Texts));
        Assert.True(planner.Redo());
        Assert.Empty(planner.CurrentBoard.Nodes);
        planner.Undo();
        planner.CompleteNodes(ids);
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal(PlannerNodeStatus.Done,n.Status));
        Assert.True(planner.Undo());
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal(PlannerNodeStatus.Pending,n.Status));
    }

    [Fact]
    public void Planner131HistorySurvivesRestartStaysInWorldAndIsUndoable()
    {
        var original=planner.AddNode("Keep",45,60);
        planner.SetViewport(123,35,.8f);
        var save=planner.SaveCheckpoint();
        planner.ClearBoard();
        Assert.Contains(planner.Checkpoints(),s=>!s.Manual);
        planner.SelectWorld("other");
        Assert.Empty(planner.Checkpoints());
        Assert.False(planner.RestoreCheckpoint(save));
        planner.SelectWorld("world-A");
        Assert.Empty(planner.CurrentBoard.Nodes);
        Assert.True(planner.RestoreCheckpoint(save));
        Assert.Equal(original,Assert.Single(planner.CurrentBoard.Nodes));
        Assert.Equal(.8f,planner.CurrentBoard.Zoom);
        Assert.True(planner.Undo());
        Assert.Empty(planner.CurrentBoard.Nodes);
        Assert.True(planner.Redo());
        for(int i=0;i<14;i++)planner.SaveCheckpoint();
        Assert.InRange(planner.Checkpoints().Count,1,10);
        Assert.False(planner.RestoreCheckpoint(save));
    }
}
