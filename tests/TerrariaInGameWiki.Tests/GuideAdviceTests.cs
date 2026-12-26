using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData(AiChatMode.FullK)]
    [InlineData(AiChatMode.QuickTab)]
    [InlineData(AiChatMode.MinimalL)]
    [InlineData(AiChatMode.PlannerPopup)]
    public async Task AdviceModeIgnoresUnsolicitedMutationsEvenOnAnExplicitCreationRequest(AiChatMode mode)
    {
        int calls=0;
        using var service=Assistant(async(request,token)=>{
            using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var names=body.RootElement.GetProperty("tools").EnumerateArray()
                .Select(tool=>tool.GetProperty("function").GetProperty("name").GetString()!).ToArray();
            Assert.Contains("search_wiki",names);
            Assert.Contains("get_workstation_storage",names);
            Assert.All(names,n=>Assert.True(AgentToolCatalog.IsRead(n),n));
            return ++calls==1?Calls(("p","create_planner_board",new{title="no"}),
                ("t","create_todo_tree",new{title="no"}),("o","open_wiki_entry",new{page="planner"}),
                ("c","clear_planner_board",new{})):Reply("Here are the steps.");
        });
        var result=await service.ChatAsync(Settings with {AdviceOnly=true},"新建一张规划板，添加待办并打开规划板",mode);
        Assert.True(result.Success,result.ErrorMessage);
        Assert.True(calls>=2);
        Assert.Null(result.Agent?.Undo);
        Assert.Empty(result.Agent?.Confirmations??[]);
        Assert.Single(planner.Boards);
        Assert.Empty(todos.GetTasks());
        Assert.Equal("closed",service.Agent.GetPage().Page);
    }

    [Fact]
    public void AdviceOptionIsOffForExistingPlayersAndSurvivesConnectionProfileChanges()
    {
        using var service=Assistant((_,_)=>throw new InvalidOperationException("No connection expected"));
        Assert.False(service.LoadSettings().AdviceOnly);
        service.SaveSettings(Settings with {AdviceOnly=true});
        var reloaded=service.LoadSettings();
        Assert.True(reloaded.AdviceOnly);
        Assert.True((reloaded with {MaxOutputTokens=1024,ContextWindowMessages=12}).AdviceOnly);
        service.SaveSettings(reloaded with {AdviceOnly=false});
        Assert.False(service.LoadSettings().AdviceOnly);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void DiscoveryListsAgreeForOpenAiCompatibleAndAnthropicTools(bool local,bool web)
    {
        var settings=Settings with {EndpointUrl=local?"http://localhost:1234/v1/chat/completions":Settings.EndpointUrl,
            ContextWindowMessages=12,AdviceOnly=true};
        var available=AgentToolCatalog.Offered(settings,web).Select(s=>s.Name).ToArray();
        var wire=JsonSerializer.SerializeToElement(AgentToolCatalog.For(settings,web)).EnumerateArray()
            .Select(el=>el.GetProperty("function").GetProperty("name").GetString()!).ToArray();
        Assert.Equal(available,wire);
        Assert.Equal(web,wire.Contains("search_web"));
        Assert.All(wire,n=>Assert.True(AgentToolCatalog.IsRead(n),n));
        Assert.Contains(AgentToolCatalog.Offered(settings with {AdviceOnly=false},web),s=>s.Name=="add_planner_nodes");
    }
}
