using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact] public void AttachedTextRetainsPositionAndUndoDoesNotShareMutableStrokePoints()
    {
        var n=planner.AddNode("中心",120,90);
        var bound=planner.AddText("说明",10,12,n.Id);
        var stroke=planner.AddStroke(new(){Points=[new(1,2),new(3,4)]});
        stroke.Points.Clear();
        planner.CurrentBoard.Strokes[0].Points.Clear();
        Assert.True(planner.RemoveNode(n.Id));
        var separate=Assert.Single(planner.CurrentBoard.Texts);
        Assert.Null(separate.BoundNodeId);Assert.Equal((130f,102f),(separate.X,separate.Y));
        Assert.True(planner.Undo());Assert.Equal(bound,Assert.Single(planner.CurrentBoard.Texts));
        Assert.Equal(2,planner.CurrentBoard.Strokes[0].Points.Count);
        Assert.True(planner.Redo());Assert.Equal(separate,Assert.Single(planner.CurrentBoard.Texts));
    }
    [Fact] public void FailedWorldCommitDoesNotConsumeRedoOrCreatePhantomUndo()
    {
        planner.AddNode("A",0,0);planner.AddNode("B",1,1);Assert.True(planner.Undo());
        var file=PlannerPath();var saved=File.ReadAllBytes(file);File.Delete(file);Directory.CreateDirectory(file);
        Assert.True(Record.Exception(()=>planner.AddNode("写不进去",0,0)) is IOException or UnauthorizedAccessException);
        Assert.True(Record.Exception(()=>planner.Redo()) is IOException or UnauthorizedAccessException);
        Assert.True(planner.CanRedo);Assert.Single(planner.CurrentBoard.Nodes);
        Directory.Delete(file);File.WriteAllBytes(file,saved);
        Assert.True(planner.Redo());Assert.Equal(2,planner.CurrentBoard.Nodes.Count);
    }
    [Fact] public void NovemberReceiptMatchesOnlyWhenNoLaterArtworkWouldBeLost()
    {
        var b=planner.CurrentBoard;
        var old=new {b.Id,b.Name,b.ViewOffsetX,b.ViewOffsetY,b.Zoom,b.Nodes,b.Edges};
        string hash=AgentJson.Hash(AgentJson.Of(new {ActiveBoardId=b.Id,Boards=new[]{old}}));
        var before=planner.Snapshot();Assert.True(before.MatchesHash(hash));
        planner.AddText("保留手写文字",1,2);
        Assert.False(planner.Snapshot().MatchesHash(hash));
    }
    [Fact] public void ToolCatalogDispatchesInstalledModsAndFindsAlternateIngredients()
    {
        var recipe=Recipe(1,1,(3,2)) with {Ingredients=[new(3,2,[4])]};
        var dictionary=new WikiRepository([Item(1,"工具",null,recipe),Item(3,"木材"),Item(4,"矿石")]);
        using var ai=Assistant((_,_)=>throw new Exception(),dictionary);
        var s=new AiContextSnapshot{WorldKey="world-A",InstalledMods=["OnlyCode"]};
        var w=new AgentWorkspace(ai.Agent,new AiPlanParser(dictionary,ai.Agent.Search),s,new(dictionary,AdventureStage.PostMoonLord,false));
        var mods=Do(w,"list_installed_mods",new{}).GetProperty("mods");
        Assert.Contains(mods.EnumerateArray(),x=>x.GetProperty("mod").GetString()=="OnlyCode" && x.GetProperty("entry_count").GetInt32()==0);
        var found=Do(w,"search_recipes",new {query="矿石"}).GetProperty("items");
        Assert.Equal("工具",Assert.Single(found.EnumerateArray()).GetProperty("result").GetProperty("title").GetString());
        Assert.Empty(w.Changes().After);
    }
    [Fact] public void BoardHeadersReuseTheSameListUntilTheWorkspaceChanges()
    {
        for(int b=0;b<8;b++)planner.CreateBoardFromSubgraph("路线"+b,
            Enumerable.Range(0,100).Select(i=>ImportNode("n"+i)).ToArray(),[]);
        var headers=planner.BoardHeaders;Assert.Equal(planner.Boards.Select(b=>(b.Id,b.Name)),headers);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++)_ = planner.Boards.Count;
        long copying=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++)_ = planner.BoardHeaders.Count;
        long cached=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine($"100 次页签数据读取，9 张板 / 800 节点：旧入口 {copying} 字节，新入口 {cached} 字节。");
        Assert.Same(headers,planner.BoardHeaders);
        planner.RenameBoard(planner.ActiveBoardId,"新名称");Assert.Equal("新名称",planner.BoardHeaders[^1].Name);
        Assert.True(planner.Undo());Assert.Equal(headers.ToArray(),planner.BoardHeaders.ToArray());
    }
    [Fact] public async Task DifferentQueriesReturningTheSamePageEventuallySummarize()
    {
        int turn=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=System.Text.Json.JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var body=doc.RootElement;
            if(++turn<=3)
            {
                Assert.Equal("auto",body.GetProperty("tool_choice").GetString());
                return Calls(("c"+turn,"get_todo_tree",new{limit=turn}));
            }
            Assert.Equal("none",body.GetProperty("tool_choice").GetString());return Reply("已完成核对");
        });
        todos.AddCustomTask("只有这一项");
        var result=await ai.ChatAsync(Settings,"核对一下",AiChatMode.FullK);
        Assert.True(result.Success,result.ErrorMessage);Assert.Equal(4,turn);
    }
    [Fact] public void RecipeSlotUsesPrimaryAndEveryPermittedAlternative()
    {
        var owned=new Dictionary<int,int>{{1,3},{2,4},{3,8}};
        Assert.Equal(7,RecipeMaterials.CountAvailable(1,[2],owned));
        Assert.Equal(15,RecipeMaterials.CountAvailable(1,[2,3],owned));
        Assert.False(RecipeMaterials.Covers([new(1,6,[2]),new(2,2,[])],owned));
    }
}
