using System.Numerics;
using Xunit;
using Card=TerrariaInGameWiki.PlannerRoutes.Card;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static bool Through(PlannerRoutes.Stroke s,Card r)
    {
        return Math.Max(s.A.X,s.B.X)>r.X+0.01f && Math.Min(s.A.X,s.B.X)<r.Right-0.01f &&
               Math.Max(s.A.Y,s.B.Y)>r.Y+0.01f && Math.Min(s.A.Y,s.B.Y)<r.Bottom-0.01f;
    }

    private static void CheckTreeRoutes(List<PlannerNode> nodes,List<PlannerEdge> edges,bool vertical,int tier=2)
    {
        var (w,h,_,_)=PlannerLayout.Metrics(tier);
        var points=PlannerLayout.Forest(nodes,edges,vertical,tier);
        var cards=nodes.Select((n,i)=>(n.Id,Card:new Card((float)points[i].X,(float)points[i].Y,
            n.Scale*w,n.Scale*h,n.Note.Length>0))).ToDictionary(p=>p.Id,p=>p.Card);
        var lines=PlannerRoutes.Build(cards,edges);
        Assert.Equal(edges.Select(e=>e.ToNodeId).Distinct().Count(),lines.Count(l=>l.Arrow));
        Assert.Equal(edges.Count,lines.Count(l=>!l.Trunk));
        foreach(var line in lines)
        {
            Assert.True(line.A.X==line.B.X || line.A.Y==line.B.Y);
            Assert.NotEqual(line.A,line.B);
            if(!line.Trunk)
            {
                var card=cards[line.Edge.FromNodeId];
                Assert.Equal(vertical?new Vector2(card.CX,card.Y):new Vector2(card.Right,card.CY),line.A);
                Assert.Equal(line.Edge,PlannerRoutes.Hit(lines,(line.A+line.B)/2,1));
            }
            foreach(var (id,other) in cards)
                if(Through(line,other))Assert.Fail($"{line} through {id} {other} (vertical={vertical})");
            if(line.A.X!=line.B.X)continue;
            foreach(var hLine in lines)
            {
                if(hLine.A.Y!=hLine.B.Y)continue;
                if(line.A.X>Math.Min(hLine.A.X,hLine.B.X) && line.A.X<Math.Max(hLine.A.X,hLine.B.X) &&
                   hLine.A.Y>Math.Min(line.A.Y,line.B.Y) && hLine.A.Y<Math.Max(line.A.Y,line.B.Y))
                    Assert.Fail($"Crossing {line} / {hLine}");
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WideBranchesStayOnOneLevelAndDoNotPierceEachOther(bool vertical)
    {
        var nodes=new List<PlannerNode>{new(){Id="root",Title="r"}};
        var edges=new List<PlannerEdge>();
        void Add(string id,string parent)
        {
            nodes.Add(new(){Id=id,Title=id});
            edges.Add(new(id,id,parent));
        }
        for(int i=0;i<5;i++)
        {
            Add("b"+i,"root");
            for(int j=0;j<i+2;j++)Add($"b{i}.{j}","b"+i);
        }
        var layout=PlannerLayout.Forest(nodes,edges,vertical);
        Assert.Single(nodes.Select((n,i)=>(n,i)).Where(p=>p.n.Id.Length==2)
            .Select(p=>vertical?layout[p.i].Y:layout[p.i].X).Distinct());
        CheckTreeRoutes(nodes,edges,vertical);
    }

    [Theory]
    [InlineData(true,10)]
    [InlineData(false,10)]
    [InlineData(true,29)]
    [InlineData(false,29)]
    public void LeafGridFeedersUseGuttersAndEveryTapIsSelectable(bool vertical,int leaves)
    {
        var nodes=Enumerable.Range(0,leaves+1).Select(i=>new PlannerNode{Id=$"n{i}",Title="material",Note="note"}).ToList();
        var edges=nodes.Skip(1).Select(n=>new PlannerEdge(n.Id,n.Id,"n0")).ToList();
        CheckTreeRoutes(nodes,edges,vertical);
    }

    [Fact]
    public void SeededUnevenRecipeTreesKeepBothOrientationsClear()
    {
        var random=new Random(751);
        for(int test=0;test<100;test++)
        {
            var nodes=new List<PlannerNode>();
            var edges=new List<PlannerEdge>();
            for(int i=0;i<40;i++)
            {
                nodes.Add(new(){Id=i.ToString(),Title="part",Note=i%3==0?"station":"",
                    Scale=test%2==0?1f:random.Next(65,181)*0.01f});
                if(i>0) edges.Add(new(i.ToString(),i.ToString(),random.Next(i<test%16?1:i).ToString()));
            }
            CheckTreeRoutes(nodes,edges,true,1);
            CheckTreeRoutes(nodes,edges,false,3);
        }
    }

    [Fact]
    public void SideReferenceToAnotherProductAvoidsCardsAndPlainLinksStayDirect()
    {
        var cards=new Dictionary<string,Card>{["p"]=new(230,0,192,68),["a"]=new(0,200,192,68),
            ["b"]=new(230,200,192,68),["s"]=new(460,200,192,68)};
        PlannerEdge[] edges=[new("1","s","p"),new("2","a","p"),new("3","b","p"),
            new("shared","s","a"),new("plain","p","b"){Style=PlannerEdgeStyle.Plain}];
        var lines=PlannerRoutes.Build(cards,edges);
        Assert.False(Assert.Single(lines,s=>s.Edge.Id=="plain").Arrow);
        Assert.Single(lines,s=>s.Secondary && s.Arrow);
        foreach(var l in lines.Where(s=>s.Secondary))
            Assert.DoesNotContain(cards.Values,c=>Through(l,c));
    }

    [Fact]
    public void GeneratedTreeKeepsExistingCardsOutOfTheSpaceBetweenBranches()
    {
        var old=planner.AddNode("原有节点",230,0,note:"备注");
        var tree=planner.PasteSubgraph([ImportNode("p"),ImportNode("a"),ImportNode("b"),ImportNode("c")],
            [new("a","p"),new("b","p"),new("c","p")],0,0,verticalLayout:false);
        Assert.All(tree,n=>Assert.True(n.X>=old.X+192));
        Assert.Equal(old,planner.CurrentBoard.Nodes[0]);
    }

    [Theory]
    [InlineData(1,182)]
    [InlineData(2,230)]
    [InlineData(3,282)]
    public void RecipeGenerationAndRelayoutUseTheActiveCardSize(int tier,int pitch)
    {
        planner.CardTier=tier;
        var nodes=planner.GenerateRecipeTree(1,0,0);
        var (width,height,_,_)=PlannerLayout.Metrics(tier);
        var board=planner.CurrentBoard;
        Assert.False(PlannerRoutes.PreferVertical(board,width,height));
        foreach(var e in board.Edges)
        {
            var child=nodes.Single(n=>n.Id==e.FromNodeId);
            var parent=nodes.Single(n=>n.Id==e.ToNodeId);
            Assert.Equal((float)pitch,parent.X-child.X);
            Assert.True(child.X+width<parent.X);
        }
        Assert.False(planner.RelayoutBoardUniform(false,0,0));
        Assert.True(planner.RelayoutBoardUniform(true,0,0));
        Assert.True(PlannerRoutes.PreferVertical(planner.CurrentBoard,width,height));
        var fork=planner.Fork(todos,planner.Snapshot());
        Assert.Equal(tier,fork.CardTier);
        Assert.False(fork.RelayoutBoardUniform(true,0,0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExpandingInPlaceMovesOnlyNewNodesAndPreservesTheGroupOnRefold(bool topDown)
    {
        var product=planner.AddNode("成品",topDown?0:230,topDown?-200:0);
        var root=planner.AddNode("目标",0,0,itemId:1);
        planner.AddEdge(root.Id,product.Id);
        var blocker=planner.AddNode("原卡",topDown?0:-230,topDown?200:0);
        planner.SetNodeScale(blocker.Id,1.8f);
        var before=planner.CurrentBoard;
        Assert.True(planner.ToggleNodeRecipeTree(root.Id).Expanded);
        var expanded=planner.CurrentBoard;
        Assert.Equal(before.Nodes.Select(n=>(n.X,n.Y)),expanded.Nodes.Take(3).Select(n=>(n.X,n.Y)));
        foreach(var n in expanded.Nodes.Skip(3))
        {
            Assert.True(topDown?n.Y>root.Y:n.X<root.X);
            Assert.DoesNotContain(before.Nodes,c=>n.X<c.X+192*c.Scale && n.X+192>c.X && n.Y<c.Y+68*c.Scale && n.Y+68>c.Y);
        }
        Assert.False(planner.ToggleNodeRecipeTree(root.Id).Expanded);
        Assert.True(planner.ToggleNodeRecipeTree(root.Id).Expanded);
        Assert.Equal(expanded.Nodes,planner.CurrentBoard.Nodes);
        Assert.Equal(expanded.Edges,planner.CurrentBoard.Edges);
    }
}
