using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiSearchEngine PlayerIndex() => new([
        Item(8,"火把") with {EnglishTitle="Torch"},
        new WikiEntry {Id="tile:4",Title="Torch",Kind=WikiEntryKind.Tile,Aliases=["Torches"]},
        Item(22,"铁锭") with {EnglishTitle="Iron Bar"},
        Item(50,"魔镜") with {EnglishTitle="Magic Mirror"},
        Item(237,"墨镜") with {EnglishTitle="Sunglasses"},
        new WikiEntry { Id="about",Title="工作台",Kind=WikiEntryKind.Other },
        Item(36,"工作台") with {EnglishTitle="Work Bench"},
        Item(201,"Access","MagicStorage/StorageAccess") with { SourceMod="MagicStorage",Aliases=["MagicStorage/StorageAccess"] },
        Item(202,"Heart","MagicStorage/Heart") with { SourceMod="MagicStorage",Aliases=["MagicStorage/Heart"] }
    ],new Pinyin(new StringReader("魔\tmo\n墨\tmo\n麽\tmo\n镜\tjing\n")));

    [Theory]
    [InlineData("火把怎么做？",8)]
    [InlineData("怎么制作火把",8)]
    [InlineData("火把合成方法",8)]
    [InlineData("How do I craft a torch?",8)]
    [InlineData("How to make torches?",8)]
    [InlineData("Torch recipe",8)]
    [InlineData("铁锭怎么获得",22)]
    [InlineData("怎么合成铁锭",22)]
    [InlineData("铁锭怎么合成？",22)]
    [InlineData("How to make iron bars?",22)]
    [InlineData("How do I get an iron bar?",22)]
    [InlineData("Iron bar recipe",22)]
    public void PlayerCanAskForARecipeWithoutChangingSearchTools(string text,int item)
    {
        var e=PlayerIndex();
        var r=e.BrowseForPlayer(text,WikiBrowseCategory.All).Hits.First();
        Assert.Equal(item,r.PrimaryIcon?.ResolvedId);
        Assert.False(r.Suggested);
        Assert.Empty(e.Search(text));
        Assert.Empty(e.BrowseForPlayer(text,WikiBrowseCategory.Bosses).Hits);
        Assert.Empty(e.BrowseForPlayer(text,WikiBrowseCategory.All,bookmarks:[]).Hits);
    }

    [Fact] public void ExactItemBeatsItsOverviewButKeepsBoth()
    {
        var results=PlayerIndex().BrowseForPlayer("工作台",WikiBrowseCategory.All);
        Assert.Equal(new[]{"item:36","about"},results.Hits.Select(h=>h.EntryId));
    }

    [Fact] public void HomophonesAreChoicesAndExactNamesStillWin()
    {
        var engine=PlayerIndex();
        var result=engine.BrowseForPlayer("麽镜",WikiBrowseCategory.All);
        Assert.Equal(2,result.Count);
        Assert.All(result.Hits,h=>Assert.True(h.Suggested));
        Assert.Contains(result.Hits,h=>h.Title=="魔镜");
        Assert.Contains(result.Hits,h=>h.Title=="墨镜");
        Assert.False(Assert.Single(engine.BrowseForPlayer("魔镜",WikiBrowseCategory.All).Hits).Suggested);
        Assert.Empty(engine.BrowseForPlayer("麽镜",WikiBrowseCategory.All,"MagicStorage").Hits);
    }

    [Theory]
    [InlineData("Magic Miror")]
    [InlineData("Magic Mioror")]
    [InlineData("Magic Mirrorr")]
    [InlineData("Magic Mirorr")]
    public void SuggestSmallSpellingMistakes(string text)
    {
        var e=PlayerIndex();
        var hit=Assert.Single(e.BrowseForPlayer(text,WikiBrowseCategory.All).Hits);
        Assert.True(hit.Suggested);
        Assert.Equal("魔镜",hit.Title);
        Assert.Empty(e.Search(text));
        Assert.Empty(e.BrowseForPlayer("#"+text,WikiBrowseCategory.All).Hits);
        Assert.Empty(e.BrowseForPlayer("@Missing "+text,WikiBrowseCategory.All).Hits);
    }

    [Fact] public void QualifierDoesNotMakeEveryEntryMatch()
    {
        var e=PlayerIndex();
        var rows=e.BrowseForPlayer("@MagicStorage storage",WikiBrowseCategory.All);
        Assert.Equal("Access",Assert.Single(rows.Hits).Title);
        Assert.Equal("Heart",Assert.Single(e.Search("MagicStorage/Heart")).Title);
        Assert.Equal(2,e.BrowseForPlayer("@MagicStorage",WikiBrowseCategory.All).Hits.Count);
        Assert.Empty(e.BrowseForPlayer("@MagicStorage 火把怎么做",WikiBrowseCategory.All).Hits);
        Assert.Empty(e.BrowseForPlayer("#火把怎么做",WikiBrowseCategory.All).Hits);
    }

    [Fact] public void EntryPinIsScopedToRecipeTypeQuantityStatusAndWorld()
    {
        var entry=GoalEntities.Item(repo,1);
        todos.AddItemTask(1,3,true);
        Assert.False(todos.HasEntryPin(entry,true));
        var recipe=todos.AddItemTask(1,1,true);
        Assert.True(todos.HasEntryPin(entry,true));
        Assert.False(todos.HasEntryPin(entry,false));
        todos.SetPinned(recipe.Id,false);
        Assert.False(todos.HasEntryPin(entry,true));
        todos.SetPinned(recipe.Id,true);
        todos.ToggleTaskCompleted(recipe.Id);
        Assert.False(todos.HasEntryPin(entry,true));
        todos.AddItemTask(1);
        Assert.True(todos.HasEntryPin(entry,false));
        todos.SelectWorld("new-world");
        Assert.False(todos.HasEntryPin(entry,false));
    }

    [Fact] public void WallsAreNotMandatoryAndPriorRoutesCanStillBeRead()
    {
        var benchRecipe=Recipe(36,1,(9,10));
        var reclaim=Recipe(9,1,(93,4)) with {ReclaimsBuildingParts=true};
        var bench=Item(36,"工作台",null,benchRecipe);
        var wood=Item(9,"木材",null,reclaim);
        var entries=new WikiRepository([bench,wood,Item(93,"木墙",null,Recipe(93,4,(9,1)))]);
        var normal=new RecipeTree(entries,bench,benchRecipe,1);
        Assert.Equal(2,normal.Nodes.Count);
        Assert.Null(normal.Nodes[1].Recipe);
        Assert.Equal(10,normal.Nodes[1].Nominal);
        Assert.Empty(GoalEntities.Materials(wood,1,automaticBranch:true));
        Assert.Single(GoalEntities.Materials(wood,1));
        Assert.Equal(2,new RecipeTree(entries,wood,reclaim,1).Nodes.Count);
        var previous=new RecipeTree(entries,bench,benchRecipe,1,includeRecycling:true);
        var restored=RecipeTree.Restore(entries,bench,benchRecipe,1,previous.Signature);
        Assert.Equal(3,restored.Nodes.Count);
        Assert.Equal(40,restored.Nodes[2].Nominal);
        Assert.Equal(previous.Signature,restored.Signature);
    }
}
