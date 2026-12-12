using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact] public void CasualDialogueAndActionsNeverCreateItemLinks()
    {
        var repo=new WikiRepository([Item(1,"护目镜"),Item(2,"火把")]);
        int lookups=0;
        var rich=new AiReplyRichText(repo,name=>{lookups++;return repo.ResolveLink(new(Title:name));});
        foreach(string text in new[]{"*尾巴竖起来，护目镜后眼睛亮得像点了火把*","眼睛亮得像**火把**一样。","*尾巴晃了晃，亮得像 [[火把]]*"})
        {
            var runs=rich.Parse(text);
            Assert.Empty(runs.OfType<LinkInline>());
            Assert.DoesNotContain("**",string.Concat(runs.OfType<TextInline>().Select(r=>r.Text)));
        }
        Assert.Equal(0,lookups);
        var guide=rich.Parse("护目镜后眼睛亮得像点了火把。\n相关词条：[[火把]]、[[不存在]]");
        Assert.Equal("火把",Assert.Single(guide.OfType<LinkInline>()).DisplayText);Assert.Equal(1,lookups);
    }

    [Fact] public void StagedSessionDoesNotPublishAfterAWorldChangeOrClobberARename()
    {
        var store=new AiSessionStore(root,()=>aiWorld);
        var s=store.Create("原名");var turn=store.Begin(aiWorld!,default)!;
        try
        {
            var draft=store.PrepareFinish(turn,"",0,[new("user","测试",DateTimeOffset.UtcNow)],false,null)!;
            Assert.True(store.Rename(s.Id,"新名字"));
            Assert.Null(store.Publish(turn,draft,()=>throw new Exception("stale write")));
            var latest=store.PrepareFinish(turn,"",0,[],false,null)!;
            Assert.Equal("新名字",latest.Next.Sessions[0].Title);
            store.WorldChanged();
            Assert.False(store.Publish(turn,latest,()=>throw new Exception("old world write")));
        }
        finally{store.End(turn);}
    }

    [Fact] public void JournalPreparationLeavesFilesUntouchedAndRejectsAChangedDiskImage()
    {
        var sessionFile=Path.Combine(root,"Worlds","world-A","ai_sessions.json");
        var journal=new AgentJournal(root,Path.Combine(root,"marks.json"));
        var prior=AgentJson.Of(new AiSessionStore.Document(null,[]));
        var doc=new AiConversationSession{Title="待发布"};
        var next=AgentJson.Of(new AiSessionStore.Document(doc.Id,[doc]));
        var files=new Dictionary<string,System.Text.Json.JsonElement>{{"session",next}};
        using(var prepared=new AgentJournal.Prepared(journal,"world-A",files,[],prior))
        {
            sessionFile=Directory.EnumerateFiles(root,"ai_sessions.json.*.tmp",SearchOption.AllDirectories).Single().Split(".json.")[0]+".json";
            Assert.False(File.Exists(sessionFile));File.WriteAllText(sessionFile,"{}");
            Assert.Throws<InvalidOperationException>(()=>prepared.Commit(()=>{},()=>{}));
            Assert.Equal("{}",File.ReadAllText(sessionFile));Assert.False(File.Exists(Path.Combine(root,"agent_transaction.json")));
        }
        Assert.Empty(Directory.EnumerateFiles(root,"*.tmp",SearchOption.AllDirectories));
    }
    [Fact] public void NoOpPlannerReadKeepsTheStoredVersionAndProducesNoUndo()
    {
        planner.AddNode("玩家的目标",1,2);
        using var ai=Assistant((_,_)=>throw new Exception());
        var w=Workspace(ai);w.FreezePlanInputs();Do(w,"get_planner_state",new{});
        Assert.Empty(w.Changes().After);Assert.Empty(w.BoardChanges());
        Do(w,"add_planner_nodes",new{nodes=new[]{new{key="a",title="暂存"}}});
        Assert.Contains("planner",w.Changes().After.Keys);Assert.Single(planner.CurrentBoard.Nodes);
    }
}
