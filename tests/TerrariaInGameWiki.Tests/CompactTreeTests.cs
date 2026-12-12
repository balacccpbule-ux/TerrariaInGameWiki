using Xunit;
namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(192,68,230,114,true)]
    [InlineData(192,68,230,114,false)]
    [InlineData(108,48,128,76,true)]
    [InlineData(108,48,128,76,false)]
    [InlineData(144,60,172,87,true)]
    [InlineData(108.1f,48.1f,108.1f,48.1f,true)]
    public void SharedLayoutKeepsLeafGridsCompactAndBranchesSeparate(float w,float h,float sx,float sy,bool topDown)
    {
        var keys=new List<string>{"goal","branch","shared","free","other","r1","r2","r3"};
        keys.AddRange(Enumerable.Range(0,10).Select(i=>"leaf"+i));
        keys.AddRange(Enumerable.Range(0,6).Select(i=>"deep"+i));
        var edges=new List<(string,string)>{("branch","goal"),("shared","branch"),("shared","other"),
            ("r1","r2"),("r2","r3"),("r3","r1")};
        edges.AddRange(keys.Where(k=>k.StartsWith("leaf")).Select(k=>(k,"goal")));
        edges.AddRange(keys.Where(k=>k.StartsWith("deep")).Select(k=>(k,"branch")));
        planner.AddNode("原卡",50,50);
        string path=PlannerPath();var before=File.ReadAllBytes(path);
        int changes=0;planner.Changed+=()=>changes++;
        var positions=planner.ComputeUniformTreeLayout(keys,edges,w,h,sx,sy,topDown);
        var independent=PlannerLayout.ComputeUniformTreeLayout(keys,edges,w,h,sx,sy,topDown);
        Assert.Equal(keys.Count,positions.Count);
        float Cross(string k)=>topDown?positions[k].X:positions[k].Y;
        float Along(string k)=>topDown?positions[k].Y:-positions[k].X;
        foreach(var k in keys) Assert.Equal(positions[k],independent[k]);
        for(int i=0;i<keys.Count;i++) foreach(var j in keys.Skip(i+1))
            Assert.True(Math.Abs((double)positions[keys[i]].X-positions[j].X)>=w ||
                        Math.Abs((double)positions[keys[i]].Y-positions[j].Y)>=h,$"{keys[i]} overlaps {j}");
        var rows=keys.Where(k=>k.StartsWith("leaf")).GroupBy(Along).OrderBy(g=>g.Key).ToArray();
        Assert.Equal(new[]{8,2},rows.Select(g=>g.Count()));
        foreach(var row in rows) Assert.True(Math.Abs((row.Min(Cross)+row.Max(Cross))/2-(Cross("leaf0")+Cross("leaf7"))/2)<.001);
        Assert.True(Along("branch")>Along("goal") && Along("shared")>Along("branch"));
        var subtree=keys.Where(k=>k.StartsWith("leaf") || k.StartsWith("deep") || k is "branch" or "shared").ToArray();
        Assert.True(Math.Abs(Cross("goal")-(subtree.Min(Cross)+subtree.Max(Cross))/2)<.001);
        Assert.Equal(0,changes);Assert.Equal(before,File.ReadAllBytes(path));
    }

    [Fact]
    public void PublicLayoutChecksDimensionsAndPreservesClassicSmallTrees()
    {
        string[] keys=["p","a","b","c","d"];
        var edges=keys.Skip(1).Select(k=>(k,"p")).ToArray();
        var positions=planner.ComputeUniformTreeLayout(keys,edges,108,48,120,60);
        Assert.All(keys.Skip(1),k=>Assert.Equal(60,positions[k].Y));
        Assert.Equal((180f,0f),positions["p"]);
        Assert.ThrowsAny<ArgumentException>(()=>planner.ComputeUniformTreeLayout(keys,edges,108,48,100,60));
        Assert.ThrowsAny<ArgumentException>(()=>planner.ComputeUniformTreeLayout(keys,edges,108,48,120,float.NaN));
        Assert.ThrowsAny<ArgumentException>(()=>planner.ComputeUniformTreeLayout(keys,edges,0,48,120,60));
        Assert.ThrowsAny<ArgumentException>(()=>planner.ComputeUniformTreeLayout(["x","x"],[],108,48,120,60));
        Assert.Empty(planner.ComputeUniformTreeLayout([],[],108,48,120,60));
        var root=planner.AddNode("无关甲",0,0);
        var any=planner.AddNode("无关乙",0,114);
        Assert.NotNull(planner.AddStyledEdge(root.Id,any.Id,PlannerEdgeStyle.Plain));
        Assert.NotNull(planner.AddEdge(any.Id,root.Id));
    }

    [Fact]
    public void SeededForestsWithExtraParentsAndCyclesNeverOverlap()
    {
        var random=new Random(795);
        var keys=Enumerable.Range(0,60).Select(i=>i.ToString()).ToArray();
        for(int sample=0;sample<24;sample++)
        {
            var edges=new List<(string,string)>();
            for(int i=1;i<keys.Length;i++)
                if(i%12!=0) edges.Add((keys[i],keys[random.Next(i)]));
            for(int i=0;i<20;i++) edges.Add((keys[random.Next(keys.Length)],keys[random.Next(keys.Length)]));
            bool vertical=sample%2==0;
            var layout=PlannerLayout.ComputeUniformTreeLayout(keys,edges,108,48,108,48,vertical);
            for(int i=0;i<keys.Length;i++) foreach(var k in keys.Skip(i+1))
                Assert.True(Math.Abs(layout[k].X-layout[keys[i]].X)>=108 || Math.Abs(layout[k].Y-layout[keys[i]].Y)>=48);
        }
    }

    [Fact]
    public void RecipeImportAndRelayoutAllMatchThePublicGeometry()
    {
        var tree=planner.GenerateRecipeTree(1,0,0);
        var edges=planner.CurrentBoard.Edges.Select(e=>(e.FromNodeId,e.ToNodeId)).ToArray();
        var points=planner.ComputeUniformTreeLayout(tree.Select(n=>n.Id).ToArray(),edges,192,68,230,126,false);
        foreach(var n in tree) Assert.Equal(points[n.Id],(n.X,n.Y));
        Assert.False(planner.RelayoutBoardUniform(false,0,0));
        var board=planner.CreateBoardFromSubgraph("同图",tree.Select(n=>ImportNode(n.Id)).ToArray(),
            edges.Select(e=>new PlannerImportEdge(e.FromNodeId,e.ToNodeId)).ToArray(),false);
        for(int i=0;i<tree.Count;i++) Assert.Equal((tree[i].X+80,tree[i].Y+80),(board.Nodes[i].X,board.Nodes[i].Y));
    }
}
