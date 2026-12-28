using System.Text.Json;
using Xunit;
namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void FieldRouteOrdersByProgressAndRespectsRecovery(){
        RouteCheck Make(WikiRecipe r,bool listed=false)=>RouteCheck.Evaluate(r,1,new Dictionary<int,int>{{2,1}},
            new Dictionary<int,int>(),_=>false,_=>false,listed);
        var a=Make(Recipe(1,1,(3,1),(4,2)));
        var b=Make(Recipe(1,1,(4,17)));
        var c=Make(Recipe(1,1,(2,1)) with {Conditions=["rain"],Stations=[17]});
        var d=Make(Recipe(1,1,(2,1)) with {IsExchange=true},true);
        Assert.Same(b,RouteCheck.Order([a,b,c,d],RoutePriority.Balanced)[0]);
        Assert.Same(a,RouteCheck.Order([a,b],RoutePriority.Quantity)[0]);
        Assert.Same(c,RouteCheck.Order([a,b,c],RoutePriority.MissingKinds)[0]);
        Assert.Equal(1,c.TakeOut);Assert.False(c.Direct);Assert.Equal("rain",c.Blocked.Single());Assert.Equal(17,c.Away.Single());
    }
    [Fact]
    public void RouteNeverSpendsTheSameBarTwice(){
        var r=new WikiRecipe(9,1,2,[new(2,1,[3]),new(2,1,[])],[],["unknown"]);
        var check=RouteCheck.Evaluate(r,3,new Dictionary<int,int>{{2,2},{3,2}},new Dictionary<int,int>{{2,2}},_=>true,_=>null,false);
        Assert.Equal(2,check.Crafts);Assert.Equal(0,check.Kinds);Assert.False(check.Direct);Assert.Single(check.Unknown);
        Assert.Equal(2,check.TakeOut);
    }
    [Fact]
    public void ShoppingDeductsCommonStockOnceAndMergesLeafNeeds(){
        var x=Recipe(10,1,(11,2),(12,1));
        var e=Item(10,"root",null,x);
        var r=new WikiRepository([e,Item(11,"left",null,Recipe(11,1,(13,2))),Item(12,"right",null,Recipe(12,1,(13,3))),Item(13,"leaf")]);
        var tree=new RecipeTree(r,e,x,1);
        var list=ShoppingList.Build(tree,new Dictionary<int,int>{{11,1},{13,1}});
        Assert.Equal(4,list.Single().Count);
        Assert.Empty(ShoppingList.Build(tree,new Dictionary<int,int>{{10,1}}));
    }
    [Fact]
    public void ComparingFullBillsCanReverseADirectRecipeChoice(){
        var a=Recipe(20,1,(21,1));var b=Recipe(20,1,(22,3));
        var x=Item(20,"root",null,a,b);
        var r=new WikiRepository([x,Item(21,"A",null,Recipe(21,1,(23,99))),Item(22,"B",null,Recipe(22,1,(24,1))),Item(23,"ore"),Item(24,"bar")]);
        var owned=new Dictionary<int,int>{{24,3}};
        var routes=RouteCheck.Order(new[]{a,b}.Select(p=>RouteCheck.Evaluate(p,1,owned,owned,_=>true,_=>true,false)),RoutePriority.Quantity);
        Assert.Same(a,routes[0].Recipe);
        var best=ShoppingList.Compare(r,x,routes,1,owned,RoutePriority.Quantity,default);
        Assert.Equal(2,best.Compared);Assert.Same(b,best.Recipe);Assert.Empty(best.Lines);
        Assert.Throws<OperationCanceledException>(()=>ShoppingList.Compare(r,x,routes,1,owned,RoutePriority.Quantity,new CancellationToken(true)));
    }
    [Fact]
    public void LocatorOnlyUsesEligibleDistinctContainers(){
        var a=new WorkshopChest(new(1,2,2,2),[new(7,"gold",10),new(7,"gold",5)]);
        var b=new WorkshopChest(new(2,2,2,2),[new(7,"gold",14)],"MagicStorage");
        var hidden=new WorkshopChest(new(6,2,2,2),[new(7,"gold",700)]);
        var stock=WorkstationStorage.Collect("",[],[a,a,b,hidden],r=>r.X<5);
        Assert.Equal(29,stock.Locate(7).Sum(h=>h.Count));Assert.Equal(2,stock.Locate(7).Count());
        Assert.Empty(stock.Locate(4));
    }
    [Fact]
    public void FieldGuideFindsUpstreamDropsAndBreaksCycles(){
        var a=Item(55,"a",null,Recipe(55,1,(56,1)));
        var b=Item(56,"b",null,Recipe(56,1,(55,1)));
        b.RuntimeData!.Item!.DroppedBy.Add(new(4,56,1,1,.3f,[]));
        var path=FieldSources.Trace(new WikiRepository([a,b]),a.RuntimeData!.Item!).Single();
        Assert.Equal(4,path.Source.NpcId);Assert.Equal(56,path.Via.Single());
    }
    [Fact]
    public void CommunityGuideOnlyAcceptsResolvedGearAndKeepsPersonalEdits(){
        var a=new FieldNotePack(1,"a","one","tip",["armor"]);
        var json=JsonSerializer.Serialize(a);
        Assert.Throws<InvalidDataException>(()=>FieldNotePack.Parse(json,"b",_=>true));
        Assert.Throws<InvalidDataException>(()=>FieldNotePack.Parse(json,"a",_=>false));
        var b=FieldNotePack.Parse(json,"a",_=>true) with {Text="shared"};
        var book=new FieldBook().WithNote(a,false).WithNote(b,true);
        Assert.Equal("tip",book.Personal["a"].Text);Assert.Equal("shared",book.Community["a"].Text);
        var store=new WorldDocument<FieldBook>(root,"fieldbook",()=>new(),null);
        store.SelectWorld("first");store.Commit(book with {Goal="a"});
        store.SelectWorld("second");Assert.Null(store.Value.Goal);
        store.SelectWorld("first");Assert.Equal("a",store.Value.Goal);Assert.Equal("armor",store.Value.Community["a"].Gear.Single());
    }
    [Fact]
    public void TeamJobsHaveExclusiveOwnerAndNoCrossTeamEdits(){
        var l=new TeamJobs();l.Register(1,"plan",["one","two"]);
        Assert.False(l.Change(0,"plan","one",8,TeamAction.Take));Assert.False(l.Change(2,"plan","one",8,TeamAction.Take));
        Assert.True(l.Change(1,"plan","one",8,TeamAction.Take));
        Assert.False(l.Change(1,"plan","one",9,TeamAction.Take));Assert.False(l.Change(1,"plan","one",9,TeamAction.Finish));
        Assert.True(l.Change(1,"plan","one",8,TeamAction.Finish));
        Assert.True(l.Read(1,"plan","one")!.Value.Done);
        Assert.True(l.Change(1,"plan","one",8,TeamAction.Reopen));Assert.False(l.Read(1,"plan","one")!.Value.Done);
        Assert.False(l.Change(1,"plan","one",9,TeamAction.Release));
        l.Register(1,"plan",["two"]);Assert.Null(l.Read(1,"plan","one"));
    }
}
