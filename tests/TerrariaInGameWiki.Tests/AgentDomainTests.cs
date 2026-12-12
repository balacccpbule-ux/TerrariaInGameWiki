using System.Net;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private AgentWorkspace Workspace(AiPlannerService service,AdventureStage stage=AdventureStage.PostMoonLord,bool gated=false)
    {
        var context=new AiContextSnapshot{WorldKey="world-A",Stage=stage,DefeatedMoonLord=!gated};
        return new(service.Agent,new AiPlanParser(service.Agent.Repo,service.Agent.Search),context,new(service.Agent.Repo,stage,gated));
    }
    private static JsonElement Do(AgentWorkspace w,string name,object args)=>AgentJson.Of(w.Execute(name,Args(args)));
    [Fact] public void KnownRealFactsAndIndirectSpoilersAreFilteredBeforeReturn()
    {
        var future=Item(4956,"天顶剑") with {Aliases=["终点之刃"],EnglishTitle="Zenith"};
        var wood=Item(3,"木材",null,Recipe(3,1,(4,2)));
        var data=wood.RuntimeData!.Item! with {UsedIn=[Recipe(4956,1,(3,1))],ShimmerTo=4956,
            DroppedBy=[new(398,3,1,1,1,["最高阶段"])],CraftedFrom=[new(1,3,1,[new(4,2,[])],[16],["靠近水"])]};
        wood=wood with {RuntimeData=new(Item:data),Summary="后面可以制作终点之刃。"};
        var books=new WikiRepository([wood,future,Item(4,"矿石"),new WikiEntry{Id="boss-final",Title="月球领主",Kind=WikiEntryKind.Boss,PrimaryIcon=new(WikiIconKind.Npc,398)},
            new WikiEntry{Id="station",Title="铁砧 / 铅砧",Kind=WikiEntryKind.Tile,PrimaryIcon=new(WikiIconKind.Tile,16)}]);
        using var ai=Assistant((_,_)=>throw new Exception(),books);
        var guarded=Workspace(ai,AdventureStage.PreBoss,true);
        var d=Do(guarded,"get_entry_details",new{entry="木材"});
        var recipe=d.GetProperty("crafted_from").GetProperty("items")[0];
        Assert.Equal("靠近水",recipe.GetProperty("conditions")[0].GetString());Assert.Equal("铁砧 / 铅砧",recipe.GetProperty("stations")[0].GetString());
        Assert.Equal(2,recipe.GetProperty("ingredients")[0].GetProperty("quantity").GetInt32());
        Assert.True(d.GetProperty("used_in").GetProperty("items")[0].TryGetProperty("hidden",out _));
        Assert.Equal(AgentSpoilers.Hidden,d.GetProperty("summary").GetString());
        foreach(var input in new[]{"天顶剑","终点之刃","item:4956","boss-final"})
            Assert.Equal(AgentSpoilers.Hidden,Do(guarded,"get_entry_details",new{entry=input}).GetProperty("error").GetString());
        var open=Do(Workspace(ai),"get_entry_details",new{entry="木材"});
        Assert.Equal("item:4956",open.GetProperty("used_in").GetProperty("items")[0].GetProperty("result").GetProperty("entry_id").GetString());
        Assert.Equal("boss-final",open.GetProperty("dropped_by").GetProperty("items")[0].GetProperty("npc").GetProperty("entry_id").GetString());
        Assert.Equal("item:4956",open.GetProperty("shimmer_to").GetProperty("entry_id").GetString());
    }
    [Fact] public void StageGateRedactsNotesRelationsAndProgressLabelsAndPagesHaveStableOffsets()
    {
        using var ai=Assistant((_,_)=>throw new Exception());
        var a=planner.AddNode("营地",0,0,note:"接下来击败月总");var b=planner.AddNode("天顶剑",10,0);planner.AddEdge(a.Id,b.Id);
        for(int i=0;i<5;i++)todos.AddCustomTask("任务"+i);
        var w=Workspace(ai,AdventureStage.PostMech,true);
        var state=Do(w,"get_planner_state",new{});
        Assert.Equal(1,state.GetProperty("nodes").GetProperty("items").GetArrayLength());
        Assert.Equal(AgentSpoilers.Hidden,state.GetProperty("nodes").GetProperty("items")[0].GetProperty("note").GetString());
        Assert.Empty(state.GetProperty("edges").GetProperty("items").EnumerateArray());
        var one=Do(w,"get_todo_tree",new{limit=2});var two=Do(w,"get_todo_tree",new{offset=one.GetProperty("next_offset").GetInt32(),limit=2});
        Assert.Equal("任务2",two.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal(5,Do(w,"get_todo_tree",new{}).GetProperty("items").GetArrayLength());
    }
    [Theory]
    [InlineData(AdventureStage.PreBoss,"克脑",true)][InlineData(AdventureStage.PostEye,"克脑",false)]
    [InlineData(AdventureStage.PostEvilBoss,"肉山",true)][InlineData(AdventureStage.PostSkeletron,"肉山",false)]
    [InlineData(AdventureStage.EarlyHardmode,"世纪之花",true)][InlineData(AdventureStage.PostMech,"世纪之花",false)]
    [InlineData(AdventureStage.PostPlantera,"Golem",false)][InlineData(AdventureStage.PostGolem,"天界四柱",true)]
    [InlineData(AdventureStage.PostMoonLord,"天界四柱",false)]
    public void AdventureBoundariesFilterKnownMilestones(AdventureStage stage,string phrase,bool hidden)=>
        Assert.Equal(hidden,new AgentSpoilers(repo,stage,stage!=AdventureStage.PostMoonLord).Mentions(phrase));

    [Fact] public void BoardToolsReadStagedNodesGuardCyclesAndRollbackAnInvalidBatch()
    {
        using var ai=Assistant((_,_)=>throw new Exception());var w=Workspace(ai);
        string board=Do(w,"create_planner_board",new{title="计划"}).GetProperty("board_id").GetString()!;
        Do(w,"rename_planner_board",new{board_id=board,title="新路线"});
        var added=Do(w,"add_planner_nodes",new{nodes=new[]{new{key="a",title="目标"},new{key="b",title="行动"}},relayout=true}).GetProperty("node_ids");
        string a=added.GetProperty("a").GetString()!,b=added.GetProperty("b").GetString()!;
        var link=Do(w,"connect_planner_edges",new{edges=new[]{new{from=b,to=a,style="Arrow"}}}).GetProperty("edge_ids")[0].GetString();
        Assert.True(Do(w,"connect_planner_edges",new{edges=new[]{new{from=a,to=b,style="Arrow"}}}).TryGetProperty("error",out _));
        var reverse=Do(w,"connect_planner_edges",new{edges=new[]{new{from=a,to=b,style="Plain"}}}).GetProperty("edge_ids")[0].GetString();
        Assert.True(Do(w,"update_planner_edge_style",new{edge_id=reverse,style="Arrow"}).TryGetProperty("error",out _));
        Assert.True(Do(w,"update_planner_edge_style",new{edge_id=link,style="Plain"}).GetProperty("changed").GetBoolean());
        Do(w,"update_planner_node",new{node_id=a,title="最终",scale=1.5,status="Done",note="笔记",x=300});
        var bad=Do(w,"add_planner_nodes",new{nodes=new[]{new{key="x",title="部分写"},new{key="x",title="无效重复"}}});
        Assert.True(bad.TryGetProperty("error",out _));
        var n=Do(w,"get_planner_state",new{}).GetProperty("nodes").GetProperty("items");
        Assert.Equal(2,n.GetArrayLength());Assert.Equal(1.5,n[0].GetProperty("scale").GetDouble());Assert.Equal("Done",n[0].GetProperty("status").GetString());
        var tree=Do(w,"generate_recipe_tree_on_board",new{entry="item:1",depth=2}).GetProperty("node_ids");
        Assert.True(tree.GetArrayLength()>1);
        var organized=Do(w,"organize_planner_to_todo",new{node_id=tree[0].GetString()});
        Assert.True(organized.GetProperty("subtasks").GetInt32()>0);
        Do(w,"relayout_planner_board",new{});Do(w,"switch_planner_board",new{board_id=planner.ActiveBoardId});
        Assert.Empty(planner.CurrentBoard.Nodes);Assert.Empty(todos.GetTasks());
    }
    [Fact] public void SubtaskEditingBookmarkTrailAndPageUseTheSameWorkingCopy()
    {
        using var ai=Assistant((_,_)=>throw new Exception());var w=Workspace(ai);
        var id=Do(w,"create_todo_tree",new{title="目标",steps=new[]{new{key="a",title="中间件"}}}).GetProperty("task_id").GetString();
        var rows=Do(w,"get_todo_tree",new{}).GetProperty("items");
        string parent=rows[1].GetProperty("id").GetString()!;
        Do(w,"add_todo_subtask",new{task_id=id,parent_id=parent,title="矿石",count=4});
        Do(w,"set_todo_completed",new{task_id=id,subtask_id=parent,completed=true});
        rows=Do(w,"get_todo_tree",new{}).GetProperty("items");
        Assert.True(rows[2].GetProperty("completed").GetBoolean());Assert.Equal(2,rows[2].GetProperty("depth").GetInt32());
        Do(w,"set_bookmark",new{entry="item:4",bookmarked=true});
        Do(w,"open_wiki_entry",new{entry="item:1",page="encyclopedia"});
        Do(w,"add_exploration_nodes",new{entries=new[]{"item:2","item:4"}});
        var combined=Do(w,"get_bookmarks_and_exploration",new{});
        Assert.Equal(1,combined.GetProperty("bookmarks").GetProperty("items").GetArrayLength());
        var trail=combined.GetProperty("exploration").GetProperty("items");
        Assert.Equal(trail[0].GetProperty("key").GetString(),trail[1].GetProperty("parent_key").GetString());
        Assert.Equal(trail[1].GetProperty("key").GetString(),trail[2].GetProperty("parent_key").GetString());
        Assert.Empty(ai.Agent.GetTrail().Nodes);Assert.Equal("closed",ai.Agent.GetPage().Page);
        Assert.Empty(ai.Agent.History.GetBookmarks());Assert.Equal(4,w.Changes().After.Count);
        Assert.True(Do(w,"run_command",new{command="unknown"}).TryGetProperty("error",out _));
    }
    [Fact] public async Task NavigationAndExplorationArePublishedTogetherAndUndoPreservesUnrelatedPlayerEdits()
    {
        int step=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++step==1?Calls(("open","open_wiki_entry",new{page="encyclopedia",entry="item:1"})):
            Reply("已准备好页面。")));
        var result=await ai.ChatAsync(Settings,"翻开百科",AiChatMode.PlannerPopup);
        Assert.True(result.Success,result.ErrorMessage);Assert.Equal("encyclopedia",ai.Agent.GetPage().Page);
        Assert.Equal("item:1",Assert.Single(ai.Agent.GetTrail().Nodes).EntryId);
        todos.AddCustomTask("玩家手动新增");string id=result.Agent!.Undo!.Id;
        Assert.True(ai.ForMode(AiChatMode.PlannerPopup).UndoAgentAction(id).Success);Assert.Empty(ai.Agent.GetTrail().Nodes);
        Assert.Equal("closed",ai.Agent.GetPage().Page);Assert.Equal("玩家手动新增",Assert.Single(todos.GetTasks()).Title);
    }
    [Fact] public async Task ConfirmationsDoNotCrossWorldAndEmptyCompletedListHasNoCard()
    {
        using var empty=Assistant((_,_)=>throw new InvalidOperationException());
        var w=Workspace(empty);Assert.False(Do(w,"clear_completed_todos",new{}).TryGetProperty("pending",out _));Assert.Empty(w.Pending);
        var task=todos.AddCustomTask("原世界");int round=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++round==1?Calls(("d","remove_todo_tasks",new{task_ids=new[]{task.Id}})):Reply("请确认")));
        var answer=await ai.ChatAsync(Settings,"删除",AiChatMode.FullK);var id=Assert.Single(answer.Agent!.Confirmations).Id;
        aiWorld="world-B";Assert.False(ai.ResolveAgentConfirmation(id,true).Success);
        Assert.Equal(task.Id,Assert.Single(todos.GetTasks()).Id);
    }
    [Theory][InlineData("delete_planner_board")][InlineData("clear_planner_board")][InlineData("remove_planner_nodes")]
    [InlineData("remove_planner_edges")][InlineData("remove_todo_tasks")]
    public void EveryDestructiveToolStagesOnlyOnExplicitConfirmation(string tool)
    {
        var a=planner.AddNode("甲",0,0);var b=planner.AddNode("乙",1,1);
        var edge=planner.AddEdge(b.Id,a.Id)!;var t=todos.AddCustomTask("备战");
        using var ai=Assistant((_,_)=>throw new Exception());var w=Workspace(ai);
        object args=tool switch {"remove_planner_nodes"=>new{node_ids=new[]{a.Id}},"remove_planner_edges"=>new{edge_ids=new[]{edge.Id}},
            "remove_todo_tasks"=>new{task_ids=new[]{t.Id}},_=>new{board_id=planner.ActiveBoardId}};
        Assert.True(Do(w,tool,args).GetProperty("pending").GetBoolean());Assert.Empty(w.Changes().After);
        var c=Assert.Single(w.Pending);w.Confirm(c);Assert.Single(w.Changes().After);
        Assert.Equal(2,planner.CurrentBoard.Nodes.Count);Assert.Single(todos.GetTasks());
    }
}
