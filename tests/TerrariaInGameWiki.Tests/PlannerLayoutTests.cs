using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void TenDirectLeavesFormTwoCenteredRowsInsteadOfOneWideRow()
    {
        var inputs=Enumerable.Range(0,11).Select(i=>ImportNode("n"+i)).ToArray();
        var edges=inputs.Skip(1).Select(n=>new PlannerImportEdge(n.LocalKey,"n0")).ToArray();
        var board=planner.CreateBoardFromSubgraph("十种材料",inputs,edges);
        var rows=board.Nodes.Skip(1).GroupBy(n=>n.Y).OrderBy(g=>g.Key).ToArray();
        Assert.Equal(new[]{8,2},rows.Select(g=>g.Count()));
        Assert.Equal(1610f,board.Nodes.Max(n=>n.X)-board.Nodes.Min(n=>n.X));
        foreach(var row in rows) Assert.Equal(board.Nodes[0].X,(row.Min(n=>n.X)+row.Max(n=>n.X))/2);
        NoOverlap(board.Nodes);
    }

    private static PlannerImportNode ImportNode(string key,float? x=null,float? y=null) =>
        new(key,key,null,null){OffsetX=x,OffsetY=y};

    private string PlannerPath()=>Assert.Single(Directory.GetFiles(Path.Combine(root,"Saves"),"*_planner.json"));
    private static void NoOverlap(IReadOnlyList<PlannerNode> nodes)
    {
        for(int i=0;i<nodes.Count;i++)
            for(int j=i+1;j<nodes.Count;j++)
                Assert.True(Math.Abs(nodes[i].X-nodes[j].X)>=192f || Math.Abs(nodes[i].Y-nodes[j].Y)>=68f,
                    $"Cards {nodes[i].Title} and {nodes[j].Title} overlap");
    }

    [Fact]
    public void MoveNodesValidatesBeforeOneCommitAndPreservesOtherBoards()
    {
        var first=planner.ActiveBoardId;
        var a=planner.AddNode("a",0,0);
        var b=planner.AddNode("b",100,200);
        planner.CreateBoard("other"); var other=planner.AddNode("other",10,20);
        planner.SwitchBoard(first);
        string path=PlannerPath(); int changes=0;
        planner.Changed+=()=>changes++;
        Assert.True(planner.MoveNodes(new Dictionary<string,(float,float)>{
            [a.Id]=(-2,8),[b.Id]=(-2,8),[other.Id]=(13,13),["missing"]=(5,6)}));
        Assert.Equal(1,changes);
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal((-2f,8f),(n.X,n.Y)));
        Assert.Equal(10,planner.Boards.Single(x=>x.Id!=first).Nodes[0].X);
        File.SetLastWriteTimeUtc(path,new DateTime(2001,1,1,0,0,0,DateTimeKind.Utc));
        var stamp=File.GetLastWriteTimeUtc(path);
        byte[] saved=File.ReadAllBytes(path);
        Assert.False(planner.MoveNodes(new Dictionary<string,(float,float)>{[a.Id]=(-2,8),["unknown"]=(0,0)}));
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            Assert.ThrowsAny<ArgumentException>(()=>planner.MoveNodes(new Dictionary<string,(float,float)>{
                [a.Id]=(10,10),["missing"]=(0,bad)}));
        Assert.Equal(1,changes); Assert.Equal(saved,File.ReadAllBytes(path)); Assert.Equal(stamp,File.GetLastWriteTimeUtc(path));
        planner.SelectWorld("world-A");
        Assert.All(planner.CurrentBoard.Nodes,n=>Assert.Equal((-2f,8f),(n.X,n.Y)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExplicitOffsetsRemainRigidIncludingInternalOverlap(bool vertical)
    {
        var anchor=planner.AddNode("已有",420,285);
        PlannerImportNode[] inputs=[ImportNode("a",-60,-30),ImportNode("b",-56,-26),ImportNode("c",220,85)];
        PlannerImportEdge[] edges=[new("a","c"),new("b","c",PlannerEdgeStyle.Plain)];
        int changes=0;planner.Changed+=()=>changes++;
        var imported=planner.PasteSubgraph(inputs,edges,200,200,vertical);
        Assert.Equal(1,changes);
        float dx=imported[0].X-140,dy=imported[0].Y-170;
        Assert.True(vertical?dx==0 && dy>0:dy==0 && dx>0);
        for(int i=0;i<inputs.Length;i++)
        {
            Assert.Equal(200+inputs[i].OffsetX!.Value+dx,imported[i].X);
            Assert.Equal(200+inputs[i].OffsetY!.Value+dy,imported[i].Y);
            NoOverlap(new[]{anchor,imported[i]});
        }
        var board=planner.CreateBoardFromSubgraph("另存",inputs,edges,vertical);
        Assert.Equal(2,changes);
        Assert.Equal((20f,50f),(board.Nodes[0].X,board.Nodes[0].Y));
        Assert.Equal((24f,54f),(board.Nodes[1].X,board.Nodes[1].Y));
        Assert.True(planner.RelayoutBoardUniform(vertical)); NoOverlap(planner.CurrentBoard.Nodes);
    }

    [Fact]
    public void ExplicitTouchingAnOldCardDoesNotShiftTheGroup()
    {
        planner.AddNode("已有",100,100);
        var n=Assert.Single(planner.PasteSubgraph([ImportNode("a",192,0)],[],100,100));
        Assert.Equal((292f,100f),(n.X,n.Y));
    }

    [Fact]
    public void InvalidOffsetsHaveNoSideEffectsOnEitherImportPath()
    {
        var old=planner.AddNode("existing",80,80);
        var original=planner.ActiveBoardId;
        string path=PlannerPath();
        File.SetLastWriteTimeUtc(path,new DateTime(2001,1,1,0,0,0,DateTimeKind.Utc));
        var stamp=File.GetLastWriteTimeUtc(path); var bytes=File.ReadAllBytes(path);
        int events=0; planner.Changed+=()=>events++;
        PlannerImportNode[][] bad=[
            [ImportNode("a"),ImportNode("b",0,0)], [ImportNode("a",1,2),ImportNode("b")],
            [ImportNode("a",null,0)], [ImportNode("a",0,null)],
            [ImportNode("a",float.NaN,0)], [ImportNode("a",0,float.PositiveInfinity)]];
        foreach(var nodes in bad)
        {
            Assert.ThrowsAny<ArgumentException>(()=>planner.PasteSubgraph(nodes,[],0,0));
            Assert.ThrowsAny<ArgumentException>(()=>planner.CreateBoardFromSubgraph("bad",nodes,[]));
        }
        Assert.Equal(0,events); Assert.Equal(original,planner.ActiveBoardId);
        Assert.Equal(old.Id,Assert.Single(Assert.Single(planner.Boards).Nodes).Id);
        Assert.Equal(bytes,File.ReadAllBytes(path)); Assert.Equal(stamp,File.GetLastWriteTimeUtc(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutomaticLayoutCentersBranchesAndIsIdempotent(bool topDown)
    {
        // Input order differs from traversal order. The middle branch is three slots wide.
        var imports=new[]{"cc","q","c","leaf","a","b","aa","bb","island","root"}.Select(k=>ImportNode(k)).ToArray();
        PlannerImportEdge[] edges=[new("a","root"),new("b","root"),new("c","root"),
            new("aa","b"),new("bb","b"),new("cc","b"),new("leaf","q"),new("island","root",PlannerEdgeStyle.Plain)];
        int events=0;planner.Changed+=()=>events++;
        var board=planner.CreateBoardFromSubgraph("树",imports,edges,topDown);
        Assert.Equal(1,events); NoOverlap(board.Nodes);
        var map=board.Nodes.ToDictionary(n=>n.Title);
        float Across(string id)=>topDown?map[id].X:map[id].Y;
        float Level(string id)=>topDown?map[id].Y:-map[id].X;
        Assert.Equal((Across("a")+Across("c"))/2,Across("root"));
        Assert.Equal((Across("aa")+Across("cc"))/2,Across("b"));
        Assert.Equal(Across("b")-Across("a"),Across("c")-Across("b"));
        Assert.Equal(Across("bb")-Across("aa"),Across("cc")-Across("bb"));
        Assert.Equal(topDown?230f:126f,Across("bb")-Across("aa"));
        Assert.Equal(topDown?126f:230f,Level("a")-Level("root"));
        Assert.Equal(Level("root"),Level("q")); Assert.Equal(Level("root"),Level("island"));
        Assert.Equal(Level("a"),Level("c"));
        var p=PlannerPath(); File.SetLastWriteTimeUtc(p,new DateTime(2001,1,1,0,0,0,DateTimeKind.Utc));
        var stamp=File.GetLastWriteTimeUtc(p);
        Assert.False(planner.RelayoutBoardUniform(topDown)); Assert.Equal(stamp,File.GetLastWriteTimeUtc(p));
        Assert.True(planner.RelayoutBoardUniform(!topDown,0,0));Assert.Equal(2,events);
        Assert.False(planner.RelayoutBoardUniform(!topDown,0,0)); Assert.Equal(2,events);
        var before=planner.CurrentBoard;
        planner.SelectWorld("world-A");
        Assert.Equal(before.Nodes,planner.CurrentBoard.Nodes);Assert.Equal(before.Edges,planner.CurrentBoard.Edges);
    }

    [Fact]
    public void DiamondAndCycleChooseTheFirstSafeParentWithoutLosingEdges()
    {
        var nodes=new[]{"root","left","right","shared","a","b","c","isolated"}.Select(k=>ImportNode(k)).ToArray();
        PlannerImportEdge[] edges=[new("left","root"),new("right","root"),new("shared","right"),new("shared","left"),
            new("a","b"),new("b","c"),new("c","a"),new("isolated","c",PlannerEdgeStyle.Plain,"参考")];
        var board=planner.CreateBoardFromSubgraph("图",nodes,edges);
        NoOverlap(board.Nodes); Assert.Equal(edges.Length,board.Edges.Count);
        Assert.Equal(edges.Select(e=>(e.Style,e.Label)),board.Edges.Select(e=>(e.Style,e.Label)));
        var map=board.Nodes.ToDictionary(n=>n.Title);
        foreach(var (source,saved) in edges.Zip(board.Edges))
            Assert.Equal((map[source.FromKey].Id,map[source.ToKey].Id),(saved.FromNodeId,saved.ToNodeId));
        Assert.Equal(map["right"].X,map["shared"].X);
        Assert.Equal((map["left"].X+map["right"].X)/2,map["root"].X);
        Assert.True(map["c"].Y<map["b"].Y && map["b"].Y<map["a"].Y);
        Assert.Equal(map["c"].Y,map["isolated"].Y);
        Assert.False(planner.RelayoutBoardUniform());
    }

    [Fact]
    public void FailedDiskWriteDoesNotPublishPartialPositionChanges()
    {
        var a=planner.AddNode("a",10,20);var b=planner.AddNode("b",30,40);
        var path=PlannerPath();var bytes=File.ReadAllBytes(path); File.Move(path,path+".saved"); Directory.CreateDirectory(path);
        int events=0; planner.Changed+=()=>events++;
        try
        {
            var ex=Record.Exception(()=>planner.MoveNodes(new Dictionary<string,(float,float)>{[a.Id]=(1,2),[b.Id]=(3,4)}));
            Assert.True(ex is IOException or UnauthorizedAccessException);
            Assert.Equal(0,events);Assert.Equal(new[]{(10f,20f),(30f,40f)},planner.CurrentBoard.Nodes.Select(n=>(n.X,n.Y)));
        }
        finally { Directory.Delete(path); File.Move(path+".saved",path); }
        Assert.Equal(bytes,File.ReadAllBytes(path));
    }

    [Fact]
    public void DeepChainsUseIterativeLayout()
    {
        const int length=4096;
        var nodes=Enumerable.Range(0,length).Select(i=>ImportNode("n"+i)).ToArray();
        var edges=Enumerable.Range(1,length-1).Select(i=>new PlannerImportEdge(nodes[i].LocalKey,nodes[i-1].LocalKey)).ToArray();
        var board=planner.CreateBoardFromSubgraph("长链",nodes,edges);
        Assert.Equal(length,board.Nodes.Count);
        Assert.Equal(80+(length-1)*126,board.Nodes[^1].Y);
        Assert.False(planner.RelayoutBoardUniform());
        var next=planner.PasteSubgraph(nodes,edges,80,80);
        Assert.True(next[0].Y>=board.Nodes[^1].Y+68);
        Assert.Equal((length-1)*126,next[^1].Y-next[0].Y);
    }
}
