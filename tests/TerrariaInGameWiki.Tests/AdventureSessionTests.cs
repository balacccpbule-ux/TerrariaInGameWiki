using System.Net;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    private sealed class StageLog: IProgress<AiActivityStage>
    {
        public readonly List<AiActivityStage> Stages=[];
        public void Report(AiActivityStage stage)=>Stages.Add(stage);
    }
    private const string SummaryPacket="""{"preferences":"近战","goals":"造桥","rejected":"放弃魔法","progress":"已备材料"}""";
    [Theory]
    [InlineData("ok")]
    [InlineData("badJson")]
    [InlineData("network")]
    [InlineData("timeout")]
    public async Task CompressionOnlyCommitsAlongsideSuccessfulTurnAndKeepsFullLocalHistory(string kind)
    {
        int compressions=0;
        var prompts=new List<string>();
        var windows=new List<int>();
        using var svc=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var messages=json.RootElement.GetProperty("messages");
            string system=messages[0].GetProperty("content").GetString()!;
            if(system.StartsWith("整理长期冒险记忆"))
            {
                compressions++;
                Assert.Equal(1024,json.RootElement.GetProperty("max_tokens").GetInt32());
                string text=messages[1].GetProperty("content").GetString()!;
                if(compressions==1 || kind!="ok")Assert.Contains("question0",text);
                else
                {
                    using var packet=JsonDocument.Parse(text);
                    Assert.Contains("放弃魔法",packet.RootElement.GetProperty("previous").GetString());
                    Assert.Contains("question1",text);Assert.DoesNotContain("question0",text);
                }
                Assert.DoesNotContain("question8",text);
                return kind switch {
                    "network"=>throw new HttpRequestException("offline"),"timeout"=>throw new TaskCanceledException(),
                    "badJson"=>Reply("{}"),_=>Reply(SummaryPacket)};
            }
            prompts.Add(system);windows.Add(messages.GetArrayLength()-2);
            return Reply("回答");
        });
        var settings=Settings with {ContextWindowMessages=12};
        var log=new StageLog();
        for(int i=0;i<10;i++)Assert.True((await svc.ChatAsync(settings,"question"+i,AiChatMode.FullK,log)).Success);
        Assert.Equal(1,compressions);Assert.All(windows,n=>Assert.InRange(n,1,12));
        var session=svc.GetActiveSession()!;
        Assert.Equal(20,session.Messages.Count);
        Assert.Equal(kind=="ok"?2:0,session.CompactedMessageCount);
        Assert.Equal(kind=="ok",prompts[^1].Contains("放弃魔法"));
        Assert.Contains(AiActivityStage.CompactingMemory,log.Stages); Assert.Equal(AiActivityStage.Idle,log.Stages[^1]);
        Assert.Equal(kind=="ok",await svc.CompactActiveSessionAsync(settings));
        Assert.Equal(20,svc.GetActiveSession()!.Messages.Count);
    }

    [Fact]
    public async Task LongHistoryTriggersCharacterThresholdBeforeMessageThreshold()
    {
        int compact=0;
        using var svc=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.StartsWith("整理长期"))
            {compact++;return Reply(SummaryPacket);}
            return Reply("好");
        });
        var settings=Settings with {ContextWindowMessages=100};
        for(int i=0;i<10;i++)await svc.ChatAsync(settings,i==0?new string('界',16001):"继续",AiChatMode.FullK);
        Assert.Equal(1,compact);
        Assert.Equal(2,svc.GetActiveSession()!.CompactedMessageCount);
        Assert.Equal(16001,svc.GetActiveSession()!.Messages[0].Content.Length);
    }

    [Fact]
    public async Task RestoredProposalResolvesModItemByStableNameAtApplyTime()
    {
        var oldDictionary=new WikiRepository([Item(222,"模组锭","Example/Ingot")]);
        using var first=Assistant((_,_)=>Task.FromResult(Reply("""
            {"nodes":[{"key":"a","title":"模组锭"}],"todos":[{"title":"模组锭","sub_tasks":["模组锭"]}]}
            """)),oldDictionary);
        var generated=await first.ChatAsync(Settings,"方案",AiChatMode.FullK);
        Assert.Equal(222,generated.Proposal!.Nodes[0].ItemId);
        using var reopened=Assistant((_,_)=>throw new InvalidOperationException());
        var saved=reopened.GetActiveSession()!.Messages[^1].Proposal!;
        Assert.Null(reopened.ApplyProposal(saved,true,true).ErrorMessage);
        Assert.Equal(100,Assert.Single(planner.CurrentBoard.Nodes).ItemId);
        var task=Assert.Single(todos.GetTasks());
        Assert.Equal(100,task.TargetItemId);Assert.Equal(100,task.SubTasks[0].TargetItemId);
    }

    [Fact]
    public async Task SessionCrudRestartsAndWorldDirectoriesStayIndependent()
    {
        using var first=Assistant((_,_)=>Task.FromResult(Reply(PlanJson)));
        Assert.Empty(first.GetSessions());Assert.Null(first.GetActiveSession());
        var a=first.CreateSession("一");var b=first.CreateSession("二");
        Assert.True(first.SwitchSession(a.Id));Assert.True(first.RenameSession(a.Id,"路线"));
        var answer=await first.ChatAsync(Settings,"来一份计划",AiChatMode.FullK);
        var proposal=answer.Proposal!;
        first.ApplyProposal(proposal,true,false);first.ApplyProposal(proposal,false,true);
        using var reopened=Assistant((_,_)=>throw new InvalidOperationException());
        var loaded=reopened.GetActiveSession()!;
        Assert.Equal("路线",loaded.Title);Assert.Equal(a.Id,loaded.Id);
        var m=loaded.Messages[^1];
        Assert.Equal(proposal.ProposalId,m.Proposal!.ProposalId);
        Assert.Equal((AiApplyStatus.Applied,AiApplyStatus.Applied),(m.ApplyResult!.BoardStatus,m.ApplyResult.TodoStatus));
        reopened.ApplyProposal(m.Proposal,true,true);Assert.Equal(2,planner.Boards.Count);Assert.Equal(2,todos.GetTasks().Count);
        aiWorld="../outside/世界B";
        Assert.Empty(reopened.GetSessions());
        var c=reopened.CreateSession("另一个世界");
        Assert.Single(reopened.GetSessions());
        Assert.Equal(2,Directory.GetFiles(Path.Combine(root,"Worlds"),"ai_sessions.json",SearchOption.AllDirectories).Length);
        Assert.All(Directory.GetDirectories(Path.Combine(root,"Worlds")),p=>Assert.StartsWith("name-",Path.GetFileName(p)));
        aiWorld="world-A";
        Assert.False(reopened.SwitchSession(c.Id));
        Assert.True(reopened.DeleteSession(a.Id));Assert.Equal(b.Id,reopened.GetActiveSession()!.Id);
        Assert.True(reopened.DeleteSession(b.Id));Assert.Null(reopened.GetActiveSession());
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("switchBack")]
    [InlineData("worldBack")]
    [InlineData("delete")]
    [InlineData("supersede")]
    public async Task LateReplyCannotOverwriteAnySession(string action)
    {
        var sent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls=0;
        using var svc=Assistant((_,_)=>{
            if(++calls>1)return Task.FromResult(Reply("最新答复"));
            sent.SetResult();return late.Task;
        });
        var b=svc.CreateSession("另一个");var a=svc.CreateSession("原会话");
        using var cancel=new CancellationTokenSource();
        var pending=svc.ChatAsync(Settings,"旧消息",AiChatMode.FullK,cancellationToken:cancel.Token);
        await sent.Task;
        switch(action)
        {
            case "switchBack":svc.SwitchSession(b.Id);svc.SwitchSession(a.Id);break;
            case "worldBack":svc.WorldChanged();aiWorld="B";svc.WorldChanged();aiWorld="world-A";break;
            case "delete":svc.DeleteSession(a.Id);break;
            case "supersede":Assert.True((await svc.ChatAsync(Settings,"新消息",AiChatMode.FullK)).Success);break;
            default:cancel.Cancel();break;
        }
        late.SetResult(Reply("过期答复"));
        Assert.False((await pending).Success);
        var all=svc.GetSessions().SelectMany(s=>s.Messages).ToArray();
        Assert.DoesNotContain(all,m=>m.Content is "旧消息" or "过期答复");
        Assert.Equal(action=="supersede"?2:0,all.Length);
    }

    [Fact]
    public async Task AuxiliaryDeadlineAllowsChatWhenProviderIgnoresCancellation()
    {
        var pendingSummary=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        int summaries=0;
        using var svc=Assistant(async (req,ct)=>{
            using var data=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(data.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.StartsWith("整理长期"))
            {summaries++;return await pendingSummary.Task;}
            return Reply("继续冒险");
        });
        var s=Settings with {ContextWindowMessages=12};
        try
        {
            for(int i=0;i<9;i++)await svc.ChatAsync(s,"消息"+i,AiChatMode.FullK);
            var last=await svc.ChatAsync(s,"最后一轮",AiChatMode.FullK).WaitAsync(TimeSpan.FromSeconds(12));
            Assert.True(last.Success);Assert.Equal(1,summaries);
            Assert.Equal(20,svc.GetActiveSession()!.Messages.Count);Assert.Equal(0,svc.GetActiveSession()!.CompactedMessageCount);
        }
        finally{pendingSummary.TrySetResult(Reply(SummaryPacket));}
    }

    [Fact]
    public async Task SuccessfulSummaryIsRolledBackIfChatFails()
    {
        int chats=0;
        using var svc=Assistant(async (req,ct)=>{
            using var data=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(data.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.StartsWith("整理长期"))return Reply(SummaryPacket);
            return ++chats==10?new HttpResponseMessage(HttpStatusCode.ServiceUnavailable):Reply("好");
        });
        var s=Settings with {ContextWindowMessages=12};
        for(int i=0;i<9;i++)await svc.ChatAsync(s,"消息"+i,AiChatMode.FullK);
        var before=svc.GetActiveSession()!;
        Assert.False((await svc.ChatAsync(s,"失败",AiChatMode.FullK)).Success);
        Assert.Equal(JsonSerializer.Serialize(before),JsonSerializer.Serialize(svc.GetActiveSession()));
    }

    [Fact]
    public async Task CancellationDuringCompressionWritesNeitherSummaryNorQuestion()
    {
        var sent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var svc=Assistant(async(req,ct)=>{
            using var data=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(data.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!.StartsWith("整理长期"))
            {
                sent.TrySetResult();await Task.Delay(Timeout.InfiniteTimeSpan,ct);
            }
            return Reply("回答");
        });
        var options=Settings with {ContextWindowMessages=12};
        for(int i=0;i<9;i++)await svc.ChatAsync(options,"q"+i,AiChatMode.FullK);
        var before=svc.GetActiveSession()!;
        using var cancel=new CancellationTokenSource();
        var pending=svc.ChatAsync(options,"新问题",AiChatMode.FullK,cancellationToken:cancel.Token);
        await sent.Task;cancel.Cancel();
        Assert.False((await pending).Success);
        Assert.Equal(JsonSerializer.Serialize(before),JsonSerializer.Serialize(svc.GetActiveSession()));
    }
}
