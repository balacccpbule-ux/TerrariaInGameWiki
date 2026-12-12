using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("我要合成4个成品","4")]
    [InlineData("成品的配方，我想做四个","4")]
    [InlineData("合成成品×4","4")]
    public async Task RequestedOutputUsesWholeRecipeBatches(string question,string requested)
    {
        var recipe=Recipe(10,3,(11,4));
        var catalog=new WikiRepository([Item(10,"成品",null,recipe),Item(11,"矿石")]);
        using var ai=Assistant((_,_)=>throw new Exception(),catalog);var w=Workspace(ai);
        await w.CaptureWorkshopInputs(default);
        var v=Assert.Single(w.VerifyRecipes(question,[catalog.GetById("item:10")!],null)!.Choices);
        Assert.Equal(8,v.Materials[0].Needed);Assert.Equal(6,v.Yield);
        Assert.Contains(requested,v.Summary()+v.Instructions());
    }
    [Fact] public void InputStackIsNotInterpretedAsTargetOutput()
    {
        var e=Item(1,"火把");
        Assert.Null(RecipeOutputCount.Read("我有4个木材，火把怎么做？",e,true));
        Assert.Equal(24,RecipeOutputCount.Read("想制作二十四个火把。",e,true));
        Assert.Throws<InvalidOperationException>(()=>RecipeOutputCount.Read("合成0个火把",e,true));
    }

    [Fact] public void SummonChecksUseTheNamedItemAndLeaveHypotheticalsAlone()
    {
        var eye=new AiSummonStatus("可疑眼球","克苏鲁之眼","夜晚","现在是白天");
        var crown=new AiSummonStatus("史莱姆王冠","史莱姆王","昼夜均可","现在是白天，可用");
        var context=new AiContextSnapshot{CarriedSummons=[eye,crown]};
        Assert.Equal(eye,Assert.Single(AiPlannerService.CurrentSummons("克苏鲁之眼现在能召吗？",context)));
        Assert.Equal(crown,Assert.Single(AiPlannerService.CurrentSummons("史莱姆王冠此刻能用吗？",context)));
        Assert.Empty(AiPlannerService.CurrentSummons("假如是夜晚，可疑眼球能用吗？",context));
    }

    [Fact] public async Task ItemAndTileWithTheSameNameResolveToTheInventoryItemOnly()
    {
        var catalog=new WikiRepository([Item(8,"火把"),new WikiEntry{Id="tile:4",Title="火把",Kind=WikiEntryKind.Tile}]);
        using var ai=Assistant((_,_)=>throw new Exception(),catalog);
        ai.Agent.GetBackpack=()=>[new(0,8,"火把",7),new(1,8,"火把",4)];
        var answer=await ai.ChatAsync(Settings with{AiEnabled=true},"只数我背包里的火把：两叠合起来多少？排除箱子和储物栏，只说数量。",AiChatMode.MinimalL);
        Assert.True(answer.Success,answer.ErrorMessage);Assert.Equal("火把 ×11。",answer.AssistantText);
        Assert.Null(AgentWorkspace.CountedBackpackText("在规划板上标记背包里的火把数量。"));
        Assert.Null(AgentWorkspace.CountedBackpackText("背包里火把和召唤物各几件，哪件能用？"));
    }

    [Fact] public async Task OpenPreparationCarriesActualBagTotalsWithoutPriorChat()
    {
        using var ai=Assistant(async(req,ct)=>{
            string text=(await req.Content!.ReadAsStringAsync(ct));
            using var json=System.Text.Json.JsonDocument.Parse(text);
            var msgs=json.RootElement.GetProperty("messages").EnumerateArray().Select(m=>m.GetProperty("content").GetString()).ToArray();
            Assert.Contains(msgs,m=>m!=null && m.Contains("矿石 ×11") && !m.Contains(" ×99"));
            return Reply("核对完毕。");
        });
        ai.Agent.GetBackpack=()=>[new(1,4,"矿石",7),new(2,4,"矿石",4)];
        Assert.True((await ai.ChatAsync(Settings with{AiEnabled=true},"参考背包给一点准备建议。",AiChatMode.QuickTab)).Success);
    }

    [Fact] public async Task BackpackAdviceKeepsStorageOutOfContextAndOfInventoryTools()
    {
        int rounds=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=System.Text.Json.JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var body=doc.RootElement;if(++rounds==1)return Calls(("inventory","check_inventory_items",new{items=new[]{new{entry="矿石",count=15}}}));
            var data=Output(body,"inventory").GetProperty("items")[0];Assert.Equal(11,data.GetProperty("backpack").GetInt32());Assert.Equal(4,data.GetProperty("missing").GetInt32());
            Assert.False(data.TryGetProperty("station_chests",out _));return Reply("建议先准备背包里的材料。");
        });
        ai.Agent.GetBackpack=()=>[new(1,4,"矿石",7),new(2,4,"矿石",4)];
        ai.Agent.GetWorkstationStorage=()=>throw new Exception("Should not read storage for a backpack-only question");
        var result=await ai.ChatAsync(Settings,"按我背包的矿石给备战建议，箱子里的不算。",AiChatMode.QuickTab);Assert.True(result.Success,result.ErrorMessage);
    }
    [Fact] public void RangedPreparationUsesActualAmmoSlotsAndKeepsEquipmentAlternativesOutOfTheAnswer()
    {
        var king=new AiSummonStatus("史莱姆王冠","史莱姆王","昼夜","当前可用"){Dodge=AiDodgePattern.SlimeTeleport};
        var ctx=new AiContextSnapshot{CarriedSummons=[king]};
        BackpackSlot[] bag=[new(1,1,"木弓",1){ShootsArrows=true},new(2,2,"木箭",19){IsArrow=true},new(4,2,"木箭",12){IsArrow=true},new(6,8,"火把",60)];
        var advice=QuickBossAdvice.Archery("按背包里的弓和木箭给一条对付史莱姆王的准备建议",ctx,bag)!;
        string answer=advice.Answer("箭用完拿火把打，铁锭可以做铁箭。");
        Assert.Contains("木箭 ×31",answer);Assert.Contains("木弓 ×1",answer);Assert.DoesNotContain("火把",answer);Assert.DoesNotContain("铁锭",answer);Assert.Equal(1,answer.Count(c=>c=='•'));
    }
    [Fact] public void VerifiedDodgeAdviceRejectsInventedMechanicsAndHonorsAValidSelection()
    {
        var eye=new AiSummonStatus("可疑眼球","克苏鲁之眼","夜晚","现在是白天。"){Dodge=AiDodgePattern.EyeCharge};
        var advice=QuickBossAdvice.For("打过一次还能召吗？二阶段冲刺怎么躲？",[eye])!;
        var text=advice.Answer("撞墙会晕。\n{\"tactic_ids\":[2,2,99]}");
        Assert.DoesNotContain("撞墙会晕",text);Assert.Contains("穿过物块",text);Assert.Contains("再次手动召唤",text);
        Assert.Null(QuickBossAdvice.For("二阶段怎么躲，武器选哪一把？",[eye]));
    }

    [Fact] public async Task PlainBackpackCountReadsOnlyTheChosenItemAndNeverCallsTheProvider()
    {
        using var ai=Assistant((_,_)=>throw new Exception("unexpected inference"));
        slots.Add((4,99));ai.Agent.GetBackpack=()=>[new(0,4,"矿石",7),new(2,4,"矿石",4),new(8,3,"木材",5)];
        var reply=await ai.ChatAsync(Settings with{AiEnabled=true},"背包里矿石分了两叠，各有多少、合计多少？别算箱子。",AiChatMode.QuickTab);
        Assert.True(reply.Success,reply.ErrorMessage);Assert.Contains("11",reply.AssistantText);Assert.Contains("7",reply.AssistantText);Assert.Contains("4",reply.AssistantText);Assert.DoesNotContain("99",reply.AssistantText);
    }
}