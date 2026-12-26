using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void DefaultTaskChoosesSmeltingEvenWhenFencesAreRegisteredFirst()
    {
        var fence=Recipe(22,1,(1000,4)) with {ReclaimsBuildingParts=true};
        var smelt=Recipe(22,1,(11,3));
        var bar=Item(22,"Iron Bar",null,fence,smelt);
        var material=Assert.Single(GoalEntities.Materials(bar,1));
        Assert.Equal((11,3),material);
        var explicitRoute=Assert.Single(RecipeRoute.Materials(bar,1,RecipeRoute.Key(fence)));
        Assert.Equal(1000,explicitRoute.Id);
        Assert.Equal(4,explicitRoute.Count);
    }

    [Fact]
    public void UnselectedNodePrefersSandToReclaimingGlassPlatforms()
    {
        var platform=Recipe(170,1,(1110,2)) with {ReclaimsBuildingParts=true};
        var sand=Recipe(170,1,(169,2));
        var glass=Item(170,"Glass",null,platform,sand);
        var catalogue=new WikiRepository([glass,Item(1110,"Glass Platform"),Item(169,"Sand")]);
        var service=new PlannerService(root,catalogue,todos);
        service.SelectWorld("default-route");
        var parent=service.GenerateRecipeTree(170,maxDepth:0).Single();
        Assert.True(service.ToggleNodeRecipeTree(parent.Id).Expanded);
        var child=service.CurrentBoard.Nodes.Single(row=>row.ItemId!=170);
        Assert.Equal(169,child.ItemId);
        Assert.Equal(2,child.Count);
    }
    [Fact]
    public void AutomaticBranchesSkipReversibleSwapsButKeepProcessedWoodAndOldBoards()
    {
        var bench=Recipe(36,1,(9,10));
        var timber=Recipe(9,1,(101,1)) with {Owner="Example"};
        var smooth=Recipe(101,1,(9,1)) with {Owner="Example"};
        var wall=Recipe(102,4,(101,1)) with {Owner="Example"};
        var salvage=Recipe(101,1,(102,4)) with {Owner="Example"};
        Assert.True(RecipeRoute.Reversible(timber,[smooth],false,true));
        Assert.False(RecipeRoute.Reversible(smooth,[timber],false,false));
        Assert.False(RecipeRoute.Reversible(smooth,[],false,true));
        Assert.False(RecipeRoute.Reversible(salvage,[wall with {Stack=3}],true,false));
        Assert.True(RecipeRoute.Reversible(salvage,[wall],true,false));
        Assert.False(RecipeRoute.Reversible(salvage,[wall],false,false));
        timber=timber with {IsExchange=true};
        salvage=salvage with {IsExchange=true};
        var work=Item(36,"Work Bench",null,bench);
        var wood=Item(9,"Wood",null,timber);
        var processed=Item(101,"Smooth Wood","Example/Smooth",salvage,smooth);
        var entries=new WikiRepository([work,wood,processed,Item(102,"Smooth Wood Wall","Example/Wall",wall)]);
        Assert.Equal(2,new RecipeTree(entries,work,bench,1).Nodes.Count);
        Assert.Empty(GoalEntities.Materials(wood,10,true));
        Assert.Equal(9,Assert.Single(GoalEntities.Materials(processed,1,true)).ItemId);
        Assert.Equal(102,new RecipeTree(entries,processed,salvage,1).Nodes[1].Item.RuntimeData!.Item!.ItemId);
        var previous=new RecipeTree(entries,work,bench,1,includeExchanges:true);
        Assert.Equal(4,previous.Nodes.Count);
        Assert.Equal(previous.Signature,RecipeTree.Restore(entries,work,bench,1,previous.Signature).Signature);
    }
    [Fact]
    public void SwappingWeaponsForTheSameFeeInEitherDirectionIsNotAnUpgrade()
    {
        var a=Recipe(3006,1,(3014,1),(57,5)) with {Owner="Example"};
        var b=Recipe(3014,1,(57,5),(3006,1)) with {Owner="Example"};
        Assert.True(RecipeRoute.Reversible(a,[b],false,true));
        Assert.True(RecipeRoute.Reversible(b,[a],false,true));
        Assert.False(RecipeRoute.Reversible(b,[a with {Owner="Other"}],false,true));
        Assert.False(RecipeRoute.Reversible(b,[a with {Stack=2}],false,true));
        var upgrade=Recipe(3014,1,(3006,1),(57,6)) with {Owner="Example"};
        Assert.False(RecipeRoute.Reversible(a,[upgrade],false,true));
        var groups=Recipe(3014,1,(3006,1),(57,5)) with {Owner="Example"};
        groups.Ingredients[1].Alternatives.Add(58);
        Assert.False(RecipeRoute.Reversible(a,[groups],false,true));
    }
}
