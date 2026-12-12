using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Fact] public async Task QuickQuestionsAreStatelessExemptFromWebAndKeepFullTranscript()
    {
        var requests=new List<JsonElement>();
        using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            requests.Add(json.RootElement.Clone());return Reply("独立答复");
        });
        await ai.ChatAsync(Settings,"FULL_MARKER",AiChatMode.FullK);
        var fullId=ai.GetActiveSession()!.Id;
        string path=Directory.GetFiles(root,"ai_sessions.json",SearchOption.AllDirectories).Single();
        var before=File.ReadAllBytes(path);
        foreach(var mode in new[]{AiChatMode.QuickTab,AiChatMode.MinimalL,AiChatMode.PlannerPopup})
        {
            await ai.ChatAsync(Settings,"QUICK_MARKER",mode);
            var second=await ai.ChatAsync(Settings,"新提问",mode);Assert.True(second.Success,second.ErrorMessage);
            var body=requests[^1];Assert.Equal("disabled",body.GetProperty("thinking").GetProperty("type").GetString());
            Assert.DoesNotContain("search_web",body.GetProperty("tools").GetRawText());
            string messages=body.GetProperty("messages").GetRawText();
            Assert.DoesNotContain("FULL_MARKER",messages);Assert.DoesNotContain("QUICK_MARKER",messages);
            Assert.Equal(2,ai.ForMode(mode).GetActiveSession()!.Messages.Count);
            ai.ForMode(mode).ClearPortable();Assert.Null(ai.ForMode(mode).GetActiveSession());
        }
        Assert.Equal("enabled",requests[0].GetProperty("thinking").GetProperty("type").GetString());Assert.Contains("search_web",requests[0].GetProperty("tools").GetRawText());
        Assert.Equal(fullId,ai.GetActiveSession()!.Id);Assert.Equal(before,File.ReadAllBytes(path));
    }

    [Fact] public async Task FullSettingsCanDisableBothCapabilitiesWithoutEnablingThemInQuick()
    {
        using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            Assert.Equal("disabled",json.RootElement.GetProperty("thinking").GetProperty("type").GetString());
            Assert.DoesNotContain("search_web",json.RootElement.GetProperty("tools").GetRawText());
            return Reply("本地回答");
        });
        var options=Settings with {FullDeepThinking=false,FullWebSearch=false};
        Assert.True((await ai.ChatAsync(options,"使用本地资料",AiChatMode.FullK)).Success);
        Assert.True((await ai.ChatAsync(Settings,"从头回答",AiChatMode.QuickTab)).Success);
    }

    [Fact] public async Task FullSearchInvokesDedicatedProviderToolAndFastModeRejectsInventedSearch()
    {
        int n=0,nativeCalls=0;using var ai=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var body=json.RootElement;
            var tools=body.GetProperty("tools");n++;
            if(tools[0].GetProperty("type").GetString()=="deepseek_web_search"){
                nativeCalls++;Assert.Equal(1,tools.GetArrayLength());Assert.DoesNotContain("PLAYER_PRIVATE_MARK",body.GetRawText());
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"choices\":[{\"message\":{\"content\":\"公开来源答复\",\"server_tool_calls\":[{\"type\":\"deepseek_web_search\"}]}}]}",Encoding.UTF8,"application/json")};
            }
            if(n is 1 or 4)return Calls(("w","search_web",new{query="泰拉瑞亚公开更新公告"}));
            var data=Output(body,"w");
            if(n==3)Assert.Equal("DeepSeek 联网搜索",data.GetProperty("source").GetString());else Assert.True(data.TryGetProperty("error",out _));
            return Reply("完成");
        });
        Assert.True((await ai.ChatAsync(Settings,"联网查更新，PLAYER_PRIVATE_MARK",AiChatMode.FullK)).Success);
        Assert.True((await ai.ChatAsync(Settings,"联网查更新",AiChatMode.QuickTab)).Success);
        Assert.Equal(1,nativeCalls);
    }
}
