using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void SelectedSecondRecipeSurvivesTreeExportInventoryChangeAndReload()
    {
        var recipe = repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom[1];
        recipe.Ingredients[0].Alternatives.Add(100);
        string key = RecipeRoute.Key(recipe);
        var nodes = planner.GenerateSelectedRecipeTree(1, key);
        Assert.Equal(new int?[]{1,4}, nodes.Select(n => n.ItemId));
        Assert.Equal(key, nodes[0].SelectedRecipe);
        var task = planner.OrganizeNodesToTodo(nodes.Select(n => n.Id).ToArray())!;
        Assert.Equal(key, task.SelectedRecipe);
        var sub = Assert.Single(task.SubTasks);
        Assert.Equal(99, sub.RequiredCount);
        Assert.Equal(0, todos.EvaluateSubTaskProgress(sub).OwnedCount);
        slots.Add((100, 99)); time += 501;
        Assert.True(todos.EvaluateSubTaskProgress(sub).IsReady);
        repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom.Reverse();
        planner.SelectWorld("world-A"); todos.SelectWorld("world-A");
        Assert.Equal(key, planner.CurrentBoard.Nodes[0].SelectedRecipe);
        Assert.True(todos.EvaluateSubTaskProgress(Assert.Single(todos.GetTasks()[0].SubTasks)).IsReady);
        Assert.Equal(99, Assert.Single(planner.SendNodeToTodo(nodes[0].Id, true)!.SubTasks).RequiredCount);
        var direct = todos.AddSelectedRecipeTask(1, key, 2);
        Assert.Equal(198, Assert.Single(direct.SubTasks).RequiredCount);
        repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom.Remove(recipe);
        Assert.True(todos.EvaluateProgress(task).RecipeUnavailable);
        Assert.True(todos.EvaluateSubTaskProgress(sub).RecipeUnavailable);
        var unavailable = planner.SendNodeToTodo(nodes[0].Id,true)!;
        Assert.Empty(unavailable.SubTasks);
        Assert.True(todos.EvaluateProgress(unavailable).RecipeUnavailable);
        Assert.Throws<InvalidOperationException>(() => planner.GenerateSelectedRecipeTree(1,key));
        Assert.Equal(2, planner.CurrentBoard.Nodes.Count);
    }

    [Fact]
    public void RecipeIdentityUsesStableNamesAndRulesAcrossRegistrationAndLanguageChanges()
    {
        var original = new WikiRecipe(3,100,2,[new(200,4,[201,202])],[350],["在水边"]);
        var shifted = new WikiRecipe(300,101,2,[new(205,4,[207,206])],[351],["Near water"]);
        var first = new Dictionary<int,string>{{100,"Mod/Product"},{200,"Mod/Ingot"},{201,"Mod/A"},{202,"Mod/B"}};
        var second = new Dictionary<int,string>{{101,"Mod/Product"},{205,"Mod/Ingot"},{206,"Mod/A"},{207,"Mod/B"}};
        string Identity(WikiRecipe r, Dictionary<int,string> items, string condition="Conditions.NearWater", string station="Mod/Bench") =>
            RecipeRoute.Fingerprint(r,"Mod",id=>items[id],_=>station,[condition]);
        string key=Identity(original,first);
        Assert.Equal(key,Identity(shifted,second));
        Assert.NotEqual(key,Identity(shifted with {Stack=1},second));
        Assert.NotEqual(key,Identity(shifted,second,"Conditions.AtNight"));
        Assert.NotEqual(key,Identity(shifted,second,station:"Mod/Forge"));
    }

    [Fact]
    public void RouteBillsUseTheSharedWorkshopSnapshotAndSurviveTodoToBoardImport()
    {
        var recipe = repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom[1];
        string key = RecipeRoute.Key(recipe);
        todos.RouteInventory = () => new Dictionary<int,int>{{4,99},{1,1}};
        var task = todos.AddSelectedRecipeTask(1,key);
        var child = Assert.Single(task.SubTasks);
        Assert.True(todos.EvaluateProgress(task).IsReady);
        Assert.True(todos.EvaluateSubTaskProgress(child).IsReady);
        Assert.False(todos.EvaluateProgress(todos.AddItemTask(1)).IsReady);
        var board = planner.CreateBoardFromSubgraph("回到画板",[
            new PlannerImportNode("root",task.Title,task.Icon,task.LinkTarget,task.TargetItemId){SelectedRecipe=task.SelectedRecipe},
            new PlannerImportNode("child",child.Title,child.Icon,child.LinkTarget,child.TargetItemId,Count:child.RequiredCount){MaterialRequirement=child.MaterialRequirement}
        ],[new("child","root")]);
        Assert.Equal(key, board.Nodes[0].SelectedRecipe);
        Assert.Equal(child.MaterialRequirement, board.Nodes[1].MaterialRequirement);
        Assert.Equal(key, SharedDocument.Read<PlannerBoard>(SharedDocument.Pack(board)).Nodes[0].SelectedRecipe);
        Assert.Equal(child.MaterialRequirement, SharedDocument.Read<TodoTask>(SharedDocument.Pack(task)).SubTasks[0].MaterialRequirement);
    }

    [Fact]
    public void SelectedRouteReservesOverlappingAlternativesWithoutDoubleCounting()
    {
        var recipe = repo.ResolveLink(new(ItemId:1))!.RuntimeData!.Item!.CraftedFrom[0];
        recipe.Ingredients.Clear();
        recipe.Ingredients.AddRange([new(2,3,[3]),new(3,3,[])]);
        var task = todos.AddSelectedRecipeTask(1,RecipeRoute.Key(recipe),3);
        Assert.All(task.SubTasks, sub => Assert.Equal(6,sub.RequiredCount));
        slots.Add((3,6));
        Assert.Equal(6, task.SubTasks.Sum(sub => todos.EvaluateSubTaskProgress(sub).OwnedCount));
        slots.Add((2,6)); time += 501;
        Assert.All(task.SubTasks, sub => Assert.True(todos.EvaluateSubTaskProgress(sub).IsReady));
    }
}
