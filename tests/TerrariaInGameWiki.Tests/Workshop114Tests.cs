using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("TerrariaInGameWiki/ToggleWiki")]
    [InlineData("TerrariaInGameWiki/QuickSearch")]
    public void ToggleKeysWorkOverPanelsButDoNotLeakFromTextEntry(string action)
    {
        var input=new WikiInputFilter();
        var now=new Dictionary<string,bool>();
        var pressed=new Dictionary<string,bool>();
        bool Press(bool typing)
        {
            now[action]=pressed[action]=true;
            input.Apply(now,pressed,[],[],shield:true,typing:typing);
            return now[action] && pressed[action];
        }
        Assert.True(Press(false));
        Assert.False(Press(true));
        Assert.False(Press(false)); // A letter held across blur must not immediately close the panel.
        now[action]=pressed[action]=false;
        input.Apply(now,pressed,[],[],shield:true,typing:false);
        Assert.True(Press(false));
    }

    [Fact]
    public void CoveredPanelShieldsBothTooltipPassesButLeavesCursorAndWikiAlone()
    {
        Assert.True(WikiPointerShield.IsWorldTooltipLayer("Vanilla: Mouse Text"));
        Assert.True(WikiPointerShield.IsWorldTooltipLayer("Vanilla: Mouse Over"));
        Assert.False(WikiPointerShield.IsWorldTooltipLayer("Vanilla: Cursor"));
        Assert.False(WikiPointerShield.IsWorldTooltipLayer("TerrariaInGameWiki: Main Panel"));
    }

    [Fact]
    public void SharedQuotesNeverBecomeStockOrOverdraw()
    {
        var table=new ExchangeStock(100,new Dictionary<int,ulong>{{1,12},{2,4},{3,0}});
        var budget=new ExchangeBudget(table);
        Assert.Equal(7,budget.Reserve(1,7));
        Assert.Equal(4,budget.Reserve(2,90));
        Assert.Equal(0UL,budget.Remaining);
        Assert.Equal(100UL,table.Balance);
        Assert.Equal(0,budget.Reserve(2,1));
        Assert.Equal(0,new ExchangeBudget(table).Reserve(3,1));
        Assert.Equal(0,new ExchangeBudget(table with {Synced=false}).Reserve(2,1));
        Assert.Equal(0,new ExchangeBudget(null).Reserve(2,1));
        Assert.Equal(int.MaxValue,table.Affordable(2,ulong.MaxValue));
        Assert.Equal(0,new ExchangeBudget(table).Reserve(2,-1));
    }

    [Fact]
    public void StorageOriginsStayDistinctAndUnknownScopesAreVisible()
    {
        var stock=WorkstationStorage.Unavailable with {
            Items=new Dictionary<int,ChestMaterial>{{2,new(2,"wood",24)}},
            PersonalAtCapture=new Dictionary<int,int>{{2,13}},
            Backpack=new Dictionary<int,int>{{2,3}},TablePhysical=new Dictionary<int,int>{{2,6}},
            ModStock=new Dictionary<string,Dictionary<int,int>>{{"MagicStorage",new(){{2,15}}}},
            Table=new(1000,new Dictionary<int,ulong>{{2,5}}),MagicHearts=1
        };
        string label=stock.Describe(2);
        foreach(int value in new[]{3,4,6,9,15})Assert.Contains("×"+value,label);
        Assert.Contains("200",label);
        Assert.NotEqual(stock.RangeLabel(false,false),stock.RangeLabel(false,true));
        Assert.NotEqual(stock.RangeLabel(false,false),(stock with {Scope=ChestCoverage.Complete}).RangeLabel(false,false));
        Assert.Equal(24,stock.Items[2].Count);
        Assert.True(stock.SameOrigins(stock with {}));
        Assert.False(stock.SameOrigins(stock with {MagicHearts=2}));
        Assert.False(stock.SameOrigins(stock with {Table=stock.Table! with {Balance=90}}));
    }

    [Fact]
    public void MultiplayerMagicStorageDistinguishesNearbyTerminalAndUnknown()
    {
        var near=WorkstationStorage.Unavailable with {MagicHearts=2,Scope=ChestCoverage.OpenOnly};
        var active=near with {MagicHearts=1,MagicTerminal=true};
        var denied=active with {MagicHearts=0};
        var missing=denied with {MagicTerminal=false};
        Assert.Contains("60×60",near.RangeLabel(true,true));
        Assert.Equal(near.RangeLabel(true,true),near.RangeLabel(false,true));
        Assert.DoesNotContain("60×60",active.RangeLabel(false,true));
        Assert.NotEqual(missing.RangeLabel(false,true),denied.RangeLabel(false,true));
        Assert.NotEqual(missing.RangeLabel(false,true),WorkstationStorage.Unavailable.RangeLabel(false,true));
        Assert.False(denied.SameOrigins(missing));
        Assert.DoesNotContain("×0",missing.Describe(123));
        Assert.NotEmpty(denied.Describe(123));
    }

    [Fact]
    public void UsesPageHasDistinctOutputsNoCyclesAndOneSharedDestination()
    {
        var all=Enumerable.Range(1,20).Select(n=>Item(n,"Item "+n)).ToArray();
        void Use(int source,params int[] products)
        {
            foreach(int target in products)all[source-1].RuntimeData!.Item!.UsedIn.Add(Recipe(target,1,(source,1)));
        }
        Use(1,1,2,2,3,4,5,6,7,8,9,10,11,12,13,14);
        Use(2,1,2,3,15,16,17,18,19);
        Use(3,15);
        var lookup=new WikiRepository(all);
        var first=ProductTree.Build(lookup,all[0],0,false);
        var next=ProductTree.Build(lookup,all[0],1,false);
        var deep=ProductTree.Build(lookup,all[0],0,true);
        Assert.Equal(13,first.Total);Assert.Equal(12,first.Edges.Count);Assert.Single(next.Edges);
        Assert.Equal(14,next.Nodes.Last().ItemId);
        Assert.Equal(1,deep.Additional);
        Assert.Single(deep.Nodes,n=>n.ItemId==15);
        Assert.Equal(2,deep.Edges.Count(e=>e.ToKey=="item15"));
        Assert.DoesNotContain(deep.Edges,e=>e.ToKey=="item1");
        Assert.All(deep.Nodes,n=>Assert.True(n.Count==1 && n.LinkTarget?.ItemId>0));
        Assert.Equal(deep.Nodes.Count,deep.Nodes.Select(n=>(n.OffsetX,n.OffsetY)).Distinct().Count());
        Assert.Equal(3,first.Nodes.Select(n=>n.OffsetX).Distinct().Count());
        var importer=new PlannerService(root,lookup,todos);
        importer.SelectWorld("world-A");
        var board=importer.CreateBoardFromSubgraph("用途",first.Nodes,first.Edges,verticalLayout:true);
        Assert.Equal(first.Nodes.Count,board.Nodes.Count);Assert.Equal(first.Edges.Count,board.Edges.Count);
    }

    [Fact]
    public async Task InventoryToolSeparatesStoredItemsAndSharesEnergyAcrossItsList()
    {
        int rounds=0;
        var table=new ExchangeStock(18,new Dictionary<int,ulong>{{3,4},{4,5}});
        using var service=Assistant(async(request,ct)=>{
            if(++rounds==1)return Calls(("stock","check_inventory_items",new{items=new[]{new{entry="item:3",count=9},new{entry="item:4",count=2}}}));
            var result=Output(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct)),"stock");
            var items=result.GetProperty("items");
            Assert.Equal(6,items[0].GetProperty("owned").GetInt32());
            Assert.Equal(3,items[0].GetProperty("missing").GetInt32());
            Assert.Equal(4,items[0].GetProperty("mod_storage_included").GetProperty("MagicStorage").GetInt32());
            var one=items[0].GetProperty("exchange_not_owned");
            var two=items[1].GetProperty("exchange_not_owned");
            Assert.Equal(3,one.GetProperty("planned_units").GetInt32());
            Assert.Equal(12,one.GetProperty("estimated_cost").GetInt32());
            Assert.Equal(1,two.GetProperty("planned_units").GetInt32());
            Assert.Equal(1,two.GetProperty("remaining_energy").GetInt32());
            return Reply("已核对。");
        });
        service.Agent.GetWorkstationStorage=()=>new WorkstationStorage("单人",[],1,new Dictionary<int,ChestMaterial>{{3,new(3,"木材",4)}}){
            Table=table,TablePhysical=new Dictionary<int,int>{{3,2}},PersonalAtCapture=new Dictionary<int,int>{{3,2}},
            ModStock=new Dictionary<string,Dictionary<int,int>>{{"MagicStorage",new(){{3,4}}}},MagicHearts=1};
        var result=await service.ChatAsync(Settings,"请查一下",AiChatMode.FullK);
        Assert.True(result.Success,result.ErrorMessage);Assert.Equal(2,rounds);Assert.Equal(18UL,table.Balance);
    }

    [Fact]
    public void DossierKeepsUnknownSourceAndResolvesRealUse()
    {
        var odd=Item(99,"Hidden","TinyMod/Hidden");
        odd.RuntimeData!.Item!.UsedIn.Add(Recipe(2,1,(99,1)));
        Assert.False(ModDossier.HasSource(odd.RuntimeData.Item));
        Assert.Contains("中间件",ModDossier.Facts(odd,repo));
        odd.RuntimeData.Item.ShimmerFrom.Add(4);
        Assert.True(ModDossier.HasSource(odd.RuntimeData.Item));
    }

    [Theory]
    [InlineData("别剧透，给个提示",0,false)]
    [InlineData("这两件哪个更好？",1,false)]
    [InlineData("How do I craft it?",2,false)]
    [InlineData("How much mana?",0,true)]
    [InlineData("Which NPC sells this?",0,true)]
    [InlineData("下一步如何准备 Boss？",2,false)]
    [InlineData("这个材料值多少钱？",0,true)]
    [InlineData("比较一下武器配装",1,false)]
    [InlineData("No spoilers, how to prepare?",0,false)]
    public void AutoDepthIsTurnLocalAndFullOnly(string text,int depth,bool brief)
    {
        var choice=new AiQuestionOptions(2,3);
        var resolved=choice.ForMode(AiChatMode.FullK).Resolve(text);
        Assert.True(resolved.Automatic);
        Assert.Equal(depth,resolved.Depth);Assert.Equal(brief,resolved.FactOnly);
        Assert.Equal(-1,resolved.Topic);Assert.Equal(3,choice.Depth);
        Assert.Equal(new AiQuestionOptions(2,0),choice.ForMode(AiChatMode.QuickTab));
        Assert.Equal(new AiQuestionOptions(-1,2),new AiQuestionOptions(-1,2).Resolve(text));
    }

    [Fact]
    public void LocalBudgetKeepsConsecutivePairsAndAllTools()
    {
        AiChatMessage[] history=[new("user","a"),new("assistant","abc"),new("user","b"),new("assistant","c")];
        Assert.Equal(history.Skip(2),AiPlannerService.RecentPairs(history,4));
        Assert.Empty(AiPlannerService.RecentPairs(history,1));
        var local=(Settings with {EndpointUrl="http://localhost:1234/v1/chat/completions"}).Tune(AiRequestProfile.LowVram);
        Assert.True(local.CompactLocal);Assert.False(Settings.Tune(AiRequestProfile.LowVram).CompactLocal);
        Assert.False(local.Tune(AiRequestProfile.Default).CompactLocal);
        foreach(var web in new[]{false,true})
        {
            var standard=AgentToolCatalog.For(Settings,web);
            var lite=AgentToolCatalog.For(local,web);
            Assert.Equal(standard.Length,lite.Length);
            Assert.True(JsonSerializer.Serialize(lite).Length<JsonSerializer.Serialize(standard).Length);
            for(int i=0;i<standard.Length;i++){
                var x=JsonSerializer.SerializeToElement(standard[i]).GetProperty("function");
                var y=JsonSerializer.SerializeToElement(lite[i]).GetProperty("function");
                Assert.Equal(x.GetProperty("name").GetString(),y.GetProperty("name").GetString());
                Assert.Equal(x.GetProperty("parameters").GetProperty("required").ToString(),y.GetProperty("parameters").GetProperty("required").ToString());
            }
        }
    }

    [Fact]
    public async Task CompactRequestPreservesQuestionAndRecordedStyle()
    {
        var local=Settings with {EndpointUrl="http://localhost:1234/v1/chat/completions",Model="local",AiEnabled=true};
        var sizes=new List<int>();
        const string question="比较这两种路线";
        foreach(var profile in new[]{AiRequestProfile.Default,AiRequestProfile.LowVram})
        {
            using var service=Assistant(async(request,token)=>{
                var raw=await request.Content!.ReadAsStringAsync(token);
                var body=JsonSerializer.Deserialize<JsonElement>(raw);
                var messages=body.GetProperty("messages").EnumerateArray().ToArray();
                Assert.Equal(question,messages.Last().GetProperty("content").GetString());
                Assert.Contains("MaxLife",string.Join(" ",messages.Select(m=>m.GetProperty("content").GetString())));
                sizes.Add(raw.Length);
                return Reply("需要先核对路线。");
            });
            var result=await service.AskWithOptions(local.Tune(profile),question,AiChatMode.FullK,new(-1,3),null,default);
            Assert.True(result.Success,result.ErrorMessage);
            Assert.Contains(service.GetActiveSession()!.Messages,m=>m.Content==question && m.QuestionOptions is {Automatic:true,Depth:1});
        }
        Assert.Equal(2,sizes.Count);
        Assert.True(sizes[1]<sizes[0]);
        Console.WriteLine($"Local request size (characters) {sizes[0]} -> {sizes[1]}");
    }
}
