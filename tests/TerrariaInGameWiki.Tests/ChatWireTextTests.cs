using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private const string LeakedCall="<｜｜DSML｜｜ calls>\n<｜｜DSML｜｜ invoke name=\"check_inventory_items\">\n<｜｜DSML｜｜ parameter name=\"items\" string=\"false\">[{";

    [Theory]
    [InlineData("chongxkanwodbeibao")]
    [InlineData("重新看我的背包")]
    [InlineData("背包里有什么？")]
    public async Task BareInventoryQueryReadsOnlyFreshBackpackAndDoesNotGuessItems(string text)
    {
        using var ai=Assistant((_,_)=>throw new Exception("裸背包查询不需要端点"));
        var contents=new List<BackpackSlot>{new(1,3,"木材",2),new(11,3,"木材",6),new(51,4,"矿石",3)};
        slots.Add((3,1000)); // Combined bag + banks for the existing named-material tool.
        ai.Agent.GetBackpack=()=>contents;
        var first=await ai.ChatAsync(Settings with {AiEnabled=true},text,AiChatMode.FullK);
        Assert.True(first.Success,first.ErrorMessage);
        Assert.Contains("木材 ×8",first.AssistantText);Assert.Contains("矿石 ×3",first.AssistantText);
        Assert.DoesNotContain("1000",first.AssistantText);Assert.Equal("读取背包清单",Assert.Single(first.Agent!.ExecutedActions));Assert.Null(first.Agent.Undo);
        contents.Clear();
        var fresh=await ai.ChatAsync(Settings with {AiEnabled=true},text,AiChatMode.MinimalL);
        Assert.Equal("背包是空的。",fresh.AssistantText);
        ai.Agent.GetBackpack=()=>null;
        var unavailable=await ai.ChatAsync(Settings with {AiEnabled=true},text,AiChatMode.PlannerPopup);
        Assert.False(unavailable.Success);Assert.Contains("无法读取",unavailable.ErrorMessage);
    }

    [Fact]
    public async Task ContextualBackpackToolProvidesQuantitiesAndFiltersStorySpoilers()
    {
        int i=0;
        using var ai=Assistant(async(req,ct)=>{
            if(++i==1)return Calls(("bag","get_backpack_contents",new{}));
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var bag=Output(doc.RootElement,"bag");
            var item=Assert.Single(bag.GetProperty("items").EnumerateArray());
            Assert.Equal(6,item.GetProperty("stack").GetInt32());Assert.Equal(13,item.GetProperty("slot").GetInt32());
            Assert.Equal("木材",item.GetProperty("title").GetString());Assert.True(bag.GetProperty("some_hidden").GetBoolean());
            return Reply("可以用这些木材制作平台。");
        });
        ai.Agent.GetBackpack=()=>[new(13,3,"木材",6),new(2,757,"泰拉刃",1)];
        var turn=await ai.ChatAsync(Settings with {StoryPlayMode=true},"根据我的背包给个建议",AiChatMode.FullK);
        Assert.True(turn.Success,turn.ErrorMessage);Assert.Equal(2,i);Assert.Null(turn.Agent!.Undo);
    }

    [Fact]
    public async Task PrintedMarkupBesideARealToolCallOnlyDispatchesTheStructuredCall()
    {
        int i=0;
        using var ai=Assistant(async(req,ct)=>{
            if(++i==1)
            {
                var msg=new {role="assistant",content=LeakedCall,tool_calls=new[]{
                    new{id="actual",type="function",function=new{name="get_world_context",arguments="{}"}}}};
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{choices=new[]{new{message=msg}}}))};
            }
            var body=await req.Content!.ReadAsStringAsync(ct);
            using var request=JsonDocument.Parse(body);
            Assert.DoesNotContain("DSML",request.RootElement.GetProperty("messages").ToString());
            Assert.True(Output(request.RootElement,"actual").TryGetProperty("world",out _));
            return Reply("已读取世界进度。");});
        var reply=await ai.ChatAsync(Settings,"看进度",AiChatMode.FullK);
        Assert.True(reply.Success);Assert.Equal("核对存档进度",Assert.Single(reply.Agent!.ExecutedActions));
    }

    [Fact]
    public void LegacyMessagesHideWireTextWithoutChangingStoredOrPlayerText()
    {
        var row=new AiStoredMessage("assistant",LeakedCall,DateTimeOffset.UtcNow);
        Assert.DoesNotContain("DSML",row.ReadableContent());Assert.Equal(LeakedCall,row.Content);
        Assert.Equal(LeakedCall,(row with {Role="user"}).ReadableContent());
        Assert.Equal("DSML 是一种格式",(row with {Content="DSML 是一种格式"}).ReadableContent());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedFinalCanRecoverOnceAndNeverExecutesPrintedCalls(bool recovered)
    {
        int step=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            if(++step==1)return Calls(("stage","create_todo_tree",new{title="一次"}));
            if(step==2)return Reply(LeakedCall);
            Assert.Equal("none",doc.RootElement.GetProperty("tool_choice").GetString());
            Assert.DoesNotContain("DSML",doc.RootElement.GetProperty("messages").ToString());
            return Reply(recovered?"处理完成。":LeakedCall);});
        var turn=await ai.ChatAsync(Settings,"整理一下",AiChatMode.FullK);
        Assert.Equal(3,step);Assert.Equal(recovered,turn.Success);
        Assert.Equal(recovered?1:0,todos.GetTasks().Count);
        Assert.DoesNotContain("DSML",turn.AssistantText);
    }
}
