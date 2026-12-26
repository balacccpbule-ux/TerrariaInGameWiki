using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void DirectPinAndFreeBoardKeepAlternativeItemsAfterReload()
    {
        var route=GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom[0];
        route.Ingredients.Clear();
        route.Ingredients.Add(new(3,1,[4]));
        var task=todos.AddItemTask(1,3,true);
        var sub=Assert.Single(task.SubTasks);
        Assert.Null(task.SelectedRecipe);
        Assert.Equal(2,sub.RequiredCount);
        slots.Add((4,2));
        Assert.True(todos.EvaluateSubTaskProgress(sub).IsReady);
        todos.SelectWorld("world-A");
        var copy=Assert.Single(Assert.Single(todos.GetTasks()).SubTasks);
        Assert.True(todos.EvaluateSubTaskProgress(copy).IsReady);
        Assert.NotNull(copy.MaterialRequirement);
        var branch=planner.GenerateRecipeTree(1);
        Assert.NotNull(branch[1].MaterialRequirement);
        Assert.Equal(1,RecipeRoute.Credit(repo,branch[1].MaterialRequirement!,inventory.Capture()));
        route.Ingredients.Clear();
        Assert.True(todos.EvaluateSubTaskProgress(copy).RecipeUnavailable);
    }

    [Fact]
    public void DefaultPinCannotSpendTheSameSubstituteTwice()
    {
        var route=GoalEntities.Item(repo,1).RuntimeData!.Item!.CraftedFrom[0];
        route.Ingredients.Clear();
        route.Ingredients.AddRange([new(2,3,[3]),new(3,3,[])]);
        var task=todos.AddItemTask(1,3,true);
        slots.Add((3,6));
        Assert.Equal(6, task.SubTasks.Sum(sub=>todos.EvaluateSubTaskProgress(sub).OwnedCount));
        slots.Add((2,6));time+=501;
        Assert.All(task.SubTasks,sub=>Assert.True(todos.EvaluateSubTaskProgress(sub).IsReady));
        slots.Clear();slots.Add((1,3));time+=501;
        Assert.All(task.SubTasks,sub=>Assert.Equal(0,todos.EvaluateSubTaskProgress(sub).RequiredCount));
    }
}
