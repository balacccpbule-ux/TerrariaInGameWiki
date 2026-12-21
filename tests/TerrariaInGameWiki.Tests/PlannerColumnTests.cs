using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static (List<PlannerNode> Nodes,List<PlannerEdge> Edges) RecipeFan(int groups,int branches,int leaves)
    {
        var nodes=new List<PlannerNode>();
        var edges=new List<PlannerEdge>();
        string Add(string? product)
        {
            string id=nodes.Count.ToString();
            nodes.Add(new(){Id=id,Title=id,Note="selected recipe"});
            if(product!=null)edges.Add(new(id,id,product,"原料"));
            return id;
        }
        var root=Add(null);
        for(int i=0;i<groups;i++)
        {
            var group=Add(root);
            for(int j=0;j<branches;j++)
            {
                var part=Add(group);
                for(int k=0;k<leaves;k++)Add(part);
            }
        }
        return (nodes,edges);
    }

    [Theory]
    [InlineData(4,7,7,2)]
    [InlineData(3,4,4,1)]
    [InlineData(4,7,7,3)]
    public void BroadRecipesUseBothAxesAndKeepClearChannels(int groups,int branches,int leaves,int tier)
    {
        var (nodes,edges)=RecipeFan(groups,branches,leaves);
        var xy=PlannerLayout.Forest(nodes,edges,false,tier);
        var (w,h,_,_)=PlannerLayout.Metrics(tier);
        double width=xy.Max(p=>p.X)+w,height=xy.Max(p=>p.Y)+h+PlannerLayout.NoteReserve;
        Assert.InRange(width/height,1.2,3.3);
        Assert.True(height<5000);
        Assert.Equal(xy,PlannerLayout.Forest(nodes,edges,false,tier));
        Assert.All(edges,e=>Assert.True(xy[int.Parse(e.FromNodeId)].X+w<xy[int.Parse(e.ToNodeId)].X));
        CheckTreeRoutes(nodes,edges,false,tier);
    }

    [Fact]
    public void MultipleRecipesRemainSeparateAndBothFitTheSameBoard()
    {
        var (a,edges)=RecipeFan(3,4,4);
        var b=a.Select(n=>n with {Id="b"+n.Id}).ToList();
        var second=edges.Select(e=>new PlannerEdge("b"+e.Id,"b"+e.FromNodeId,"b"+e.ToNodeId,"原料")).ToList();
        var nodes=a.Concat(b).ToList();
        edges.AddRange(second);
        var p=PlannerLayout.Forest(nodes,edges,false);
        Assert.True(p.Max(z=>z.Y)<5000);
        Assert.True(p.Max(z=>z.X)>p.Max(z=>z.Y));
        CheckTreeRoutes(nodes,edges,false);
    }

    [Fact]
    public void AspectAwareReflowPreservesCustomCardsAndIsUndoable()
    {
        var (nodes,edges)=RecipeFan(4,5,4);
        var board=planner.CreateBoardFromSubgraph("recipe",nodes.Select(n=>ImportNode(n.Id)).ToArray(),
            edges.Select(e=>new PlannerImportEdge(e.FromNodeId,e.ToNodeId)).ToArray(),false);
        Assert.False(planner.RelayoutBoardUniform(false));
        var root=board.Nodes[0];
        planner.MoveNodes(new Dictionary<string,(float X,float Y)>{{root.Id,(-35,-50)}});
        var saved=planner.CurrentBoard.Nodes.Select(n=>(n.X,n.Y)).ToArray();
        planner.LayoutAspect=3.1f;
        Assert.True(planner.RelayoutBoardUniform(false));
        Assert.False(planner.RelayoutBoardUniform(false));
        Assert.Equal(board.Edges,planner.CurrentBoard.Edges);
        Assert.True(planner.Undo());
        Assert.Equal(saved,planner.CurrentBoard.Nodes.Select(n=>(n.X,n.Y)));
    }

    [Fact]
    public void EveryColumnKeepsNotesClearAndTracesFollowOriginalRails()
    {
        var (nodes,edges)=RecipeFan(4,7,7);
        var points=PlannerLayout.Forest(nodes,edges,false);
        var cards=nodes.Select((n,i)=>(n.Id,card:new PlannerRoutes.Card((float)points[i].X,(float)points[i].Y,192,68,true)))
            .ToDictionary(t=>t.Id,t=>t.card);
        var lines=PlannerRoutes.Build(cards,edges);
        foreach(var line in lines)
            foreach(var c in cards.Values)
                if(Through(line,c with {Height=c.Foot-c.Y}))Assert.Fail($"{line} cuts through {c}");
        var branch=new PlannerBranches(new PlannerBoard{Nodes=nodes,Edges=edges},nodes[1].Id);
        var highlighted=PlannerRoutes.Trace(cards,edges,lines,branch.Edges);
        Assert.NotEmpty(highlighted);
        foreach(var segment in highlighted)
        {
            Assert.Contains(segment.Edge.Id,branch.Edges);
            Assert.Contains(lines,s=>OnSegment(s,segment.A) && OnSegment(s,segment.B));
        }
        static bool OnSegment(PlannerRoutes.Stroke s,System.Numerics.Vector2 p)=>
            p.X>=Math.Min(s.A.X,s.B.X) && p.X<=Math.Max(s.A.X,s.B.X)
            && p.Y>=Math.Min(s.A.Y,s.B.Y) && p.Y<=Math.Max(s.A.Y,s.B.Y);
    }
}
