using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("制作规划树")]
    [InlineData("zhizuoguihuashu")]
    public async Task BoardFollowupAppliesPreviousProposalOnlyOnce(string command)
    {
        int requests=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++requests==1?Reply(PlanJson):Reply("写完了")));
        var draft=await ai.ChatAsync(Settings,"推荐方案",AiChatMode.FullK);
        var plan=Assert.IsType<AiPlanProposal>(draft.Proposal);
        var response=await ai.ChatAsync(Settings,command,AiChatMode.FullK);
        Assert.True(response.Success,response.ErrorMessage);
        var board=Assert.Single(planner.Boards,b=>b.Id==plan.ProposalId);
        Assert.Equal(plan.Nodes.Count,board.Nodes.Count);
        Assert.Empty(todos.GetTasks());
        Assert.Equal(1,requests);
        var history=ai.GetActiveSession()!.Messages;
        Assert.Equal(board.Id,history[1].ApplyResult?.CreatedBoardId);
        Assert.True(ai.ApplyProposal(plan,true,false).BoardStatus==AiApplyStatus.Applied);
        Assert.Equal(2,planner.Boards.Count);
        Assert.True(ai.UndoAgentAction(response.Agent!.Undo!.Id).Success);
        Assert.Single(planner.Boards);
    }

    [Fact]
    public void ReflowAndNewRepliesPreserveTheReadingAnchorUnlessFollowingLatest()
    {
        var old=Enumerable.Range(0,14).Select(i=>(i,i*100f)).ToArray();
        var resized=Enumerable.Range(0,16).Select(i=>(i,i*125f)).ToArray();
        var reading=ChatReadingPosition.Capture(old,328,false,false,false,-1);
        Assert.Equal(403,reading.Restore(resized,2000));
        Assert.Equal(2000,ChatReadingPosition.Capture(old,328,false,true,false,-1).Restore(resized,2000));
        Assert.Equal(2000,ChatReadingPosition.Capture(old,1300,true,false,false,-1).Restore(resized,2000));
        Assert.Equal(1625,ChatReadingPosition.Capture(old,1300,true,false,true,-1).Restore(resized,2000));
        Assert.Equal(306,ChatReadingPosition.Capture([],0,true,false,false,306).Restore(resized,2000));
    }

    [Fact]
    public async Task CameraAndViewingAnotherBoardDoNotInvalidateContentUndo()
    {
        var target=planner.CreateBoard("目标",switchTo:false);
        var other=planner.CreateBoard("稍后查看",switchTo:false);
        int requests=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++requests==1?
            Calls(("edit","add_planner_nodes",new{board_id=target.Id,nodes=new[]{new{title="材料",key="a",note="先收集十个"}}})):
            Reply("完成")));
        var answer=await ai.ChatAsync(Settings,"请在规划板添加材料和备注",AiChatMode.FullK);
        var delta=Assert.Single(answer.Agent!.Boards);
        Assert.Equal(target.Id,delta.BoardId);Assert.Equal(1,delta.NotesWritten);Assert.Equal(1,delta.NodesAdded);
        planner.SwitchBoard(target.Id);planner.SetViewport(135,241,0.75f);
        planner.SwitchBoard(other.Id);
        Assert.True(ai.UndoAgentAction(answer.Agent.Undo!.Id).Success);
        Assert.Equal(other.Id,planner.ActiveBoardId);
        var restored=Assert.Single(planner.Boards,b=>b.Id==target.Id);
        Assert.Empty(restored.Nodes);Assert.Equal(0.75f,restored.Zoom);
    }

    [Fact]
    public async Task OldReceiptIdentifiesOnlyTheBoardWhoseSwitchMatchesTheSavedHash()
    {
        var created=planner.CreateBoard("旧路线",switchTo:false);
        int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?
            Calls(("switch","switch_planner_board",new{board_id=created.Id})):Reply("切换完成")));
        var answer=await ai.ChatAsync(Settings,"切到旧路线",AiChatMode.FullK);
        var old=answer.Agent! with {Boards=[]};
        var change=Assert.Single(AgentWorkspace.ReceiptBoards(old));
        Assert.Equal(created.Id,change.BoardId);Assert.True(change.Switched);Assert.Empty(change.NodeIds);
        Assert.Contains("内容未变",change.Describe());
        var domains=old.Undo!.Domains.ToDictionary(x=>x.Key,x=>x.Value with {AfterHash="unknown"});
        Assert.Empty(AgentWorkspace.ReceiptBoards(old with {Undo=old.Undo with {Domains=domains}}));
    }

    [Theory]
    [InlineData("怎么没看见新规划板")]
    [InlineData("nigaidaonale,womeikanchulaiyourenghebianhua")]
    [InlineData("不要再生成规划树")]
    public async Task BoardInspectionLeavesPagesAndPlayerDataAlone(string question)
    {
        int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(
            ("todo","create_todo_tree",new{title="误写"}),
            ("page","open_wiki_entry",new{page="planner"}),
            ("board","create_planner_board",new{title="误建"})):Reply("已核对")));
        var answer=await ai.ChatAsync(Settings,question,AiChatMode.FullK);
        Assert.True(answer.Success);Assert.Single(planner.Boards);Assert.Empty(todos.GetTasks());
        Assert.Null(answer.Agent?.Undo);Assert.Equal("closed",ai.Agent.GetPage().Page);
    }

    [Fact]
    public async Task RequestForNotesDiscardsEvenAConnectedTreeWithoutNotes()
    {
        int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("write","add_planner_nodes",
            new{nodes=new[]{new{title="目标",key="a",parent_key=""},new{title="材料",key="b",parent_key="a"}}})):Reply("备注已写好")));
        var result=await ai.ChatAsync(Settings,"生成规划树，写好备注",AiChatMode.FullK);
        Assert.Contains("未写入",result.AssistantText);
        Assert.Empty(planner.CurrentBoard.Nodes);Assert.Null(result.Agent?.Undo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TreeRequestVerifiesContentBeforeTrustingProvider(bool corrected)
    {
        int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++calls switch {
            1=>Calls(("wrong","create_todo_tree",new{title="错误目的地"})),
            3 when corrected=>Calls(("write","add_planner_nodes",new{nodes=new[]{new{title="目标",key="a",parent_key=""},new{title="材料",key="b",parent_key="a"}}})),
            _=>Reply("已经做好了")}));
        var answer=await ai.ChatAsync(Settings,"帮我制作装备规划树",AiChatMode.FullK);
        Assert.True(answer.Success,answer.ErrorMessage);
        Assert.Empty(todos.GetTasks());
        Assert.Equal(corrected?2:0,planner.CurrentBoard.Nodes.Count);
        if(!corrected)Assert.Contains("未写入",answer.AssistantText);
        else Assert.NotNull(answer.Agent?.Undo);
    }
}
