using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class WikiHotbarTests
{
    private static readonly float[] Scales = [1,.75f,.75f,.75f,.75f,.75f,.75f,.75f,.75f,.75f];

    [Theory]
    [InlineData(20,20,1,0)]
    [InlineData(72,72,1,0)]
    [InlineData(73,40,1,-1)]
    [InlineData(75,40,1,-1)]
    [InlineData(76,24,1,-1)]
    [InlineData(76,25,1,1)]
    [InlineData(76,65,1,-1)]
    [InlineData(438,54,1.1f,8)]
    [InlineData(420,26,1,9)]
    [InlineData(459,64,1,9)]
    [InlineData(460,64,1,-1)]
    [InlineData(660,55,1.5f,9)]
    [InlineData(490,45,1,-1)]
    public void InspectUsesTheVisibleSlot(int x,int y,float uiScale,int expected)
        => Assert.Equal(expected,WikiInteraction.HotbarSlot(x,y,uiScale,Scales,52,52));

    [Fact]
    public void AnimatedSelectTracksAllTenSlotsAndGaps()
    {
        float[] scales = [.85f,.75f,.90f,.75f,.75f,.75f,.75f,.75f,.75f,.75f];
        int[] left = [20,68,111,161,204,247,290,333,376,419];
        for(int i=0;i<10;i++)
        {
            Assert.Equal(i,WikiInteraction.HotbarSlot(left[i]+10,35,1,scales,52,52));
            Assert.Equal(-1,WikiInteraction.HotbarSlot(left[i]-1,35,1,scales,52,52));
        }
    }
}

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(AiChatMode.QuickTab)]
    [InlineData(AiChatMode.FullK)]
    public async Task CitedBoardKeepsQuestionSeparateAndReadsExactBoard(AiChatMode mode)
    {
        var original=planner.CreateBoard("Expedition");
        var one=planner.AddNode("input",50,42,count:5,note:"First annotation "+FixtureKey);
        var two=planner.AddNode("output",450,42);
        planner.AddEdge(one.Id,two.Id,"actual link");
        planner.AddText("Test banner",4,8,one.Id);
        planner.AddStroke(new(){Points=[new(5,3),new(6,4)]});
        planner.CreateBoard("Unrelated board");
        const string question="Which item is first?";
        int calls=0;
        using var ai=Assistant(async (req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var parts=doc.RootElement.GetProperty("messages").EnumerateArray()
                .Where(p=>p.GetProperty("role").GetString()=="user").Select(p=>p.GetProperty("content").GetString()!).ToArray();
            Assert.Equal(question,parts[^1]);
            var data=Assert.Single(parts,s=>s.StartsWith("Referenced planner board"));
            foreach(var value in new[]{original.Id,one.Id,two.Id,"First annotation","actual link","Test banner","points"})
                Assert.Contains(value,data,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(FixtureKey,data);
            Assert.DoesNotContain("Unrelated board",data);
            calls++;
            return Reply("It is the input.");
        });
        var opts=new AiQuestionOptions(-1,3){BoardId=original.Id};
        var result=await ai.AskWithOptions(Settings,question,mode,opts,null,default);
        Assert.True(result.Success,result.ErrorMessage);
        var saved=ai.ForMode(mode).ViewSession()!.Messages.First();
        Assert.Equal(question,saved.Content);
        Assert.Equal(original.Id,saved.QuestionOptions?.BoardId);
        Assert.Equal("Expedition",saved.QuestionOptions?.BoardName);
        Assert.Equal(1,calls);
    }

    [Fact]
    public async Task LostBoardDoesNotFallBackToAnotherBoard()
    {
        using var ai=Assistant((r,t)=>throw new Exception("No network allowed"));
        var turn=await ai.AskWithOptions(Settings,"Read this",AiChatMode.FullK,new(){BoardId="missing"},null,default);
        Assert.False(turn.Success);
        Assert.True(ai.GetActiveSession()==null || ai.GetActiveSession()!.Messages.Count==0);
    }

    [Fact]
    public void ReadEveryPageOfLongAnnotationAndStrokeWithoutMixingSections()
    {
        var n=planner.AddNode("wood",4,7,note:new string('a',420)+"END OF NOTE");
        planner.AddText("Remember",10,20,n.Id);
        planner.AddStroke(new(){Points=Enumerable.Range(0,79).Select(i=>new PlannerStrokePoint(i,i+1)).ToList()});
        using var ai=Assistant((r,t)=>throw new Exception());
        var work=Workspace(ai);
        var data=Do(work,"get_planner_state",new{});
        Assert.Contains("END OF NOTE",data.GetRawText());
        Assert.Contains("Remember",data.GetRawText());
        int count=0;
        for(int page=0;page<3;page++){
            var stroke=Do(work,"get_planner_state",new{section="strokes",limit=1,offset=page});
            var piece=stroke.GetProperty("strokes").GetProperty("items")[0];
            Assert.Equal(page,piece.GetProperty("part").GetInt32());
            count+=piece.GetProperty("points").GetArrayLength();
        }
        Assert.Equal(79,count);
        var large=planner.CurrentBoard with {Nodes=Enumerable.Repeat(n,101).ToList()};
        Assert.Contains("get_planner_state",PlannerReference.Message(large,false));
    }

    [Fact]
    public void CitedBoardRespectsStoryModeForAllAnnotationsAndLinks()
    {
        var future=Item(4956,"天顶剑") with {EnglishTitle="Zenith"};
        var books=new WikiRepository([future,Item(3,"Wood")]);
        var one=planner.AddNode("Wood",4,4,note:"Zenith");
        var two=planner.AddNode("天顶剑",10,10);
        planner.AddText("bound annotation",3,4,two.Id);
        planner.AddEdge(one.Id,two.Id,"revealing link");
        var clean=PlannerReference.Visible(planner.CurrentBoard,books,new(books,AdventureStage.PreBoss,true));
        Assert.Equal(AgentSpoilers.Hidden,Assert.Single(clean.Nodes).Note);
        Assert.Empty(clean.Texts);Assert.Empty(clean.Edges);
    }

    [Fact]
    public void TrailSeparatesRecipesStationsAndAlternativesByTheClickedRow()
    {
        var metal=Item(22,"bar",null,new WikiRecipe(11,22,1,[new(1,3,[])],[2],[]),
            new WikiRecipe(42,22,2,[new(5,4,[1])],[3],[])).RuntimeData!.Item!;
        var info=Item(1,"input").RuntimeData;
        var a=TrailRecipe.Match(metal,info,11,EntityRelationKind.DirectIngredient);
        var b=TrailRecipe.Match(metal,info,42,EntityRelationKind.DirectIngredient);
        var s=TrailRecipe.Match(metal,new(Tile:new(3,"Terraria",[])),11,EntityRelationKind.CraftingStation);
        Assert.Equal(new TrailRecipe(1,3,1,false,false,true),a);
        Assert.Equal(new TrailRecipe(2,4,2,false,true,true),b);
        Assert.True(s.Station && s.Number==2 && s.Count==0);
    }

    [Fact]
    public void SmartTrailSkipsOnlyCoveredBranchesAndRespectsYield()
    {
        var route=Recipe(101,1,(102,3),(104,1));var output=Item(101,"A",null,route);
        var tree=new WikiRepository([output,Item(102,"B",null,Recipe(102,2,(103,4))),Item(103,"C"),Item(104,"D")]);
        var open=TrailExpansion.Read(tree,output,route,new Dictionary<int,int>{{102,1}},default);
        Assert.Equal(4,open.Single(r=>r.Entry.Title=="C").Needed);
        var folded=TrailExpansion.Read(tree,output,route,new Dictionary<int,int>{{102,3}},default);
        Assert.DoesNotContain(folded,r=>r.Entry.Title=="C");
        Assert.Equal(3,folded.Single(r=>r.Entry.Title=="B").Covered);
        Assert.Contains(folded,r=>r.Entry.Title=="D");
    }

    [Fact]
    public void ManualTrailUsesTheSelectedRecipeYieldButDoesNotMultiplySmartStockAgain()
    {
        var product=Item(101,"gear",null,Recipe(101,2,(102,3)));
        var link=TrailRecipe.Match(product.RuntimeData!.Item,Item(102,"ore").RuntimeData,null,EntityRelationKind.DirectIngredient);
        var planned=link.PlanSlot(product,5,102,0);
        Assert.Equal(9,planned.Count);
        Assert.Equal(3,planned.Requirement!.Crafts);
        Assert.Equal(0,planned.Requirement.Slot);
        var covered=link.PlanSlot(product,5,102,6);
        Assert.Equal(6,covered.Count);
        Assert.Null(covered.Requirement);
    }

    [Fact]
    public void ImportedRecipeFoldHidesStationAndSoulsWithoutTreatingStationAsAnIngredient()
    {
        var nodes=new[]{"blade","terra","night","soul","anvil","other","broken"}
            .Select(key=>new PlannerImportNode(key,key,null,null)).ToArray();
        PlannerImportEdge Input(string to,string from,bool station=false) =>
            new TrailWires.Link(to,from,0,false,Kind:station?EntityRelationKind.CraftingStation:EntityRelationKind.DirectIngredient).ToPlannerEdge();
        var board=planner.CreateBoardFromSubgraph("test",nodes,[
            new TrailWires.Link("blade","terra",0,true,Kind:EntityRelationKind.DirectIngredient).ToPlannerEdge(),
            Input("terra","other"),Input("terra","broken"),Input("blade","night"),
            Input("blade","soul"),Input("blade","anvil",true)],false);
        var first=new PlannerFirstLevel();
        var one=first.Project(board,2);
        Assert.Equal(3,first.DirectCount);
        Assert.Equal(new[]{"blade","broken","other","terra"},one.Nodes.Select(n=>n.Title).Order());
        var folds=new PlannerFolds();
        var stocked=folds.Project(board,n=>n.Title=="blade",true);
        Assert.Equal(one.Nodes.Select(n=>n.Id),stocked.Nodes.Select(n=>n.Id));
        Assert.Equal(board.Nodes.Count,folds.Project(board,n=>false,false).Nodes.Count);
        var blade=board.Nodes.Single(n=>n.Title=="blade");
        Assert.True(planner.IsRecipeTreeExpanded(blade.Id));
        Assert.False(planner.ToggleNodeRecipeTree(blade.Id).Expanded);
        Assert.Equal(4,PlannerService.VisibleBoard(planner.CurrentBoard).Nodes.Count);
        Assert.True(planner.ToggleNodeRecipeTree(blade.Id).Expanded);
        Assert.Equal(7,planner.CurrentBoard.Nodes.Count);
    }

    [Fact]
    public void InputsAndUsedInNeverShareTheSameRailEvenForSingleRecipeItems()
    {
        var boxes=new Dictionary<string,TrailWires.Box>{
            ["blade"]=new(36,10,236,60),["soul"]=new(54,72,254,122),
            ["terra"]=new(54,134,254,184),["other"]=new(54,196,254,246)};
        var wires=TrailWires.Route(boxes,[new("blade","soul",0,false),
            new("blade","terra",0,true),new("blade","other",0,true)],12).ToArray();
        Assert.Equal(2,wires.Length);
        var incoming=Assert.Single(wires,w=>!w.Right);
        var outgoing=Assert.Single(wires,w=>w.Right);
        Assert.NotEqual(incoming.Port,outgoing.Port);
        var link=Assert.Single(incoming.Links);
        Assert.Equal(("soul","blade"),(link.Input,link.Result));
        Assert.Equal(new[]{"terra","other"},outgoing.Links.Select(l=>l.Result));
        Assert.All(outgoing.Links,l=>Assert.Equal("blade",l.Input));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TrailPreviewSaveAndPasteShareTheRecipeLayout(int tier)
    {
        planner.CardTier=tier;
        PlannerImportNode[] nodes=new[]{"blade","night","fear","might","sight","anvil","terra","excalibur","broken"}
            .Select(key=>new PlannerImportNode(key,key,null,null,Count:key is "fear" or "might" or "sight"?20:1)).ToArray();
        PlannerImportEdge[] edges=[new("blade","terra"),new("night","blade"),new("fear","blade"),
            new("might","blade"),new("sight","blade"),new("anvil","blade"),new("excalibur","terra"),new("broken","terra")];
        var before=planner.CurrentBoard;
        var preview=planner.PreviewPaste(nodes,edges);
        Assert.Equal(before.Id,planner.CurrentBoard.Id);
        Assert.Equal(before.Nodes.Count,planner.CurrentBoard.Nodes.Count);
        var board=planner.CreateBoardFromSubgraph("Terra",nodes,edges,false);
        Assert.Equal(3,board.Nodes.Select(n=>n.X).Distinct().Count());
        Assert.Equal(3,board.Nodes.Count(n=>n.Count==20));
        Assert.Equal(preview.Select(n=>(n.X+80,n.Y+80)),board.Nodes.Select(n=>(n.X,n.Y)));
        Assert.False(planner.RelayoutBoardUniform(false));
        CheckTreeRoutes(board.Nodes,board.Edges,false,tier);
        var copy=planner.PasteSubgraph(nodes,edges,80,80,false);
        Assert.True(copy.Min(n=>n.X)>=board.Nodes.Max(n=>n.X)+PlannerLayout.Metrics(tier).Width);
        Assert.Equal(preview.Select(n=>(n.X-preview[0].X,n.Y-preview[0].Y)),
            copy.Select(n=>(n.X-copy[0].X,n.Y-copy[0].Y)));
    }

    [Fact]
    public void ArrangeCanRepairAnOldSavedColumnWithoutRewritingItsLinks()
    {
        var ids=new[]{"blade","night","fear","might","sight","anvil","terra","excalibur","broken"};
        var old=ids.Select((key,i)=>new PlannerImportNode(key,key,null,null){
            OffsetX=i==0?0:i>6?60:30,OffsetY=i*114}).ToArray();
        var original=planner.CreateBoardFromSubgraph("old route",old,[
            new("night","blade"),new("fear","blade"),new("might","blade"),new("sight","blade"),
            new("anvil","blade"),new("blade","terra"),new("excalibur","terra"),new("broken","terra")]);
        var (w,h,_,_)=PlannerLayout.Metrics(2);
        Assert.True(planner.RelayoutBoardUniform(PlannerRoutes.PreferVertical(original,w,h)));
        var repaired=planner.CurrentBoard;
        Assert.Equal(original.Edges,repaired.Edges);
        var cards=repaired.Nodes.ToDictionary(n=>n.Id,n=>new PlannerRoutes.Card(n.X,n.Y,w,h));
        foreach(var line in PlannerRoutes.Build(cards,repaired.Edges))
            Assert.DoesNotContain(cards.Values,r=>Through(line,r));
        Assert.True(planner.Undo());
        Assert.Equal(original.Nodes,planner.CurrentBoard.Nodes);
    }

    [Fact]
    public void MovedCardsAndSharedMaterialsGetExternalRails()
    {
        var boxes=new Dictionary<string,TrailWires.Box>{
            ["a"]=new(50,10,200,60),["b"]=new(-100,80,180,130),
            ["c"]=new(72,150,230,200),["d"]=new(30,-56,150,-8)};
        var wires=TrailWires.Route(boxes,[new("a","c",1,false),new("a","d",2,false),new("d","c",0,false,true)],12).ToArray();
        Assert.Equal(3,wires.Length);
        foreach(var w in wires)foreach(var rect in boxes.Values)
            Assert.False(rect.Left<w.X && w.X<rect.Right && rect.Top<w.Bottom && w.Top<rect.Bottom);
        Assert.Equal(3,wires.Select(w=>w.X).Distinct().Count());
    }
}
