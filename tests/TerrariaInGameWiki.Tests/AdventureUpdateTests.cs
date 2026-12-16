using Xunit;
namespace TerrariaInGameWiki.Tests;

public class AdventureUpdateTests
{
    static WikiEntry Gear(int id,string mod,string title,string tip) => new() {
        Id=$"item:{id}",SourceMod=mod,Title=title,Kind=WikiEntryKind.Item,
        PrimaryIcon=new(WikiIconKind.Item,RuntimeId:id),
        RuntimeData=new(Item:new(id,mod,16,"近战",0,12,0,0,2,0,[tip],[],[],[],null,[]){Category=WikiItemCategory.Weapon})
    };
    static WikiSearchEngine Engine()=>new([Gear(1,"CalamityMod","移速","空"),
        Gear(2,"CalamityMod","靴子","提高 15% 移速"),Gear(3,"Other","轻靴","移速增加")],
        new Pinyin(new StringReader("")));
    [Theory]
    [InlineData("@灾厄 #移速")]
    [InlineData("＠CalamityMod ＃移速")]
    public void DescriptionDoesNotLeakNameOrOtherMods(string query)
    {
        var e=Engine();
        var hit=Assert.Single(e.BrowseForPlayer(query,WikiBrowseCategory.All).Hits);
        Assert.Equal("item:2",hit.EntryId);
        Assert.Contains("15%",hit.MatchedReason);
        Assert.Equal([2],e.MatchItemIds(query,[1,2,3]));
    }
    [Fact] public void SavedAndFilteredDescriptionsDoNotChangeLegacyNames()
    {
        var e=Engine();
        Assert.Equal(2,e.Search("#移速").Count);
        Assert.Equal("item:3",Assert.Single(e.BrowseForPlayer("#移速",WikiBrowseCategory.All,null,["item:3"]).Hits).EntryId);
        Assert.Single(e.Search("移速"));
        Assert.Empty(e.Search("#"));
        Assert.Empty(e.Search("#移速",WikiEntryKind.Boss));
    }
    [Theory]
    [InlineData("魔法存储里有多少？")]
    [InlineData("Magic Storage")]
    [InlineData("魔法储存里呢")]
    [InlineData("给我配装")]
    [InlineData("模组容器里有吗")]
    public void StorageQuestionsCaptureARealWorkshopSnapshot(string q)=>Assert.True(AgentWorkspace.NeedsWorkshop(q));
    [Fact] public void ModBreakdownIsASubsetOfTotalWithOneCountPerLocation()
    {
        var storage=WorkstationStorage.Collect("area",[],[
            new(new(1,2,2,2),[new(7,"锭",37)],"MagicStorage"),
            new(new(1,2,2,2),[new(7,"锭",37)],"MagicStorage"),
            new(new(4,2,2,2),[new(7,"锭",3)],"Drawers"),
            new(new(7,2,2,2),[new(7,"锭",2)])],_=>true);
        Assert.Equal(42,storage.Items[7].Count);
        Assert.Equal(37,storage.SourcesFor(7)["MagicStorage"]);
        Assert.Equal(3,storage.SourcesFor(7)["Drawers"]);
        Assert.Empty(storage.SourcesFor(8));
    }
    static WorldProgressSnapshot World=>new(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>{{4,true}},true);
    static WorkstationStorage Stock=>WorkstationStorage.Collect("area",[],[new(new(1,2,2,2),[new(7,"锭",4),new(2,"靴",1)],"MagicStorage")],_=>true)
        with { PersonalAtCapture=new Dictionary<int,int>{{7,2}} };
    static WikiEntry Make(int id,int cost,string mod="Terraria")
    {
        var item=Gear(id,mod,"物品"+id,"");
        item.RuntimeData!.Item!.CraftedFrom.Add(new(id,id,1,[new(7,cost,[])],[18],["雨天"]));
        return item;
    }
    [Fact] public void OfflineChoicesUseWarehouseAndDoNotAssumeStationOrConditions()
    {
        var choices=LoadoutAdvisor.Suggest([Make(1,9),Make(2,8),Make(3,6),Make(4,5)],false,PlayerClassRole.Melee,World,new HashSet<int>{4},Stock,true);
        Assert.Equal(2,choices.First().Entry.RuntimeData!.Item!.ItemId);
        Assert.Equal(1,choices.First().Stored);
        var ready=choices.Single(c=>c.Entry.Id=="item:3");
        Assert.True(ready.IngredientsReady);
        Assert.False(ready.StationFound);
        Assert.Single(ready.Recipe!.Conditions);
        Assert.Equal(3L,choices.Single(c=>c.Entry.Id=="item:1").Missing);
        Assert.True(choices.Single(c=>c.Entry.Id=="item:4").Equipped);
    }
    [Fact] public void ModSuggestionsNeedEvidenceAndRoleMatch()
    {
        var drop=Gear(5,"Example","战利品","");
        drop.RuntimeData!.Item!.DroppedBy.Add(new(4,5,1,1,.1f,[]));
        WikiEntry[] pool=[Make(1,8,"Example"),Make(3,6,"Example"),drop,Make(6,3)];
        var choices=LoadoutAdvisor.Suggest(pool,true,PlayerClassRole.Melee,World,new HashSet<int>(),Stock,true);
        Assert.Equal(2,choices.Length);
        Assert.Equal(4,choices.Single(c=>c.Entry.Id=="item:5").DropNpc);
        Assert.Empty(LoadoutAdvisor.Suggest(pool,true,PlayerClassRole.Ranged,World,new HashSet<int>(),Stock,true));
        Assert.Empty(LoadoutAdvisor.Suggest(pool,true,PlayerClassRole.Melee,World with {IsWorldLoaded=false},new HashSet<int>(),Stock with {Items=new Dictionary<int,ChestMaterial>()},true));
    }
}

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("我的背包和魔法存储里一共有多少铁锭？")]
    [InlineData("背包加 Magic Storage 里有几块铁锭？")]
    [InlineData("背包和模组容器里有多少铁锭？")]
    public void MixedStoresAreNotBackpackOnly(string question)
    {
        Assert.False(AgentWorkspace.BackpackScope(question));
        Assert.Null(AgentWorkspace.CountedBackpackText(question));
        Assert.True(AgentWorkspace.BackpackScope("只算背包，别算魔法存储"));
    }
    [Fact] public async Task NamedStorageDoesNotClaimOtherChests()
    {
        var repo=new WikiRepository([Item(7,"铁锭")]);
        using var ai=Assistant((_,_)=>throw new Exception(),repo);
        ai.Agent.GetWorkstationStorage=()=>WorkstationStorage.Collect("area",[],[
            new(new(1,2,2,2),[new(7,"铁锭",7)],"MagicStorage"),
            new(new(5,2,2,2),[new(7,"铁锭",12)])],_=>true);
        var work=Workspace(ai);
        await work.CaptureWorkshopInputs(default);
        var reply=AiPlayerAttribution.Verify("你的魔法存储里有 19 块铁锭。","检查魔法存储。",new AiEntityNames(repo),new AiContextSnapshot(),work,[]);
        Assert.DoesNotContain("19",reply);
        Assert.Contains("7",reply);
        Assert.Contains("魔法存储",reply);
    }
    [Fact] public void AffordableRouteSurvivesPlanningAndTracking()
    {
        var expensive=Recipe(10,1,(12,100));
        var ready=Recipe(10,1,(11,2));
        var entry=Item(10,"装备",null,expensive,ready);
        entry=entry with {RuntimeData=new(Item:entry.RuntimeData!.Item! with {Category=WikiItemCategory.Equipment})};
        var repo=new WikiRepository([entry,Item(11,"铁锭"),Item(12,"金锭")]);
        var storage=WorkstationStorage.Collect("area",[],[new(new(1,2,2,2),[new(11,"铁锭",2)],"MagicStorage")],_=>true);
        var choice=Assert.Single(LoadoutAdvisor.Suggest([entry],false,PlayerClassRole.Melee,new(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>(),true),new HashSet<int>(),storage,true));
        Assert.Same(ready,choice.Recipe);
        var service=new TodoService(root,repo,inventory,advisor);
        var board=new PlannerService(root,repo,service);
        service.SelectWorld("gear");board.SelectWorld("gear");
        var task=service.AddSelectedRecipeTask(10,RecipeRoute.Key(choice.Recipe!));
        Assert.Equal(RecipeRoute.Key(ready),task.SelectedRecipe);
        var tree=board.GenerateSelectedRecipeTree(10,RecipeRoute.Key(choice.Recipe!));
        Assert.Equal(RecipeRoute.Key(ready),tree[0].SelectedRecipe);
        Assert.Contains(tree,n=>n.ItemId==11);
        Assert.DoesNotContain(tree,n=>n.ItemId==12);
    }
}
