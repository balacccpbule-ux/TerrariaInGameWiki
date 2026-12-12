using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static HttpResponseMessage Calls(params (string Id,string Name,object Args)[] calls)=>new(HttpStatusCode.OK){
        Content=new StringContent(JsonSerializer.Serialize(new{choices=new[]{new{message=new{role="assistant",content=(string?)null,
            tool_calls=calls.Select(c=>new{id=c.Id,type="function",function=new{name=c.Name,arguments=JsonSerializer.Serialize(c.Args)}})}}}}),Encoding.UTF8,"application/json")};
    private static JsonElement Args(object value)=>JsonSerializer.SerializeToElement(value);
    private static JsonElement Output(JsonElement body,string id)
    {
        var message=body.GetProperty("messages").EnumerateArray().Last(e=>e.GetProperty("role").GetString()=="tool" && e.GetProperty("tool_call_id").GetString()==id);
        return JsonDocument.Parse(message.GetProperty("content").GetString()!).RootElement.Clone();
    }
    [Fact] public async Task ManagedLoopReadsOwnWritesAndCommitsOneUndoableCrossDomainTurn()
    {
        int i=0;int originalCount=planner.Boards.Count;string? boardId=null;slots.Add((4,3));
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var b=doc.RootElement;
            Assert.Equal("auto",b.GetProperty("tool_choice").GetString());
            Assert.Contains(b.GetProperty("tools").EnumerateArray(),t=>t.GetProperty("function").GetProperty("name").GetString()=="get_entry_details");
            Assert.Equal(originalCount,planner.Boards.Count);Assert.Empty(todos.GetTasks());
            switch(++i){
                case 1:return Calls(("b","create_planner_board",new{title="装备进度"}),
                    ("t","create_todo_tree",new{title="备战",steps=new[]{new{key="a",title="矿石",parent_key=""},new{key="b",title="下矿",parent_key="a"}}}),
                    ("i","check_inventory_items",new{items=new[]{new{entry="item:4",count=7}}}));
                case 2:
                    boardId=Output(b,"b").GetProperty("board_id").GetString();
                    var stock=Output(b,"i").GetProperty("items")[0];
                    Assert.Equal(JsonValueKind.Null,stock.GetProperty("missing").ValueKind);
                    Assert.Equal(4,stock.GetProperty("unconfirmed").GetInt32());
                    return Calls(("n","add_planner_nodes",new{board_id=boardId,nodes=new[]{new{key="g",title="装备目标"},new{key="m",title="矿石"}} ,
                        edges=new[]{new{from="m",to="g",style="Arrow"}}}),("r","get_todo_tree",new{}));
                case 3:
                    Assert.Equal(3,Output(b,"r").GetProperty("items").GetArrayLength());
                    Assert.Equal(2,Output(b,"r").GetProperty("items")[2].GetProperty("depth").GetInt32());
                    return Calls(("s","get_planner_state",new{board_id=boardId}));
                default:
                    Assert.Equal(2,Output(b,"s").GetProperty("nodes").GetProperty("items").GetArrayLength());
                    Assert.Equal(1,Output(b,"s").GetProperty("edges").GetProperty("items").GetArrayLength());return Reply("路线已整理。");
            }});
        var turn=await ai.ChatAsync(Settings,"按计划备战",AiChatMode.FullK);
        Assert.True(turn.Success,turn.ErrorMessage);Assert.Equal(4,i);Assert.Equal(boardId,planner.ActiveBoardId);
        Assert.Single(todos.GetTasks());var batch=turn.Agent!.Undo!;Assert.Equal(6,turn.Agent.ExecutedActions.Count);
        Assert.Equal(batch.Id,ai.GetActiveSession()!.Messages[^1].Agent!.Undo!.Id);
        Assert.True(ai.UndoAgentAction(batch.Id).Success);Assert.True(ai.UndoAgentAction(batch.Id).Success);
        Assert.Empty(todos.GetTasks());Assert.Equal(originalCount,planner.Boards.Count);
        using var reopened=Assistant((_,_)=>throw new Exception());Assert.True(reopened.GetActiveSession()!.Messages[^1].Agent!.Undo!.Undone);
    }
    [Theory][InlineData("cancel")][InlineData("world")][InlineData("session")][InlineData("network")][InlineData("manual")]
    public async Task FailedOrInterruptedToolLoopDoesNotPublishStagedWrites(string mode)
    {
        int i=0;var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var ai=Assistant(async(_,ct)=>{
            if(++i==1)return Calls(("b","create_planner_board",new{title="临时板"}),("t","create_todo_tree",new{title="临时待办"}));
            started.SetResult();await release.Task;
            if(mode=="network")throw new HttpRequestException();
            return Reply("答复");});
        using var cancel=new CancellationTokenSource();var pending=ai.ChatAsync(Settings,"试试",AiChatMode.PlannerPopup,cancellationToken:cancel.Token);
        await started.Task;
        if(mode=="cancel")cancel.Cancel();
        if(mode=="world"){ai.WorldChanged();aiWorld="另一世界";}
        if(mode=="session")ai.ForMode(AiChatMode.PlannerPopup).ClearPortable();
        if(mode=="manual")planner.AddNode("玩家亲手写的",1,2);
        release.SetResult();var r=await pending;
        Assert.False(r.Success);Assert.Single(planner.Boards);Assert.Empty(todos.GetTasks());
        if(mode=="manual")Assert.Equal("玩家亲手写的",Assert.Single(planner.CurrentBoard.Nodes).Title);
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task FallbackRequiresExplicitUnsupportedToolsAndDropsPendingWork(bool unsupported)
    {
        int i=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var b=doc.RootElement;
            switch(++i){
                case 1:return Calls(("t","create_todo_tree",new{title="暂存"}));
                case 2:return new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent(unsupported?"model does not support tools":"invalid tool argument")};
                default:Assert.False(b.TryGetProperty("tools",out _));Assert.DoesNotContain("tool_call_id",b.GetRawText());
                    return Reply("请预览。"+PlanJson);
            }});
        var turn=await ai.ChatAsync(Settings,"生成",AiChatMode.MinimalL);
        Assert.Equal(unsupported,turn.Success);Assert.Equal(unsupported?3:2,i);
        Assert.Equal(unsupported,turn.Proposal!=null);Assert.Null(turn.Agent);Assert.Empty(todos.GetTasks());
    }
    [Fact] public async Task DuplicateCallForcesFinalAnswerWithoutRepeatingWrite()
    {
        int i=0;using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(++i<=2)return Calls(("r"+i,"create_todo_tree",new{title="唯一条目"}));
            Assert.Equal("none",json.RootElement.GetProperty("tool_choice").GetString());return Reply("完成");});
        var r=await ai.ChatAsync(Settings,"记录",AiChatMode.FullK);Assert.True(r.Success,r.ErrorMessage);Assert.Single(todos.GetTasks());
    }
    [Fact] public async Task ContradictoryUndoRefusesAllDomainsAndUnrelatedEditsArePreserved()
    {
        int calls=0;using var ai=Assistant((_,_)=>Task.FromResult(++calls==1?Calls(("n","create_planner_board",new{title="AI"}),
            ("t","create_todo_tree",new{title="AI待办"})):Reply("完成")));
        var turn=await ai.ChatAsync(Settings,"生成",AiChatMode.FullK);var batch=turn.Agent!.Undo!;
        aiWorld="world-B";Assert.False(ai.UndoAgentAction(batch.Id).Success);aiWorld="world-A";
        ai.Agent.History.ToggleBookmark("item:4");planner.AddNode("玩家",0,0);
        var result=ai.UndoAgentAction(batch.Id);Assert.False(result.Success);Assert.Contains("规划板",result.Message);
        Assert.Single(todos.GetTasks());Assert.True(ai.Agent.History.IsBookmarked("item:4"));
    }
    [Fact] public async Task DestructiveCardIsBoundToExactCompletedIdsAndHasItsOwnUndo()
    {
        var old=todos.AddCustomTask("已完成");todos.ToggleTaskCompleted(old.Id);
        var other=todos.AddCustomTask("后来完成");int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++calls==1?Calls(("d","clear_completed_todos",new{})):Reply("请确认")));
        var turn=await ai.ChatAsync(Settings,"清理",AiChatMode.FullK);var c=Assert.Single(turn.Agent!.Confirmations);
        Assert.Null(turn.Agent.Undo);Assert.Contains("已完成",c.Description);Assert.Equal(2,todos.GetTasks().Count);
        todos.ToggleTaskCompleted(other.Id);
        using var reopened=Assistant((_,_)=>throw new Exception());
        Assert.True(reopened.ResolveAgentConfirmation(c.Id,true).Success);Assert.True(reopened.ResolveAgentConfirmation(c.Id,true).Success);
        Assert.Equal(other.Id,Assert.Single(todos.GetTasks()).Id);
        var confirmed=Assert.Single(reopened.GetActiveSession()!.Messages[^1].Agent!.Confirmations);
        Assert.Equal(AiConfirmationState.Confirmed,confirmed.State);
        Assert.True(reopened.UndoAgentAction(confirmed.Undo!.Id).Success);Assert.Equal(2,todos.GetTasks().Count);
    }
    [Fact] public async Task ChangedDeleteTargetCanBeIgnoredButNeverDeletedSilently()
    {
        var n=planner.AddNode("原节点",0,0);int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("d","remove_planner_nodes",new{node_ids=new[]{n.Id}})):Reply("请确认")));
        var r=await ai.ChatAsync(Settings,"删除",AiChatMode.FullK);var c=Assert.Single(r.Agent!.Confirmations);
        planner.UpdateNode(n.Id,title:"编辑后");
        Assert.False(ai.ResolveAgentConfirmation(c.Id,true).Success);Assert.Single(planner.CurrentBoard.Nodes);
        Assert.True(ai.ResolveAgentConfirmation(c.Id,false).Success);
        Assert.True(ai.ResolveAgentConfirmation(c.Id,true).Success);Assert.Single(planner.CurrentBoard.Nodes);
        Assert.Equal(AiConfirmationState.Ignored,ai.GetActiveSession()!.Messages[^1].Agent!.Confirmations[0].State);
    }
}
