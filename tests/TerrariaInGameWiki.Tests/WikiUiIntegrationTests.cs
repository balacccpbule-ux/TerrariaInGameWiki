using System.Net;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(false,false,2)]
    [InlineData(false,true,2)]
    [InlineData(true,false,4)]
    public async Task RegenerationPreservesFailedAndAlreadyAppliedAnswers(bool apply,bool fail,int expected)
    {
        int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++calls==1?Reply("第一版"+PlanJson):
            fail?new HttpResponseMessage(HttpStatusCode.BadGateway):Reply("第二版")));
        var initial=await ai.ChatAsync(Settings,"原问题",AiChatMode.FullK);
        if(apply)ai.ApplyProposal(initial.Proposal!,true,false);
        var result=await ai.RegenerateAsync(Settings,AiChatMode.FullK);
        var rows=ai.GetActiveSession()!.Messages;
        Assert.Equal(!fail,result.Success);Assert.Equal(expected,rows.Count);
        Assert.Equal(fail?"第一版":"第二版",rows[^1].Content);
        if(apply)Assert.Equal(AiApplyStatus.Applied,rows[1].ApplyResult!.BoardStatus);
    }

    [Fact]
    public void VisibleRowsFollowDepthAndRestoreNestedFold()
    {
        var t=new TodoTask {Title="目标",SubTasks=[new(){Title="甲",Depth=1,IsCollapsed=true},
            new(){Title="乙",Depth=2},new(){Title="丙",Depth=3},new(){Title="丁",Depth=1}]};
        var rows=TodoTreeRow.Visible(t).ToArray();
        Assert.Equal(new[]{"目标","甲","丁"},rows.Select(r=>r.Goal.Title));
        Assert.True(rows[1].HasChildren);Assert.False(rows[2].HasChildren);
        Assert.Single(TodoTreeRow.Visible(t with {IsCollapsed=true}));
    }
}
