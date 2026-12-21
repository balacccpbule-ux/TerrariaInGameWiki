using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class FirstLevelTests
{
    static PlannerNode Card(string id,int count=1)=>new(){Id=id,ItemId=1,Title=id,Count=count,Note="note"};
    static PlannerEdge Input(string id,string goal)=>new(id+"-"+goal,id,goal,"原料");
    static PlannerBoard Recipe()=>new(){
        Nodes=[Card("soul"),Card("a"),Card("b"),Card("c"),Card("d"),Card("energy",30),Card("leaf"),Card("deep")],
        Edges=[Input("a","soul"),Input("b","soul"),Input("c","soul"),Input("d","soul"),
            Input("energy","soul"),Input("leaf","a"),Input("deep","leaf")]
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OnlyDirectInputsAndOriginalQuantitiesAreShown(int tier)
    {
        var board=Recipe();
        var projection=new PlannerFirstLevel();
        var view=projection.Project(board,tier);
        Assert.True(projection.Compact);
        Assert.Equal(["soul","a","b","c","d","energy"],view.Nodes.Select(n=>n.Id));
        Assert.Equal(30,view.Nodes[^1].Count);
        Assert.Equal(5,view.Edges.Count);
        Assert.Single(view.Nodes.Skip(1).Select(n=>n.Y).Distinct());
        var (w,h,_,_)=PlannerLayout.Metrics(tier);
        Assert.All(view.Nodes.Skip(1),n=>Assert.True(n.Y>=view.Nodes[0].Y+h+PlannerLayout.NoteReserve));
        Assert.All(view.Nodes.Skip(2).Select((n,k)=>n.X-view.Nodes[k+1].X),dx=>Assert.True(dx>w));
        projection.Move("a",19,23);
        Assert.Equal(19,projection.Project(board,tier).Nodes[1].X);
        projection.Reset();
        Assert.Equal(view.Nodes,projection.Project(board,tier).Nodes);
        Assert.Equal(8,board.Nodes.Count);
        Assert.All(board.Nodes,n=>Assert.True(n.X==0 && n.Y==0 && !n.RecipeCollapsed));
    }

    [Fact]
    public void MissingToggleAndSavedFoldsRemainIndependentOfDepth()
    {
        var board=Recipe();
        var filter=new PlannerFirstLevel();
        var missing=PlannerBranches.Missing(board,n=>n.Id=="b");
        Assert.Equal(["soul","a","c","d","energy"],filter.Project(missing,2).Nodes.Select(n=>n.Id));
        Assert.Equal(6,filter.Project(board,2).Nodes.Count);
        var folded=PlannerService.VisibleBoard(board,new HashSet<string>{"soul"});
        Assert.Single(filter.Project(folded,2).Nodes);
        Assert.False(filter.IsDirect("a"));
        Assert.Same(board,PlannerService.VisibleBoard(board));
    }

    [Fact]
    public void SharedChildStaysOnShortestPathAndOtherTasksAreUntouched()
    {
        var board=Recipe();
        board.Nodes.AddRange([Card("goal2"),Card("manual") with {X=703},Card("x"),Card("y")]);
        board.Edges.AddRange([Input("leaf","goal2"),Input("x","y"),Input("y","x"),
            Input("manual","soul") with {Style=PlannerEdgeStyle.Plain}]);
        board.Texts.AddRange([new(){BoundNodeId="deep"},new(){BoundNodeId="leaf"},new(){Text="memo"}]);
        var filter=new PlannerFirstLevel();
        var view=filter.Project(board,2);
        Assert.False(filter.Compact);
        Assert.DoesNotContain(view.Nodes,n=>n.Id=="deep");
        Assert.Contains(view.Nodes,n=>n.Id=="manual" && n.X==703);
        Assert.Contains(view.Edges,e=>e.Id=="leaf-goal2");
        Assert.DoesNotContain(view.Edges,e=>e.Id=="leaf-a");
        Assert.Contains(view.Edges,e=>e.Id=="x-y");
        Assert.Contains(view.Edges,e=>e.Id=="manual-soul");
        Assert.Equal(2,view.Texts.Count);
        Assert.Equal(3,board.Texts.Count);
    }
}

public partial class TodoPlannerTests
{
    [Fact]
    public void FirstLevelHidesOnlyUneditedDescriptionsOfDeeperSubrecipes()
    {
        var part=repo.ResolveLink(new(ItemId:2))!;
        var recipe=part.RuntimeData!.Item!.CraftedFrom.First();
        var note=RecipeRoute.Describe(repo,recipe);
        var branch=new PlannerNode{Id="m",Title=part.Title,ItemId=2,SelectedRecipe=RecipeRoute.Key(recipe),Note=note};
        var board=new PlannerBoard{
            Nodes=[new(){Id="p",Title="Product",ItemId=1},branch,branch with {Id="user",Note=note+" My edit"}],
            Edges=[new("1","m","p","原料"),new("2","user","p","原料")]
        };
        var filter=new PlannerFirstLevel();
        var compact=filter.Project(board,2,repo);
        Assert.True(filter.HideNote("m"));
        Assert.False(filter.HideNote("user"));
        Assert.Equal(note,compact.Nodes[1].Note);
        Assert.Equal(note,board.Nodes[1].Note);
        filter.Reset();
        Assert.False(filter.HideNote("m"));
    }
}
