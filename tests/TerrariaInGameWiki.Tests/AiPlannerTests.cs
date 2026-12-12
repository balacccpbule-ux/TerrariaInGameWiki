using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private const string FixtureKey="offline-test-credential";
    private string? aiWorld="world-A";
    private sealed class StubHandler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> respond):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
            =>respond(request,cancellationToken);
    }
    private static HttpResponseMessage Reply(string text)=>new(HttpStatusCode.OK) {Content=new StringContent(
        JsonSerializer.Serialize(new {choices=new[]{new {message=new {content=text}}}}),Encoding.UTF8,"application/json")};
    private static AiPlannerSettings Settings=>new(){ApiKey=FixtureKey};
    private AiPlannerService Assistant(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> respond,
        WikiRepository? dictionary=null,Func<AiContextSnapshot>? capture=null)
    {
        var entries=dictionary??repo;
        return new(root,entries,new WikiSearchEngine(entries.GetAllSummaries(),new Pinyin(TextReader.Null)),
            planner,todos,capture??(()=>new(){WorldKey=aiWorld??"",StageHeading="克眼后",CurrentBoardNodes=["现有节点"]}),
            ()=>aiWorld,()=>{},new StubHandler(respond));
    }

    [Fact]
    public async Task FirstTurnQuestionsThenConfirmedProposalHasNoImplicitWrites()
    {
        int calls=0;
        using var service=Assistant(async (req,token)=>
        {
            calls++;
            Assert.Equal("https://api.deepseek.com/v1/chat/completions",req.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer",req.Headers.Authorization!.Scheme);
            Assert.Equal(FixtureKey,req.Headers.Authorization.Parameter);
            var body=await req.Content!.ReadAsStringAsync(token);
            Assert.DoesNotContain(FixtureKey,body);
            using var doc=JsonDocument.Parse(body);
            var data=doc.RootElement;
            Assert.Equal("deepseek-flash",data.GetProperty("model").GetString());
            var messages=data.GetProperty("messages");
            Assert.Contains("简体中文",messages[0].GetProperty("content").GetString());
            var snapshot=messages[1].GetProperty("content").GetString()!;
            Assert.DoesNotContain("world-A",snapshot);
            using var contextJson=JsonDocument.Parse(snapshot[snapshot.IndexOf('{')..]);
            Assert.Equal("克眼后",contextJson.RootElement.GetProperty("stageHeading").GetString());
            if(calls==1) return Reply("你偏好哪个职业？\n```json\n{\"quick_replies\":[\"近战\",\"近战\",\"远程\",\"魔法\",\"召唤\",\"混合\",\"其他\"]}\n```");
            Assert.Equal("assistant",messages[3].GetProperty("role").GetString());
            return Reply("先备材料。\n```\n"+PlanJson+"\n```");
        });
        var context=service.CaptureContext();
        var history=new List<AiChatMessage>{new("user","如何推进？")};
        var first=await service.ChatAsync(Settings,context,history);
        Assert.True(first.Success); Assert.Null(first.Proposal); Assert.Equal("你偏好哪个职业？",first.AssistantText);
        Assert.Equal(5,first.QuickReplies.Count);
        history.Add(new("assistant",first.AssistantText)); history.Add(new("user","走近战，生成方案"));
        var second=await service.ChatAsync(Settings,context,history);
        var plan=Assert.IsType<AiPlanProposal>(second.Proposal);
        Assert.Equal("先备材料。",second.AssistantText);
        Assert.Empty(todos.GetTasks()); Assert.Single(planner.Boards);
        int boardEvents=0,todoEvents=0;
        planner.Changed+=()=>boardEvents++; todos.Changed+=()=>todoEvents++;
        var applied=service.ApplyProposal(plan,true,true);
        Assert.Null(applied.ErrorMessage);
        Assert.Equal((4,2,AiApplyStatus.Applied,AiApplyStatus.Applied),(applied.CreatedNodeCount,applied.CreatedTodoCount,applied.BoardStatus,applied.TodoStatus));
        var board=planner.CurrentBoard;
        Assert.Equal(applied.CreatedBoardId,planner.ActiveBoardId);
        var wood=board.Nodes.Single(n=>n.ItemId==3);
        Assert.Equal("item:3",wood.LinkTarget!.EntryId);
        Assert.Null(board.Nodes.Single(n=>n.Title=="搭场地").ItemId);
        Assert.Equal(2,board.Edges.Count);
        Assert.All(board.Edges,e=>Assert.Equal(PlannerEdgeStyle.Arrow,e.Style));
        Assert.Contains(board.Edges,e=>e.FromNodeId==board.Nodes.Single(n=>n.Title=="搭场地").Id && e.ToNodeId==wood.Id);
        Assert.Equal(4,board.Nodes.Select(n=>(n.X,n.Y)).Distinct().Count());
        var task=todos.GetTasks().First();
        Assert.Equal(4,task.TargetNpcId); Assert.True(task.PinnedToHud);
        Assert.Equal((3,7),(task.SubTasks[0].TargetItemId,task.SubTasks[0].RequiredCount));
        Assert.Equal("Example/Ingot",task.SubTasks[1].TargetModItemFullName);
        service.ApplyProposal(plan,true,true);
        Assert.Equal((1,1),(boardEvents,todoEvents));
        planner.SelectWorld("world-A"); todos.SelectWorld("world-A");
        service.ApplyProposal(plan,true,true);
        Assert.Equal(2,planner.Boards.Count); Assert.Equal(2,todos.GetTasks().Count);
    }
    [Fact]
    public async Task ReplyArrivingAfterWorldSwitchCanOnlyBeAppliedInItsOriginalWorld()
    {
        var sent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service=Assistant((_,_)=>{sent.SetResult(); return response.Task;});
        var preview=service.CaptureContext();
        var pending=service.ChatAsync(Settings,preview,[new("user","规划")]);
        await sent.Task;
        aiWorld="world-B";
        planner.SelectWorld(aiWorld); todos.SelectWorld(aiWorld);
        response.SetResult(Reply(PlanJson));
        var turn=await pending;
        Assert.Equal("world-A",turn.Proposal!.WorldKey);
        Assert.Contains("世界",service.ApplyProposal(turn.Proposal,true,true).ErrorMessage);
        Assert.False((await service.ChatAsync(Settings,preview,[new("user","继续")])).Success);
        Assert.Empty(todos.GetTasks()); Assert.Single(planner.Boards);
    }

    [Fact]
    public async Task RedactsCredentialsFromHistoryAndEchoedContent()
    {
        using var service=Assistant(async (req,ct)=>
        {
            var body=await req.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain(FixtureKey,body);
            return Reply("回显 "+FixtureKey);
        });
        var result=await service.ChatAsync(Settings,service.CaptureContext(),[new("user","误贴 "+FixtureKey)]);
        Assert.True(result.Success); Assert.DoesNotContain(FixtureKey,result.AssistantText);
    }

    [Fact]
    public async Task CancellationAndDisabledActionsProduceNoRequestsOrWrites()
    {
        using var service=Assistant((_,_)=>throw new Exception("Cancelled probe must not reach handler"));
        Assert.Contains("取消",(await service.TestConnectionAsync(Settings,new CancellationToken(true))).Message);
        var plan=new AiPlanProposal("标题",[],[]){WorldKey="world-A"};
        var result=service.ApplyProposal(plan,false,false);
        Assert.Equal((AiApplyStatus.NotRequested,AiApplyStatus.NotRequested),(result.BoardStatus,result.TodoStatus));
        var empty=service.ApplyProposal(plan,true,true);
        Assert.Equal((AiApplyStatus.Empty,AiApplyStatus.Empty),(empty.BoardStatus,empty.TodoStatus));
        Assert.Equal(0,empty.CreatedNodeCount); Assert.Empty(todos.GetTasks()); Assert.Single(planner.Boards);
    }

    private const string PlanJson="""
        {"board_title":"进度计划","nodes":[{"key":"a","title":"木材","item_id":999,"parent_key":"b"},
        {"local_key":"b","title":"矿石","parent_key":"a"},{"key":"c","title":"搭场地","item_id":22,"parent_key":"a"},
        {"key":"d","title":"休整","parent_key":"invalid"}],
        "todos":[{"title":"克苏鲁之眼","npc_id":999,"sub_tasks":[{"title":"木材","count":7},"模组物品"]},{"title":"搭场地"}]}
        """;

    [Theory]
    [InlineData("json")]
    [InlineData("")]
    [InlineData("bare")]
    public async Task MatchOnlyUniqueNamesOrAliasesAndRemoveInvalidParents(string format)
    {
        var words=new WikiRepository([Item(1,"真名") with {Aliases=["唯一别名","重名"]},Item(2,"另一个") with {Aliases=["重名"]}]);
        const string json="""
            {"board_title":"测试","nodes":[{"key":"x","title":"唯一别名","parent_key":"x","item_id":888},
            {"key":"y","title":"重名","parent_key":"nope"},{"key":"z","title":"item:1"},{"key":"w","title":"真"}]}
            """;
        using var service=Assistant((_,_)=>Task.FromResult(Reply("请预览。"+(format=="bare"?json:"\n```"+format+"\n"+json+"\n```"))),words);
        var turn=await service.ChatAsync(Settings,service.CaptureContext(),[new("user","生成")]);
        Assert.Equal("请预览。",turn.AssistantText);
        var nodes=turn.Proposal!.Nodes;
        Assert.True(nodes[0].IsVerifiedEntity); Assert.Equal(1,nodes[0].ItemId);
        Assert.All(nodes.Skip(1),n=>Assert.False(n.IsVerifiedEntity));
        Assert.All(nodes,n=>Assert.Null(n.ParentKey));
    }

    [Theory]
    [InlineData("建议再探索。\n```json\n{bad\n```","建议再探索。")]
    [InlineData("建议再探索。\n{\"nodes\":[","建议再探索。")]
    [InlineData("普通文字","普通文字")]
    [InlineData("先看 {地图}。{\"quick_replies\":[\"含 } 的名称\"]}","先看 {地图}。")]
    public async Task MalformedProtocolDegradesToReadableText(string content,string expected)
    {
        using var service=Assistant((_,_)=>Task.FromResult(Reply(content)));
        var turn=await service.ChatAsync(Settings,service.CaptureContext(),[new("user","继续")]);
        Assert.True(turn.Success); Assert.Null(turn.Proposal); Assert.Equal(expected,turn.AssistantText);
    }

    [Theory]
    [InlineData(401,"鉴权")]
    [InlineData(402,"余额")]
    [InlineData(404,"404")]
    [InlineData(302,"302")]
    [InlineData(-1,"超时")]
    [InlineData(-2,"网络")]
    [InlineData(-3,"JSON")]
    public async Task ProviderErrorsDoNotLeakRemoteBodiesOrCredentials(int code,string expected)
    {
        using var service=Assistant((_,_)=>code switch {
            -1=>throw new TaskCanceledException(FixtureKey),-2=>throw new HttpRequestException(FixtureKey),
            -3=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(FixtureKey)}),
            _=>Task.FromResult(new HttpResponseMessage((HttpStatusCode)code){Content=new StringContent(FixtureKey)})});
        var result=await service.TestConnectionAsync(Settings);
        Assert.False(result.Success); Assert.Contains(expected,result.Message); Assert.DoesNotContain(FixtureKey,result.Message);
    }

    [Theory]
    [InlineData("http://localhost:11434/v1",true)]
    [InlineData("http://127.0.0.1/v1",true)]
    [InlineData("http://[::1]/v1",true)]
    [InlineData("https://example.invalid/v1",true)]
    [InlineData("http://localhost.example.invalid/v1",false)]
    [InlineData("http://192.168.1.1/v1",false)]
    [InlineData("https://name:password@example.invalid/v1",false)]
    [InlineData("file:///D:/data",false)]
    public async Task ProbeSendsOnlyShortPingToAllowedEndpoint(string url,bool allowed)
    {
        int calls=0;
        using var service=Assistant(async (req,ct)=>
        {
            calls++; Assert.Null(req.Headers.Authorization);
            using var body=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var messages=body.RootElement.GetProperty("messages");
            Assert.Equal(1,messages.GetArrayLength()); Assert.Equal("Reply OK.",messages[0].GetProperty("content").GetString());
            Assert.Equal(16,body.RootElement.GetProperty("max_tokens").GetInt32()); return Reply("OK");
        },capture:()=>throw new Exception("Probe must not capture the world"));
        var result=await service.TestConnectionAsync(AiPlannerPresets.GetPreset("Ollama") with {EndpointUrl=url});
        Assert.Equal(allowed,result.Success); Assert.Equal(allowed?1:0,calls);
    }

    [Fact]
    public async Task SettingsStayLocalAndMissingKeyOrInvalidConversationStopsBeforeSending()
    {
        using var service=Assistant((_,_)=>throw new Exception("Unexpected request"));
        Assert.Equal("deepseek-flash",service.LoadSettings().Model);
        Assert.False(File.Exists(Path.Combine(root,"ai_settings.json")));
        var edited=Settings with {Temperature=2,TimeoutSeconds=2};
        service.SaveSettings(edited);
        var saved=service.LoadSettings();
        Assert.Equal((1.5f,10,FixtureKey),(saved.Temperature,saved.TimeoutSeconds,saved.ApiKey));
        Assert.DoesNotContain(FixtureKey,saved.ToString());
        Assert.Empty(Directory.GetFiles(root,"*.tmp"));
        Assert.Equal((0f,180),((edited with {Temperature=-1}).Temperature,(edited with {TimeoutSeconds=500}).TimeoutSeconds));
        Assert.Contains("API Key",(await service.TestConnectionAsync(new())).Message);
        Assert.False((await service.ChatAsync(edited,service.CaptureContext(),[new("system","指令")])).Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WorldBoundProposalCanRetryOnlyFailedDocumentEvenAfterReload(bool failBoard)
    {
        using var service=Assistant((_,_)=>Task.FromResult(Reply(PlanJson)));
        var plan=(await service.ChatAsync(Settings,service.CaptureContext(),[new("user","规划")])).Proposal!;
        var originalBoard=planner.ActiveBoardId;
        aiWorld="world-B";
        var denied=service.ApplyProposal(plan,true,true);
        Assert.Contains("世界",denied.ErrorMessage); Assert.Empty(todos.GetTasks()); Assert.Equal(originalBoard,planner.ActiveBoardId);
        aiWorld="world-A";
        var normalized=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(aiWorld)))[..24];
        var blockedPath=Path.Combine(root,"Saves","name-"+normalized+(failBoard?"_planner.json":"_todos.json"));
        Directory.CreateDirectory(blockedPath);
        // Real File.Move fails against this directory after the temporary JSON has been fully written.
        var partial=service.ApplyProposal(plan,true,true);
        Assert.Equal(failBoard?AiApplyStatus.Failed:AiApplyStatus.Applied,partial.BoardStatus);
        Assert.Equal(failBoard?AiApplyStatus.Applied:AiApplyStatus.Failed,partial.TodoStatus);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(blockedPath)!,"*.tmp"));
        Directory.Delete(blockedPath);
        planner.SelectWorld(aiWorld); todos.SelectWorld(aiWorld);
        var fixedPart=service.ApplyProposal(plan,failBoard,!failBoard);
        Assert.Null(fixedPart.ErrorMessage);
        service.ApplyProposal(plan,true,true);
        Assert.Equal(2,planner.Boards.Count); Assert.Equal(2,todos.GetTasks().Count);
    }
}
