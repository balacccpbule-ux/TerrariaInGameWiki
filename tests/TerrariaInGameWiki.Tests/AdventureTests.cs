using System.Net;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void TerraBladeSelectionPreservesFourLevelsAndSharedMaterialOnce()
    {
        string[] titles=["泰拉刃","真永夜刃","真断钢剑","永夜刃","三魂","神圣锭"];
        var nodes=titles.Select((s,i)=>planner.AddNode(s,i,0)).ToArray();
        foreach(var (child,parent) in new[]{(1,0),(2,0),(3,1),(4,1),(5,3),(5,2)})
            planner.AddEdge(nodes[child].Id,nodes[parent].Id);
        var task=planner.OrganizeNodesToTodo(nodes.Select(n=>n.Id).ToArray())!;
        Assert.Equal(new[]{"真永夜刃","永夜刃","神圣锭","三魂","真断钢剑"},task.SubTasks.Select(s=>s.Title));
        var subs=JsonSerializer.SerializeToElement(task.SubTasks,WikiBundles.Json);
        Assert.Equal(new[]{1,2,3,2,1},subs.EnumerateArray().Select(s=>s.GetProperty("depth").GetInt32()));
        Assert.Equal(task.SubTasks[1].Id,subs[2].GetProperty("parentSubTaskId").GetString());
    }

    [Fact]
    public async Task NewChatUsesApprovedLoreAndHigherOutputBudget()
    {
        using var service=Assistant(async (req,ct)=>{
            using var data=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            Assert.Equal(6144,data.RootElement.GetProperty("max_tokens").GetInt32());
            var prompt=data.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
            Assert.Contains("剧情游玩模式已开启",prompt); Assert.Contains("自然表达与人味准则",prompt);
            return Reply("向下探索。");
        });
        Assert.True((await service.ChatAsync(Settings,service.CaptureContext(),[new("user","接下来呢")])).Success);
    }

    [Fact]
    public void SavingEmptyInputKeepsSameOriginCredential()
    {
        using var service=Assistant((_,_)=>throw new InvalidOperationException());
        service.SaveSettings(Settings);
        service.SaveSettings(Settings with {ApiKey="",EndpointUrl="https://api.deepseek.com:443/v1/other"});
        Assert.Equal(FixtureKey,service.LoadSettings().ApiKey);
    }
}
