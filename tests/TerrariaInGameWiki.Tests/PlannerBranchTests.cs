using System.Numerics;
using Xunit;
using Card=TerrariaInGameWiki.PlannerRoutes.Card;

namespace TerrariaInGameWiki.Tests;

public sealed class PlannerBranchTests
{
    private static PlannerNode Item(string name)=>new(){Id=name,Title=name,ItemId=1};
    private static PlannerEdge Edge(string from,string to)=>new(from+to,from,to);

    [Fact]
    public void FocusDoesNotTurnIntoSiblingsOrTakeShortcuts()
    {
        var board=new PlannerBoard{Edges=[Edge("a","b"),Edge("b","c"),Edge("x","c"),
            Edge("c","top"),Edge("a","c"),Edge("b","memo") with {Style=PlannerEdgeStyle.Plain}]};
        var focus=new PlannerBranches(board,"b");
        Assert.True(focus.Materials.SetEquals(["a"]));
        Assert.True(focus.Products.SetEquals(["c","top"]));
        Assert.True(focus.Edges.SetEquals(["ab","bc","ctop"]));
        Assert.False(focus.Contains("x"));
    }

    [Fact]
    public void MissingKeepsSharedInputsWithoutFollowingASuppliedBranch()
    {
        var board=new PlannerBoard{
            Nodes=[Item("goal"),Item("a"),Item("b"),Item("shared"),Item("unused"),
                new(){Id="memo",Title="Manual task"}],
            Edges=[Edge("a","goal"),Edge("b","goal"),Edge("shared","a"),Edge("shared","b"),Edge("unused","a")],
            Texts=[new(){BoundNodeId="unused"},new(){BoundNodeId="shared"},new(){Text="Free"}]};
        var view=PlannerBranches.Missing(board,n=>n.Id=="a");
        Assert.Equal(["goal","b","shared","memo"],view.Nodes.Select(n=>n.Id));
        Assert.Equal(["bgoal","sharedb"],view.Edges.Select(e=>e.Id));
        Assert.Equal(2,view.Texts.Count);
        Assert.Equal(6,board.Nodes.Count);
        Assert.Equal(5,board.Edges.Count);
        Assert.Equal(3,board.Texts.Count);
        Assert.Same(board,PlannerBranches.Missing(board,_=>false));
        Assert.Equal(["goal","memo"],PlannerBranches.Missing(board,n=>n.Id=="goal").Nodes.Select(n=>n.Id));
    }

    [Fact]
    public void CyclesAndNotesAreSafeAndDoneItemsHideTheirInputs()
    {
        var board=new PlannerBoard{Nodes=[Item("a"),Item("b"),Item("goal"),Item("done") with {Status=PlannerNodeStatus.Done},Item("leaf")],
            Edges=[Edge("a","b"),Edge("b","a"),Edge("done","goal"),Edge("leaf","done")]};
        Assert.Equal(2,new PlannerBranches(board,"a").Edges.Count);
        Assert.Equal(["a","b","goal"],PlannerBranches.Missing(board,_=>false).Nodes.Select(n=>n.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HighlightClipsTheRailAtTheSelectedTap(bool vertical)
    {
        Card Box(int across,int depth)=>vertical?new(across,depth,40,40):new(-depth,across,40,40);
        var cards=new Dictionary<string,Card>{{"goal",Box(0,0)},{"left",Box(-120,100)},
            {"near",Box(65,100)},{"far",Box(160,100)},{"deep",Box(220,210)}};
        var links=cards.Keys.Skip(1).Select(k=>Edge(k,"goal")).ToList();
        var all=PlannerRoutes.Build(cards,links);
        var trace=PlannerRoutes.Trace(cards,links,all,new PlannerBranches(new(){Edges=links},"near").Edges);
        Assert.Single(trace,l=>l.Arrow);
        Assert.Single(trace,l=>!l.Trunk);
        foreach(var line in trace)
            foreach(var point in new[]{line.A,line.B})
                Assert.InRange(vertical?point.X:point.Y,20,85);
        var deep=PlannerRoutes.Trace(cards,links,all,new HashSet<string>{"deepgoal"});
        Assert.Single(deep,l=>l.Arrow);
        foreach(var stroke in deep)
        {
            Assert.NotNull(PlannerRoutes.Hit(all,Vector2.Lerp(stroke.A,stroke.B,0.5f),0.01f));
            Assert.Equal("deepgoal",stroke.Edge.Id);
        }
    }

    [Fact]
    public void AStockOfFiveCannotCoverTwoStacksOfThreeAndHiddenChildrenReserveNothing()
    {
        var board=new PlannerBoard{
            Nodes=[Item("goal") with {ItemId=10},Item("left") with {ItemId=11},Item("right") with {ItemId=12},
                Item("ore1") with {Count=3},Item("ore2") with {Count=3}],
            Edges=[Edge("left","goal"),Edge("right","goal"),Edge("ore1","left"),Edge("ore2","right")]};
        var ledger=new PlannerReservations();
        var credits=new Dictionary<string,int>();
        var view=PlannerBranches.Missing(board,n=>(credits[n.Id]=ledger.Credit(n,n.ItemId==1?5:0))>=n.Count);
        Assert.Equal(2,credits["ore2"]);
        Assert.DoesNotContain(view.Nodes,n=>n.Id=="ore1");
        Assert.Contains(view.Nodes,n=>n.Id=="ore2");
        ledger=new PlannerReservations();
        view=PlannerBranches.Missing(board,n=>n.Id=="left" || ledger.Credit(n,n.ItemId==1?3:0)>=n.Count);
        Assert.Equal(["goal","right"],view.Nodes.Select(n=>n.Id));
    }

    [Fact]
    public void SharedMaterialKeepsItsOriginalSecondaryRoute()
    {
        var cards=new Dictionary<string,Card>{{"a",new(0,200,60,40)},{"x",new(0,0,60,40)},{"y",new(200,0,60,40)}};
        PlannerEdge[] links=[Edge("a","x"),Edge("a","y")];
        var all=PlannerRoutes.Build(cards,links);
        var trace=PlannerRoutes.Trace(cards,links,all,new HashSet<string>{"ay"});
        Assert.NotEmpty(trace);
        Assert.Equal(all.Where(l=>l.Secondary),trace);
    }
}
