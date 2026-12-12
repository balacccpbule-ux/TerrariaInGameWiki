using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Fact]
    public void NestedCompletionUndoAndCollapseSurviveReloadAndRemoval()
    {
        var nodes=Enumerable.Range(0,5).Select(i=>planner.AddNode("step"+i,i,0)).ToArray();
        for(int i=1;i<nodes.Length;i++)planner.AddEdge(nodes[i].Id,nodes[i-1].Id);
        var task=planner.OrganizeNodesToTodo(nodes.Select(n=>n.Id).ToArray())!;
        var ids=task.SubTasks.Select(s=>s.Id).ToArray();
        todos.ToggleSubTaskCompleted(task.Id,ids[3]);
        todos.ToggleSubTaskCompleted(task.Id,ids[1]);
        todos.ToggleSubTaskCompleted(task.Id,ids[0]);
        todos.ToggleTaskCompleted(task.Id);
        todos.ToggleSubTaskCollapsed(task.Id,ids[1]);
        todos.ToggleTaskCollapsed(task.Id);
        todos.SelectWorld("world-A");
        var loaded=Assert.Single(todos.GetTasks());
        Assert.True(loaded.IsCollapsed);Assert.True(loaded.SubTasks[1].IsCollapsed);
        todos.ToggleTaskCompleted(task.Id);
        todos.ToggleSubTaskCompleted(task.Id,ids[0]);
        Assert.Equal(new[]{false,true,true,true},todos.GetTasks()[0].SubTasks.Select(s=>s.IsCompleted));
        todos.ToggleSubTaskCompleted(task.Id,ids[1]);
        Assert.Equal(new[]{false,false,false,true},todos.GetTasks()[0].SubTasks.Select(s=>s.IsCompleted));
        int events=0;todos.Changed+=()=>events++;
        Assert.True(todos.RemoveSubTask(task.Id,ids[1]));
        var after=todos.GetTasks()[0];
        Assert.Equal(1,events); Assert.Equal(ids[0],after.SubTasks[1].ParentSubTaskId);
        Assert.Equal(new[]{1,2,3},after.SubTasks.Select(s=>s.Depth));
        Assert.True(after.SubTasks[^1].IsCompleted);
        Assert.False(todos.ToggleSubTaskCollapsed(task.Id,"unknown"));
    }
    [Fact]
    public void OuterUndoRestoresInnerUndoMemoryAfterInterveningClicks()
    {
        var nodes=Enumerable.Range(0,4).Select(i=>planner.AddNode("n"+i,i,0)).ToArray();
        for(int i=1;i<nodes.Length;i++)planner.AddEdge(nodes[i].Id,nodes[i-1].Id);
        var task=planner.OrganizeNodesToTodo(nodes.Select(n=>n.Id).ToArray())!;
        string branch=task.SubTasks[0].Id,inner=task.SubTasks[1].Id;
        todos.ToggleSubTaskCompleted(task.Id,inner);
        todos.ToggleSubTaskCompleted(task.Id,branch);
        todos.ToggleTaskCompleted(task.Id);
        todos.ToggleSubTaskCompleted(task.Id,branch);
        todos.ToggleSubTaskCompleted(task.Id,inner);
        todos.SelectWorld("world-A");
        todos.ToggleTaskCompleted(task.Id);
        todos.ToggleSubTaskCompleted(task.Id,branch);
        todos.ToggleSubTaskCompleted(task.Id,inner);
        Assert.All(todos.GetTasks()[0].SubTasks,s=>Assert.False(s.IsCompleted));
    }

    [Fact]
    public void AnAttachedLeafStaysUnderItsParentWhenTheOtherNodesFormACycle()
    {
        var leaf=planner.AddNode("材料",0,0);var a=planner.AddNode("一步",20,0);var b=planner.AddNode("二步",30,0);
        planner.AddEdge(leaf.Id,a.Id);planner.AddEdge(a.Id,b.Id);planner.AddEdge(b.Id,a.Id);
        var t=planner.OrganizeNodesToTodo([leaf.Id,a.Id,b.Id])!;
        Assert.Single(t.SubTasks,s=>s.ParentSubTaskId is null);
        Assert.Equal(t.SubTasks.Single(s=>s.Title=="一步").Id,t.SubTasks.Single(s=>s.Title=="材料").ParentSubTaskId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"depth\":0}")]
    [InlineData("{\"depth\":-6}")]
    public void LegacyFlatChildrenHaveSafeDefaults(string fields)
    {
        var json=fields.Replace("{","{\"title\":\"test\"," ).Replace(",}","}");
        var s=JsonSerializer.Deserialize<TodoSubTask>(json,WikiBundles.Json)!;
        Assert.Equal(1,s.Depth);Assert.Null(s.ParentSubTaskId);Assert.False(s.IsCollapsed);
    }

    [Fact]
    public async Task FlatTopLevelTodoParentsBecomeOneTreeWithScopedSubtaskKeys()
    {
        using var svc=Assistant((_,_)=>Task.FromResult(Reply("""
            {"todos":[{"key":"mat","parent_key":"upgrade","title":"材料","sub_tasks":[{"key":"s","title":"采矿"}]},
            {"key":"upgrade","parent_key":"goal","title":"升级","sub_tasks":[{"key":"s","title":"找工匠"}]},
            {"key":"goal","title":"目标","sub_tasks":[{"key":"s","title":"准备"}]},{"key":"independent","title":"独立行动"}]}
            """)));
        var turn=await svc.ChatAsync(Settings,"规划",AiChatMode.FullK);
        Assert.Equal(2,turn.Proposal!.Todos.Count);
        svc.ApplyProposal(turn.Proposal,false,true);
        var main=todos.GetTasks().Single(t=>t.Title=="目标");
        Assert.Equal(new[]{"准备","升级","找工匠","材料","采矿"},main.SubTasks.Select(x=>x.Title));
        Assert.Equal(new[]{1,1,2,2,3},main.SubTasks.Select(x=>x.Depth));
        Assert.Equal(main.SubTasks[3].Id,main.SubTasks[4].ParentSubTaskId);
    }

    [Fact]
    public async Task NestedAndFlatAiStepsShareTheSamePersistedTree()
    {
        using var svc=Assistant((_,_)=>Task.FromResult(Reply("""
            {"todos":[{"title":"任务","sub_tasks":[{"title":"木材","key":"a","sub_tasks":[{"title":"矿石","key":"b"}]},{"title":"活动","parent_key":"b"},{"title":"孤立","parent_key":"bad"}]}]}
            """)));
        var reply=await svc.ChatAsync(Settings,"确认规划",AiChatMode.FullK);
        var t=reply.Proposal!.Todos.Single();
        Assert.Equal(new[]{1,2,3,1},t.SubTasks.Select(s=>s.Depth));
        svc.ApplyProposal(reply.Proposal,false,true);
        var children=todos.GetTasks()[0].SubTasks;
        Assert.Equal(children[1].Id,children[2].ParentSubTaskId);
        Assert.Equal(4,children[1].TargetItemId);
        var saved=svc.GetActiveSession()!.Messages[^1];
        Assert.Equal(reply.Proposal.ProposalId,saved.Proposal!.ProposalId);
        Assert.Equal(AiApplyStatus.Applied,saved.ApplyResult!.TodoStatus);
    }
}
