using Xunit;

namespace TerrariaInGameWiki.Tests;

public class ProgressionAndRecipeRouteTests
{
    private static readonly Lazy<WikiRepository> Shipped = new(() =>
    {
        using var data = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "zh_vanilla_full.json.gz"));
        return new WikiRepository(WikiBundles.Read(data, true).Entries);
    });

    [Theory]
    [InlineData(ProgressionStageId.PreBoss, 13, 4)]
    [InlineData(ProgressionStageId.PreSkeletron, 35, 222)]
    [InlineData(ProgressionStageId.PreCultist, 439, 370)]
    public void NextChallengePrecedesOptionalBosses(ProgressionStageId stage, int main, int optional)
    {
        var snapshot = new WorldProgressSnapshot(stage, false, new Dictionary<int,bool>(), true);
        var advisor = new ProgressionAdvisor(Shipped.Value, () => snapshot);
        Assert.Equal(main, advisor.GetCurrentStageRecommendations(1)[0].PrimaryIcon!.ResolvedId);
        var goals = advisor.GetStageRecommendation(stage).KeyGoals;
        Assert.Equal(StageGoalKind.Progression, goals.Single(g => g.BossNpcId == main).Kind);
        Assert.Equal(StageGoalKind.OptionalChallenge, goals.Single(g => g.BossNpcId == optional).Kind);
    }

    [Fact]
    public void EachStageOffersATrackableItemFromTheShippedCatalog()
    {
        var advisor = new ProgressionAdvisor(Shipped.Value, () => new(ProgressionStageId.PreBoss, false, new Dictionary<int,bool>(), true));
        foreach (var stage in advisor.GetAllStages())
        {
            var preparation = Assert.Single(stage.KeyGoals, g => g.Kind == StageGoalKind.Preparation);
            Assert.True(preparation.TargetLink!.ItemId > 0);
            Assert.Equal(preparation.Title, Shipped.Value.ResolveLink(preparation.TargetLink)!.Title);
            Assert.False(string.IsNullOrWhiteSpace(preparation.Description));
        }
        Assert.Equal(4956, advisor.GetStageRecommendation(ProgressionStageId.Endgame)
            .KeyGoals.Single(g => g.Kind == StageGoalKind.Preparation).TargetLink!.ItemId);
    }

    [Theory]
    [InlineData(13, 13, 266)]
    [InlineData(266, 266, 13)]
    [InlineData(null, 13, 266)]
    public void OpeningRecommendationsPreferTheWorldsNativeRoute(int? nativeBoss, int first, int second)
    {
        var snapshot = new WorldProgressSnapshot(ProgressionStageId.PreBoss, false, new Dictionary<int,bool>(), true)
            { NativeEvilBossId = nativeBoss };
        var advisor = new ProgressionAdvisor(Shipped.Value, () => snapshot);
        Assert.Equal(new[] {first, second}, advisor.GetCurrentStageRecommendations(2).Select(h => h.PrimaryIcon!.ResolvedId!.Value));
        Assert.All(advisor.GetStageRecommendation(ProgressionStageId.PreBoss).KeyGoals, goal => Assert.False(goal.IsCompleted));
    }

    [Fact]
    public void SelectionFollowsProgressUntilPreviewAndResetsForNewWorld()
    {
        var selection = new StageSelection();
        var world = Guid.NewGuid();
        Assert.Equal(ProgressionStageId.PreBoss, selection.Resolve(world, ProgressionStageId.PreBoss));
        Assert.Equal(ProgressionStageId.PreSkeletron, selection.Resolve(world, ProgressionStageId.PreSkeletron));
        selection.Preview(ProgressionStageId.PreCultist);
        Assert.Equal(ProgressionStageId.PreCultist, selection.Resolve(world, ProgressionStageId.PreGolem));
        Assert.Equal(ProgressionStageId.PreGolem, selection.Resolve(world, ProgressionStageId.PreGolem, followCurrent: true));
        selection.Preview(ProgressionStageId.Endgame);
        Assert.Equal(ProgressionStageId.PreBoss, selection.Resolve(Guid.NewGuid(), ProgressionStageId.PreBoss));
    }

    [Fact]
    public void ProductGroupsPreserveRecipeVariantsBeforeLimitingProducts()
    {
        WikiRecipe Make(int index, int result) => new(index, result, 1, [new(1, 2, [4])], [], []);
        var recipes = new[] { Make(0, 5), Make(1, 5), Make(2, 5), Make(3, 6), Make(4, 7), Make(5, 8) };
        var groups = RecipeProduct.Group(recipes);
        Assert.Equal(new[] {5, 6, 7}, groups.Take(3).Select(g => g.ResultId));
        Assert.Equal(recipes.Take(3), groups[0].Recipes);
        Assert.Equal(4, groups.Count);
    }

    [Fact]
    public void ProductFilterFindsPinyinMatchBeyondGlobalCutoff()
    {
        var entries = Enumerable.Range(1, 150).Select(id => new WikiEntry {
            Id = $"item:{id}", Title = $"木板{id:D3}", Kind = WikiEntryKind.Item, PrimaryIcon = new(WikiIconKind.Item, id)
        }).ToArray();
        var search = new WikiSearchEngine(entries, new Pinyin(new StringReader("木\tmu\n板\tban")));
        Assert.DoesNotContain(search.Search("mb", limit:120), hit => hit.PrimaryIcon!.ResolvedId == 150);
        Assert.Equal(new[] {150}, search.MatchItemIds("mb", [150, 999]));
        Assert.Empty(search.MatchItemIds("铁", [150]));
    }
}

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReversibleRecipeHonorsClickedDirectionAndUndoesAsOneEdit(bool pickedProduct)
    {
        var anchor = planner.AddNode("原物品", 0, 0, itemId:1);
        int changes = 0;
        planner.Changed += () => changes++;
        var entry = repo.ResolveLink(new(ItemId:2))!;
        var created = planner.PlaceRelatedEntry(entry, 200, 0, anchor.Id, pickedProduct, new EntityRelationService(repo));
        var edge = Assert.Single(planner.CurrentBoard.Edges);
        Assert.Equal(pickedProduct ? (anchor.Id, created.Id) : (created.Id, anchor.Id), (edge.FromNodeId, edge.ToNodeId));
        Assert.Equal(1, changes);
        Assert.True(planner.Undo());
        Assert.Single(planner.CurrentBoard.Nodes);
        Assert.Empty(planner.CurrentBoard.Edges);
        Assert.True(planner.Redo());
        Assert.Equal(edge, Assert.Single(planner.CurrentBoard.Edges));
    }

    [Fact]
    public void RemovedAnchorOrUnrelatedProductCreatesOnlyTheNewNode()
    {
        var relations = new EntityRelationService(repo);
        var anchor = planner.AddNode("木材", 0, 0, itemId:3);
        var entry = repo.ResolveLink(new(ItemId:4))!;
        planner.PlaceRelatedEntry(entry, 200, 0, anchor.Id, true, relations);
        planner.RemoveNode(anchor.Id);
        planner.PlaceRelatedEntry(entry, 300, 0, anchor.Id, true, relations);
        Assert.Equal(2, planner.CurrentBoard.Nodes.Count);
        Assert.Empty(planner.CurrentBoard.Edges);
    }

    [Fact]
    public void ProductPlacementAcceptsARecipeGroupAlternativeButNotAReverseOnlyRecipe()
    {
        var ingredient = Item(22, "铁锭");
        var substitute = Item(704, "铅锭");
        var result = Item(5, "成品", null, new WikiRecipe(0, 5, 1, [new(22, 2, [704])], [], []));
        var relations = new EntityRelationService(new WikiRepository([ingredient, substitute, result]));
        Assert.Equal(PlannerPlacementEdge.FromAnchor, PlannerService.PlacementDirection(relations, substitute, result, true));
        Assert.Equal(PlannerPlacementEdge.None, PlannerService.PlacementDirection(relations, result, substitute, true));
    }

    [Fact]
    public void FailedProductPlacementPublishesNeitherNodeNorEdge()
    {
        var anchor = planner.AddNode("原物品", 0, 0, itemId:1);
        var entry = repo.ResolveLink(new(ItemId:2))!;
        var saves = Path.Combine(root, "Saves");
        var backup = Path.Combine(root, "original-saves");
        Directory.Move(saves, backup);
        File.WriteAllText(saves, "block directory creation");
        int revision = planner.Revision;
        Assert.ThrowsAny<IOException>(() => planner.PlaceRelatedEntry(entry, 200, 0, anchor.Id, true, new EntityRelationService(repo)));
        Assert.Equal(revision, planner.Revision);
        Assert.Single(planner.CurrentBoard.Nodes);
        Assert.Empty(planner.CurrentBoard.Edges);
        File.Delete(saves);
        Directory.Move(backup, saves);
        planner.SelectWorld("world-A");
        Assert.Equal(anchor.Id, Assert.Single(planner.CurrentBoard.Nodes).Id);
    }

    [Fact]
    public void PreparationRoutesIntoInventoryTodoAndTypedPlannerNode()
    {
        var goal = new StageGoalItem("矿石", "收集矿石", new(ItemId:4), new(WikiIconKind.Item,4)) { Kind = StageGoalKind.Preparation };
        var task = StageGoalActions.AddTodo(goal, todos);
        var node = StageGoalActions.AddPlannerNode(goal, planner, 200, 0);
        Assert.Equal(4, node.ItemId);
        Assert.Equal(goal.Description, node.Note);
        Assert.False(todos.EvaluateProgress(task).IsReady);
        slots.Add((4, 1));
        time += 500;
        Assert.True(todos.EvaluateProgress(task).IsReady);
    }
}
