using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public void JournalRecoversMixedFileImagesWithoutDuplicatingAnything(bool rollback)
    {
        var bookmark=Path.Combine(root,"bookmarks.json");var journal=new AgentJournal(root,bookmark);
        string todoFile=Path.Combine(root,"Saves",WorldStorageKey.For("world-A")+"_todos.json");Directory.CreateDirectory(Path.GetDirectoryName(todoFile)!);
        File.WriteAllText(bookmark,"[\"old\"]");File.WriteAllText(todoFile,"[\"new\"]");
        var files=new Dictionary<string,AgentJournal.Image>{{"bookmarks",new("[\"old\"]","[\"new\"]")},{"todos",new(null,"[\"new\"]")}};
        WikiFiles.WriteJson(Path.Combine(root,"agent_transaction.json"),new AgentJournal.Record("world-A",files,rollback));
        journal.Recover();journal.Recover();
        Assert.Equal(rollback?"[\"old\"]":"[\"new\"]",File.ReadAllText(bookmark));Assert.Equal(!rollback,File.Exists(todoFile));
    }
    [Fact] public void JournalRefusesUnrecognizedChangesAndRestoresOnCallbackFailure()
    {
        var bookmark=Path.Combine(root,"bookmarks.json");var journal=new AgentJournal(root,bookmark);
        File.WriteAllText(bookmark,"[]");
        Assert.Throws<IOException>(()=>journal.Commit("world-A",new(){["bookmarks"]=Args(new[]{"new"})},
            ()=>throw new IOException("fixture"),()=>{}));
        Assert.Equal("[]",File.ReadAllText(bookmark));Assert.False(File.Exists(Path.Combine(root,"agent_transaction.json")));
        var images=new Dictionary<string,AgentJournal.Image>{{"bookmarks",new("[]","[\"new\"]")}};
        WikiFiles.WriteJson(Path.Combine(root,"agent_transaction.json"),new AgentJournal.Record("world-A",images));
        File.WriteAllText(bookmark,"[\"player\"]");Assert.Throws<InvalidOperationException>(journal.Recover);
        Assert.Equal("[\"player\"]",File.ReadAllText(bookmark));
    }
    [Fact] public async Task RealSessionWriteFailureRollsBackEarlierDomainFile()
    {
        int request=0;using var ai=Assistant(Next);
        var session=ai.CreateSession("写盘故障测试");var path=Path.Combine(root,"Worlds",WorldStorageKey.For("world-A"),"ai_sessions.json");
        // The test suite runs on Windows; a reader that disallows delete blocks atomic replacement.
        using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            var reply=await ai.ChatAsync(Settings,"新建",AiChatMode.FullK);
            Assert.False(reply.Success);Assert.Empty(todos.GetTasks());
            Assert.False(File.Exists(Path.Combine(root,"Saves",WorldStorageKey.For("world-A")+"_todos.json")));
        }
        Assert.Empty(ai.GetActiveSession()!.Messages);
        Task<HttpResponseMessage> Next(HttpRequestMessage req,CancellationToken token)=>Task.FromResult(
            ++request==1?Calls(("t","create_todo_tree",new{title="不能残留"})):Reply("完成"));
    }

    [Fact] public async Task BookmarksEditedFromElsewhereRejectWholeUndo()
    {
        int i=0;using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("m","set_bookmark",new{entry="item:3",bookmarked=true}),
            ("t","create_todo_tree",new{title="待办"})):Reply("完成")));
        var r=await ai.ChatAsync(Settings,"收藏",AiChatMode.FullK);var undo=r.Agent!.Undo!;
        File.WriteAllText(ai.Agent.History.BookmarkPath,"[\"item:3\",\"another-world\"]");
        var attempt=ai.UndoAgentAction(undo.Id);Assert.False(attempt.Success);Assert.Contains("收藏",attempt.Message);
        Assert.Single(todos.GetTasks());Assert.Contains("another-world",File.ReadAllText(ai.Agent.History.BookmarkPath));
    }
    [Fact] public async Task TrailDoesNotReappearAcrossRuntimeInstances()
    {
        int i=0;using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("x","add_exploration_nodes",new{entries=new[]{"item:1"}})):Reply("完成")));
        var r=await ai.ChatAsync(Settings,"探索",AiChatMode.FullK);Assert.Single(ai.Agent.GetTrail().Nodes);
        using var fresh=Assistant((_,_)=>throw new InvalidOperationException());
        var outcome=fresh.UndoAgentAction(r.Agent!.Undo!.Id);
        Assert.False(outcome.Success);Assert.Contains("探索树",outcome.Message);Assert.Empty(fresh.Agent.GetTrail().Nodes);
    }
    [Fact] public async Task BackgroundJobsRunOnlyWhenTheDesignatedThreadPumpsAndCancelledJobsNeverExecute()
    {
        var dispatch=new AgentDispatcher(true);int owner=Environment.CurrentManagedThreadId,calls=0;
        using var ready=new ManualResetEventSlim();using var cts=new CancellationTokenSource();
        var started=Task.Run(async()=>{
            var first=dispatch.Run(()=>{calls++;return Environment.CurrentManagedThreadId;},CancellationToken.None);
            var second=dispatch.Run(()=>{calls++;return 0;},cts.Token);ready.Set();
            Assert.Equal(owner,await first);await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>second);
        });
        Assert.True(ready.Wait(TimeSpan.FromSeconds(4)));cts.Cancel();Assert.Equal(0,calls);
        dispatch.Pump();await started;Assert.Equal(1,calls);
    }
    [Theory][InlineData(2,1,true)][InlineData(2,24,true)][InlineData(1,25,false)]
    public async Task EmptyPagesRequestFinalTextAndOversizedResponsesAreDiscarded(int rounds,int perRound,bool success)
    {
        int i=0;using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(++i<=rounds)return Calls(Enumerable.Range(0,perRound).Select(j=>("c"+i+"_"+j,"get_todo_tree",(object)new{offset=i*30+j})).ToArray());
            Assert.Equal("none",json.RootElement.GetProperty("tool_choice").GetString());return Reply("结束");});
        var r=await ai.ChatAsync(Settings,"查看",AiChatMode.MinimalL);Assert.Equal(success,r.Success);
        Assert.Equal(rounds+(success?1:0),i);
    }
    [Fact] public async Task LongReadContinuesWhileItFindsNewItems()
    {
        for(int i=0;i<30;i++)todos.AddCustomTask("步骤"+i);
        int rounds=0;
        using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            Assert.Equal("auto",json.RootElement.GetProperty("tool_choice").GetString());
            if(rounds++==10)return Reply("已查完 30 项。");
            return Calls(Enumerable.Range((rounds-1)*3,3).Select(n=>("s"+n,"get_todo_tree",(object)new{offset=n,limit=1})).ToArray());
        });
        var r=await ai.ChatAsync(Settings,"查看",AiChatMode.FullK);Assert.True(r.Success,r.ErrorMessage);Assert.Equal(30,r.Agent!.ExecutedActions.Count);
    }
    [Fact] public async Task UnsupportedNestedSchemaDoesNotDisableTools()
    {
        int calls=0;using var ai=Assistant((_,_)=>{calls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest){
            Content=new StringContent("Invalid schema for tools[0]: oneOf is not supported")});});
        Assert.False((await ai.ChatAsync(Settings,"问",AiChatMode.FullK)).Success);Assert.Equal(1,calls);
    }
    [Fact] public async Task ProviderContinuationIsReplayedWithinThisLoopOnly()
    {
        int calls=0;using var ai=Assistant(async(req,ct)=>{
            if(++calls==1)return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""
                {"choices":[{"message":{"content":null,"reasoning_content":"opaque-fixture","tool_calls":[{"id":"a","type":"function","function":{"name":"get_world_context","arguments":"{}"}}]}}]}
                """,Encoding.UTF8,"application/json")};
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var m=doc.RootElement.GetProperty("messages").EnumerateArray().Single(x=>x.TryGetProperty("tool_calls",out _));
            Assert.Equal("opaque-fixture",m.GetProperty("reasoning_content").GetString());return Reply("完成");
        });
        var r=await ai.ChatAsync(Settings,"状态",AiChatMode.FullK);Assert.True(r.Success);
        Assert.DoesNotContain("opaque-fixture",JsonSerializer.Serialize(ai.GetActiveSession()));
    }
    [Theory][InlineData(AiChatMode.FullK)][InlineData(AiChatMode.MinimalL)][InlineData(AiChatMode.PlannerPopup)]
    public async Task AllViewsUseTheSameAllowlistAndNeverExposeSpoilerIdsInProgress(AiChatMode mode)
    {
        var progress=new List<string>();int calls=0;
        using var ai=Assistant(async(req,ct)=>{
            using var j=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var body=j.RootElement;
            var names=body.GetProperty("tools").EnumerateArray().Select(t=>t.GetProperty("function").GetProperty("name").GetString()).ToArray();
            Assert.Equal(mode==AiChatMode.FullK?34:33,names.Length);Assert.Equal(mode==AiChatMode.FullK,names.Contains("search_web"));Assert.Contains("list_installed_mods",names);Assert.Contains("search_recipes",names);Assert.Contains("get_workstation_storage",names);Assert.Contains("get_backpack_contents",names);Assert.Equal(names.Length,names.Distinct().Count());Assert.DoesNotContain("run_command",names);
            if(++calls==1)return Calls(("hidden","get_entry_details",new{entry="npc:398"}),("allowed","search_wiki",new{query="矿石",category="Items"}));
            Assert.Equal(AgentSpoilers.Hidden,Output(body,"hidden").GetProperty("error").GetString());
            Assert.Equal("item:4",Output(body,"allowed").GetProperty("items")[0].GetProperty("entry_id").GetString());return Reply("这里只能看到当前阶段。");
        });
        ai.ForMode(mode).ToolProgress+=p=>progress.Add(p.DetailLabel);Assert.True((await ai.ChatAsync(Settings,"查询",mode)).Success);
        Assert.DoesNotContain(progress,s=>s.Contains("398"));Assert.Contains(progress,s=>s.Contains("矿石"));
    }
    [Fact] public async Task ReusedNativeIdCannotRunDifferentCommands()
    {
        int i=0;using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("same","create_todo_tree",new{title="甲"})):
            Calls(("same","create_todo_tree",new{title="乙"}))));
        var r=await ai.ChatAsync(Settings,"做计划",AiChatMode.FullK);Assert.False(r.Success);Assert.Empty(todos.GetTasks());Assert.Equal(2,i);
    }
    [Fact] public async Task DeletionAndEarlierNormalWriteHaveIndependentUndoReceipts()
    {
        var old=todos.AddCustomTask("先前的");int i=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("b","create_planner_board",new{title="新板"}),
            ("d","remove_todo_tasks",new{task_ids=new[]{old.Id}})):Reply("请检查删除清单")));
        var r=await ai.ChatAsync(Settings,"整理",AiChatMode.FullK);var normal=r.Agent!.Undo!;
        Assert.True(ai.ResolveAgentConfirmation(r.Agent.Confirmations[0].Id,true).Success);
        var deletion=ai.GetActiveSession()!.Messages[^1].Agent!.Confirmations[0].Undo!;
        Assert.NotEqual(normal.Id,deletion.Id);Assert.Empty(todos.GetTasks());
        Assert.True(ai.UndoAgentAction(normal.Id).Success);Assert.Single(planner.Boards);Assert.Empty(todos.GetTasks());
        Assert.True(ai.UndoAgentAction(deletion.Id).Success);Assert.Equal(old.Id,Assert.Single(todos.GetTasks()).Id);
    }

    [Fact] public async Task RegenerationKeepsOriginalUndoHandle()
    {
        int i=0;using var ai=Assistant((_,_)=>Task.FromResult(++i==1?Calls(("t","create_todo_tree",new{title="已建"})):Reply("完成")));
        var first=await ai.ChatAsync(Settings,"记录",AiChatMode.FullK);var again=await ai.RegenerateAsync(Settings,AiChatMode.FullK);
        Assert.True(again.Success);Assert.Equal(4,ai.GetActiveSession()!.Messages.Count);
        Assert.True(ai.UndoAgentAction(first.Agent!.Undo!.Id).Success);
    }
}
