using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(null,1f)]
    [InlineData("0.01",1f)]
    [InlineData("-1",1f)]
    [InlineData("\"NaN\"",1f)]
    [InlineData("\"Infinity\"",1f)]
    [InlineData("\"-Infinity\"",1f)]
    [InlineData("0.2",0.65f)]
    [InlineData("3",1.80f)]
    public void ReadLegacyNodeScale(string? field,float expected)
    {
        string json="{\"title\":\"x\""+(field==null?"":",\"scale\":"+field)+"}";
        Assert.Equal(expected,JsonSerializer.Deserialize<PlannerNode>(json,WikiBundles.Json)!.Scale);
    }

    [Fact]
    public void ScalePreservesManualCoordinatesAndNotifiesOncePerChange()
    {
        var a=planner.AddNode("A",25,35);
        int changes=0;
        planner.Changed+=()=>changes++;
        Assert.False(planner.SetNodeScale(a.Id,float.NaN));
        Assert.False(planner.SetNodeScale(a.Id,float.PositiveInfinity));
        Assert.False(planner.SetNodeScale("missing",2));
        Assert.True(planner.SetNodeScale(a.Id,-10));
        Assert.False(planner.SetNodeScale(a.Id,0.2f));
        Assert.True(planner.SetNodeScale(a.Id,4));
        Assert.False(planner.SetNodeScale(a.Id,4));
        Assert.Equal(2,changes);
        planner.SelectWorld("world-A");
        var saved=Assert.Single(planner.CurrentBoard.Nodes);
        Assert.Equal((25f,35f,1.8f),(saved.X,saved.Y,saved.Scale));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScaledForestAndRigidPasteClearRealFootprints(bool vertical)
    {
        var a=planner.AddNode("A",0,0);
        var b=planner.AddNode("B",0,0);
        var c=planner.AddNode("C",0,0);
        planner.SetNodeScale(a.Id,1.8f); planner.SetNodeScale(b.Id,1.3f);
        planner.AddEdge(a.Id,c.Id); planner.AddEdge(b.Id,c.Id);
        Assert.True(planner.RelayoutBoardUniform(vertical,0,0));
        var board=planner.CurrentBoard;
        static bool Overlaps(PlannerNode a,PlannerNode b)=>a.X<b.X+192*b.Scale && b.X<a.X+192*a.Scale &&
            a.Y<b.Y+68*b.Scale && b.Y<a.Y+68*a.Scale;
        foreach(var n in board.Nodes) Assert.DoesNotContain(board.Nodes,m=>m!=n && Overlaps(n,m));
        a=board.Nodes.Single(n=>n.Id==a.Id);
        var pasted=planner.PasteSubgraph([new("x","X",null,null){OffsetX=0,OffsetY=0},
            new("y","Y",null,null){OffsetX=42,OffsetY=17}],[],a.X+200,a.Y+76,vertical);
        Assert.Equal((42f,17f),(pasted[1].X-pasted[0].X,pasted[1].Y-pasted[0].Y));
        foreach(var n in pasted) Assert.DoesNotContain(board.Nodes,m=>Overlaps(n,m));
    }

    [Fact]
    public void OrganizationUsesCurrentBoardAndSavesTypedHierarchyOnce()
    {
        var other=planner.AddNode("外板",0,0);
        planner.CreateBoard("当前板");
        var main=planner.AddNode("挑战",0,0,npcId:4,note:"克眼");
        var mat=planner.AddNode("合金",0,80,itemId:100,count:3,note:"收集");
        var mine=planner.AddNode("矿石",0,10,itemId:4,count:2);
        planner.AddEdge(mine.Id,mat.Id); planner.AddEdge(mat.Id,main.Id);
        int changes=0; todos.Changed+=()=>changes++;
        Assert.Null(planner.OrganizeNodesToTodo(["missing",other.Id]));
        var task=planner.OrganizeNodesToTodo([mine.Id,main.Id,mat.Id,mat.Id,other.Id],"忽略",false)!;
        Assert.Equal(1,changes);
        Assert.Equal(("挑战","克眼",4,false),(task.Title,task.Note,task.TargetNpcId,task.PinnedToHud));
        Assert.Equal(main.LinkTarget,task.LinkTarget);
        Assert.Equal(new[]{"合金","矿石"},task.SubTasks.Select(s=>s.Title));
        Assert.Equal(("Example/Ingot",3,mat.Icon,mat.LinkTarget),(task.SubTasks[0].TargetModItemFullName,
            task.SubTasks[0].RequiredCount,task.SubTasks[0].Icon,task.SubTasks[0].LinkTarget));
        slots.Add((100,3));
        Assert.True(todos.EvaluateSubTaskProgress(task.SubTasks[0]).IsReady);
        Assert.False(task.SubTasks[0].IsCompleted);
        var single=planner.OrganizeNodesToTodo([mat.Id,mat.Id],pinToHud:false)!;
        Assert.Equal(2,changes);
        Assert.Equal(("收集",100,"Example/Ingot",false),(single.Note,single.TargetItemId,single.TargetModItemFullName,single.PinnedToHud));
        todos.SelectWorld("world-A");
        Assert.Equal(2,todos.GetTasks().Count);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("multiple")]
    [InlineData("cycle")]
    [InlineData("disconnectedCycle")]
    [InlineData("cycleWithExit")]
    public void NonHierarchicalSelectionKeepsEveryChild(string shape)
    {
        var a=planner.AddNode("A",0,0,itemId:1);
        var b=planner.AddNode("B",0,80,itemId:2);
        var c=planner.AddNode("C",200,80);
        if(shape=="plain") planner.AddStyledEdge(b.Id,a.Id,PlannerEdgeStyle.Plain);
        if(shape=="multiple") planner.AddEdge(b.Id,a.Id);
        if(shape is "cycle" or "disconnectedCycle" or "cycleWithExit")
        {
            planner.AddEdge(a.Id,b.Id); planner.AddEdge(b.Id,a.Id);
            if(shape=="cycleWithExit") planner.AddEdge(b.Id,c.Id);
            if(shape=="cycle") {planner.AddEdge(c.Id,a.Id); planner.AddEdge(b.Id,c.Id);}
        }
        int changes=0; todos.Changed+=()=>changes++;
        string? title=shape=="plain"?null:"本周计划";
        var t=planner.OrganizeNodesToTodo([a.Id,b.Id,c.Id],title)!;
        Assert.Equal(title??"规划整理：A 等 3 项",t.Title);
        Assert.Null(t.TargetItemId);
        Assert.Equal(new[]{"A","B","C"},t.SubTasks.Select(s=>s.Title).Order());
        Assert.Equal(1,changes);
    }
}
