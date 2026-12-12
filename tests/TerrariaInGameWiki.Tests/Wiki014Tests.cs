using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("Anvils","铁砧 / 铅砧")]
    [InlineData("AdamantiteForge","精金熔炉 / 钛金熔炉")]
    [InlineData("MythrilAnvil","秘银砧 / 山铜砧")]
    [InlineData("DemonAltar","恶魔祭坛 / 猩红祭坛")]
    [InlineData("WorkBenches","工作台")]
    [InlineData("Bottles","放置的瓶子")]
    public void CombinedStationStyleHasDisplayName(string key,string expected)=>
        Assert.Equal(expected,LocalizedLabels.Tile(key,true,true,16,null,true,key,["单个物品"]));
    [Fact] public void ModTilesPreferLocalizedMapThenPlacedItemThenTraceableFallback()
    {
        Assert.Equal("魔能平台",LocalizedLabels.Tile("MagicPlatform",false,true,550,"Example",true,"魔能平台",["物品"]));
        Assert.Equal("魔能木材",LocalizedLabels.Tile("MagicPlatform",false,true,550,"Example",true,"MagicPlatform",["魔能木材"]));
        Assert.Equal("Example · 制作站 #550",LocalizedLabels.Tile("MagicPlatform",false,true,550,"Example",true,null,["MagicPlatform"]));
        Assert.Equal("特殊掉落条件",LocalizedLabels.Condition("Conditions.Mod.Internal",null,true,"特殊掉落条件"));
        Assert.Equal("靠近微光",LocalizedLabels.Condition("Conditions.NearShimmer","Conditions.NearShimmer",true,"其他"));
        Assert.Equal("角色 #3",LocalizedLabels.Entity("Mods.X.Name","Foo","角色 #3",false,true));
    }
    [Theory][InlineData(false,false,KeywordAction.Preview)][InlineData(true,false,KeywordAction.Place)]
    [InlineData(false,true,KeywordAction.Encyclopedia)][InlineData(true,true,KeywordAction.Encyclopedia)]
    public void KeywordsUseWorkspaceAndCurrentModifier(bool planner,bool shift,KeywordAction expected)=>
        Assert.Equal(expected,WikiInteraction.Keyword(planner,shift));
    [Fact] public void KeyLabelSupportsNoBindingAndMultipleAssignedKeys()
    {
        Assert.Equal("未绑定",WikiInteraction.KeyLabel([]));Assert.Equal("F7 / Mouse4",WikiInteraction.KeyLabel(["F7","Mouse4","F7"]));
    }
    [Fact] public void ElevenNodeTerraBladeMenuSelectionPreservesAllFourLevels()
    {
        string[] labels=["泰拉刃","真永夜刃","真断钢剑","断裂英雄剑","永夜刃","力量之魂","恐惧之魂","视域之魂","断钢剑","叶绿锭","神圣锭"];
        int[] parent=[-1,0,0,0,1,1,1,1,2,2,8];
        var nodes=labels.Select((label,i)=>planner.AddNode(label,i*120,0)).ToArray();
        for(int i=1;i<nodes.Length;i++)planner.AddEdge(nodes[i].Id,nodes[parent[i]].Id);
        var extra=planner.AddNode("参考",0,30);planner.AddStyledEdge(extra.Id,nodes[0].Id,PlannerEdgeStyle.Plain);
        var ids=WikiInteraction.Upstream(planner.CurrentBoard,nodes[0].Id);
        Assert.Equal(11,ids.Count);
        var task=planner.OrganizeNodesToTodo(ids.ToArray())!;
        var rows=TodoTreeRow.Visible(task).ToArray();
        Assert.Equal(11,rows.Length);Assert.Equal(new[]{0,1,2,3},rows.Select(r=>r.Depth).Distinct().Order());
        Assert.False(rows.Single(r=>r.Goal.Title=="神圣锭").HasChildren);
        Assert.Equal(rows.Single(r=>r.Goal.Title=="断钢剑").Goal.Id,task.SubTasks.Single(s=>s.Title=="神圣锭").ParentSubTaskId);
    }
    [Fact] public void PlacingOneKeywordCommitsNodeAndOptionalParentEdgeInOneEvent()
    {
        var rootNode=planner.AddNode("目标",0,0,itemId:1);int changes=0;planner.Changed+=()=>changes++;
        var material=repo.ResolveLink(new(ItemId:4))!;
        var independent=planner.PlaceEntry(material,25,35);
        Assert.Empty(planner.CurrentBoard.Edges);
        var linked=planner.PlaceEntry(material,100,110,rootNode.Id);
        Assert.Equal(2,changes);var edge=Assert.Single(planner.CurrentBoard.Edges);
        Assert.Equal((linked.Id,rootNode.Id,PlannerEdgeStyle.Arrow),(edge.FromNodeId,edge.ToNodeId,edge.Style));
        Assert.Equal(material.Id,independent.LinkTarget!.EntryId);Assert.Equal(4,linked.ItemId);
    }

    [Fact] public void ShieldConsumesForeignEdgesUntilReleaseAndLeavesHealAndInspect()
    {
        string[] keys=["RecipeBrowser/ToggleRecipeBrowser","QuickHeal","TerrariaInGameWiki/InspectUnderCursor","MouseLeft"];
        var now=keys.ToDictionary(k=>k,_=>true);var pressed=new Dictionary<string,bool>(now);var up=new Dictionary<string,bool>();var old=new Dictionary<string,bool>();
        var filter=new WikiInputFilter();filter.Apply(now,pressed,up,old,true,false);
        Assert.False(now[keys[0]]);Assert.False(pressed["MouseLeft"]);Assert.True(now["QuickHeal"]);Assert.True(now[keys[2]]);
        now[keys[0]]=true;pressed[keys[0]]=true;filter.Apply(now,pressed,up,old,false,false);Assert.False(pressed[keys[0]]);
        up[keys[0]]=true;filter.Apply(now,pressed,up,old,false,false);Assert.False(up[keys[0]]);
        now[keys[0]]=true;pressed[keys[0]]=true;filter.Apply(now,pressed,up,old,false,false);Assert.True(pressed[keys[0]]);
        filter.Apply(now,pressed,up,old,true,true);Assert.False(now["QuickHeal"]);Assert.False(now[keys[2]]);
    }

    [Fact] public void PointerShieldHoldsCaptureAcrossDragCloseAndReleaseThenAllowsNextOutsideClick()
    {
        var shield=new WikiPointerShield();
        Assert.True(shield.Update(hit:true,pressed:true));
        Assert.True(shield.Active);Assert.True(shield.Captured);

        Assert.True(shield.Update(hit:false,pressed:true));
        Assert.True(shield.Active);Assert.True(shield.Captured);

        Assert.True(shield.Update(hit:false,pressed:false));
        Assert.True(shield.Active);Assert.False(shield.Captured);

        Assert.False(shield.Update(hit:false,pressed:true));
        Assert.False(shield.Active);Assert.False(shield.Captured);

        Assert.True(shield.Update(hit:true,pressed:true));
        shield.Clear();
        Assert.False(shield.Active);Assert.False(shield.Captured);
    }

    [Fact] public void TypingWithoutPointerShieldBlocksKeyboardTriggersButPreservesOutsidePointerClicks()
    {
        string[] keys=["MouseLeft","MouseRight","SmartInteract","QuickHeal","Inventory","RecipeBrowser/Toggle","TerrariaInGameWiki/InspectUnderCursor"];
        var now=keys.ToDictionary(k=>k,_=>true);
        var pressed=new Dictionary<string,bool>(now);
        var up=new Dictionary<string,bool>();
        var old=new Dictionary<string,bool>();
        var filter=new WikiInputFilter();

        filter.Apply(now,pressed,up,old,shield:false,typing:true);

        Assert.True(now["MouseLeft"]);Assert.True(pressed["MouseLeft"]);
        Assert.True(now["MouseRight"]);Assert.True(pressed["MouseRight"]);
        Assert.True(now["SmartInteract"]);Assert.True(pressed["SmartInteract"]);
        Assert.False(now["QuickHeal"]);
        Assert.False(now["Inventory"]);
        Assert.False(now["RecipeBrowser/Toggle"]);
        Assert.False(now["TerrariaInGameWiki/InspectUnderCursor"]);
    }

    [Fact] public void GuardedVanillaLayersMatchInteractiveDrawLayersOnly()
    {
        string[] guarded=[
            "Vanilla: Inventory",
            "Vanilla: Hotbar",
            "Vanilla: Builder Accessories Bar",
            "Vanilla: Info Accessories Bar",
            "Vanilla: Radial Hotbars",
            "Vanilla: Settings Button",
            "Vanilla: Map / Minimap",
            "Vanilla: NPC / Sign Dialog",
            "Vanilla: Hair Window",
            "Vanilla: Dresser Window"
        ];
        foreach(var layer in guarded)
            Assert.True(WikiPointerShield.IsGuardedVanillaLayer(layer),layer);

        var shield=new WikiPointerShield();
        Assert.True(shield.ShouldGuardLayer("Vanilla: Inventory",inGameMenu:false,hitNow:true));
        Assert.False(shield.ShouldGuardLayer("Vanilla: Inventory",inGameMenu:true,hitNow:true));
        Assert.False(shield.ShouldGuardLayer("Vanilla: Inventory",inGameMenu:false,hitNow:false));
        Assert.False(WikiPointerShield.IsGuardedVanillaLayer("Vanilla: Cursor"));
        Assert.False(WikiPointerShield.IsGuardedVanillaLayer("Vanilla: Player Chat"));
    }
}
