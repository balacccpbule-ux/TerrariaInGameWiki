using Xunit;
namespace TerrariaInGameWiki.Tests;

public class EntityRelationTests
{
    private readonly Dictionary<string,WikiEntry> entries=new();
    private readonly EntityRelationService relations;

    private void Item(int id,string name,List<WikiRecipe>? recipes=null,List<int>? shimmer=null,List<WikiDrop>? drops=null)
    {
        entries[name]=new WikiEntry{Id="item:"+id,Title=name,Kind=WikiEntryKind.Item,PrimaryIcon=new(WikiIconKind.Item,id),
            RuntimeData=new(Item:new(id,"Terraria",0,"",0,0,0,0,0,0,[],recipes??[],[],shimmer??[],null,drops??[]))};
    }
    private void Npc(int id,string name,List<WikiDrop> drops)
    {
        entries[name]=new WikiEntry{Id="npc:"+id,Title=name,Kind=WikiEntryKind.Boss,PrimaryIcon=new(WikiIconKind.Npc,id),
            RuntimeData=new(Npc:new(id,"Terraria",100,0,0,0,true,false,drops,[]))};
    }
    public EntityRelationTests()
    {
        var bag=new WikiDrop(50,3318,1,1,1,["专家"]);
        Item(757,"泰拉刃",[new(100,757,1,[new(675,1,[]),new(674,1,[]),new(1570,1,[])],[134],[])]);
        Item(675,"真永夜刃",[new(98,675,1,[new(548,20,[])],[],[])]);
        Item(674,"真断钢剑"); Item(1570,"断裂英雄剑"); Item(548,"力量之魂"); Item(121,"火山"); Item(190,"草剑");
        Item(525,"秘银砧"); Item(1220,"山铜砧"); Item(134,"只与图格同号");
        entries["制作图格"]=new(){Id="tile:134",Title="制作图格",Kind=WikiEntryKind.Tile,
            RuntimeData=new(Tile:new(134,"Terraria",[525,1220]))};
        entries["装饰总览"]=new(){Id="wiki:铁砧",Title="秘银砧",Kind=WikiEntryKind.Other,PrimaryIcon=new(WikiIconKind.Item,525)};
        Item(22,"铁锭"); Item(704,"铅锭");
        Item(10001,"测试物品",[new(99,10001,1,[new(22,1,[704])],[],[])],[190]);
        Npc(50,"史莱姆王",[bag]); Npc(262,"世纪之花",[]);
        Item(3318,"史莱姆王宝藏袋",drops:[bag]);
        Item(3090,"皇家凝胶");
        relations=new(new WikiRepository(entries.Values));
    }

    [Theory]
    [InlineData("泰拉刃","真永夜刃",EntityRelationKind.DirectIngredient)]
    [InlineData("泰拉刃","真断钢剑",EntityRelationKind.DirectIngredient)]
    [InlineData("泰拉刃","断裂英雄剑",EntityRelationKind.DirectIngredient)]
    [InlineData("泰拉刃","秘银砧",EntityRelationKind.CraftingStation)]
    [InlineData("泰拉刃","山铜砧",EntityRelationKind.CraftingStation)]
    [InlineData("泰拉刃","制作图格",EntityRelationKind.CraftingStation)]
    [InlineData("泰拉刃","火山",EntityRelationKind.None)]
    [InlineData("泰拉刃","草剑",EntityRelationKind.None)]
    [InlineData("泰拉刃","力量之魂",EntityRelationKind.None)]
    [InlineData("泰拉刃","装饰总览",EntityRelationKind.None)]
    [InlineData("泰拉刃","只与图格同号",EntityRelationKind.None)]
    [InlineData("泰拉刃","泰拉刃",EntityRelationKind.None)]
    [InlineData("测试物品","铁锭",EntityRelationKind.DirectIngredient)]
    [InlineData("测试物品","铅锭",EntityRelationKind.DirectIngredient)]
    [InlineData("测试物品","草剑",EntityRelationKind.ShimmerInput)]
    [InlineData("史莱姆王","史莱姆王宝藏袋",EntityRelationKind.NpcDrop)]
    [InlineData("史莱姆王宝藏袋","史莱姆王",EntityRelationKind.DroppedBy)]
    [InlineData("史莱姆王","皇家凝胶",EntityRelationKind.None)]
    [InlineData("世纪之花","断裂英雄剑",EntityRelationKind.None)]
    public void OnlyRecognizesCurrentDirectGameRules(string parent,string child,EntityRelationKind expected)
    {
        var result=relations.EvaluateDirectDependency(entries[parent],entries[child]);
        Assert.Equal(expected,result.Kind);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        if(expected is EntityRelationKind.NpcDrop or EntityRelationKind.DroppedBy) Assert.Contains("专家",result.Reason);
    }

    [Fact]
    public void NewlyRegisteredDirectDropIsRecognizedWithoutSpecialCasingVanilla()
    {
        var gel=entries["皇家凝胶"];
        var slime=entries["史莱姆王"];
        var rule=new WikiDrop(50,3090,1,1,.25f,["测试模组条件"]);
        var changed=slime with {RuntimeData=new(Npc:slime.RuntimeData!.Npc! with {Drops=[rule]})};
        var modded=new EntityRelationService(new WikiRepository([changed,gel]));
        var result=modded.EvaluateDirectDependency(slime,gel);
        Assert.Equal(EntityRelationKind.NpcDrop,result.Kind);
        Assert.Contains("测试模组条件",result.Reason);
    }

    [Fact]
    public void SelectsProvenParentOtherwiseCreatesRoot()
    {
        (string Key,WikiEntry Entry)[] nodes=[("older",entries["真永夜刃"]),("focus",entries["泰拉刃"]),
            ("newer",entries["真永夜刃"]),("self",entries["力量之魂"])];
        Assert.Equal("newer",relations.ResolveAutoParentKey(entries["力量之魂"],nodes,"focus"));
        Assert.Equal("older",relations.ResolveAutoParentKey(entries["力量之魂"],nodes,"older"));
        Assert.Equal("focus",relations.ResolveAutoParentKey(entries["断裂英雄剑"],nodes,null));
        Assert.Null(relations.ResolveAutoParentKey(entries["草剑"],nodes,"focus"));
        var foreign=entries["真永夜刃"] with {Id="removed:old"};
        Assert.Equal(EntityRelationKind.None,relations.EvaluateDirectDependency(foreign,entries["力量之魂"]).Kind);
    }
}
