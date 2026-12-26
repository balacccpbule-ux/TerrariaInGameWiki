using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void ADoubleClickOnARecommendationDoesNotCreateTwoActiveTasksOrNodes()
    {
        var goal=new StageGoalItem("矿石","收集矿石",new(ItemId:4),new(WikiIconKind.Item,4)){Kind=StageGoalKind.Preparation};
        var first=StageGoalActions.AddTodo(goal,todos);
        var second=StageGoalActions.AddTodo(goal,todos);
        Assert.Equal(first.Id,second.Id);
        Assert.Single(todos.GetTasks());
        var a=StageGoalActions.AddPlannerNode(goal,planner,100,80);
        var b=StageGoalActions.AddPlannerNode(goal,planner,330,80);
        Assert.Equal(a.Id,b.Id);
        Assert.Single(planner.CurrentBoard.Nodes);
        todos.ToggleTaskCompleted(first.Id);
        Assert.NotEqual(first.Id,StageGoalActions.AddTodo(goal,todos).Id);
        Assert.NotEqual(first.Id,todos.AddItemTask(4).Id);
    }
    [Fact]
    public void GearPinsMatchOnlyActiveRecommendationsWithSameRecipeAndCount()
    {
        var rs=GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom;
        var key=RecipeRoute.Key(rs[0]);
        var manual=todos.AddSelectedRecipeTask(1,key,2);
        Assert.True(todos.TrackRecommendation(1,rs[0]));
        Assert.False(todos.TrackRecommendation(1,rs[0]));
        Assert.True(todos.TrackRecommendation(1,rs[1]));
        Assert.True(todos.TrackRecommendation(4,null));
        Assert.False(todos.TrackRecommendation(4,null));
        Assert.Equal(4,todos.GetTasks().Count);
        var pin=todos.GetTasks().Single(row=>row.SelectedRecipe==key&&row.Id!=manual.Id);
        todos.ToggleTaskCompleted(pin.Id);
        Assert.True(todos.TrackRecommendation(1,rs[0]));
        todos.AddSelectedRecipeTask(1,key);
        Assert.Equal(6,todos.GetTasks().Count);
        Assert.Throws<ArgumentException>(()=>todos.TrackRecommendation(2,rs[0]));
    }
}
