using System.Net;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;
public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("",false,false,AdventureStage.PreBoss)]
    [InlineData("4",false,false,AdventureStage.PostEye)]
    [InlineData("4",false,true,AdventureStage.PostEvilBoss)]
    [InlineData("35",false,false,AdventureStage.PostSkeletron)]
    [InlineData("125,134",true,false,AdventureStage.EarlyHardmode)]
    [InlineData("125,134,127",true,false,AdventureStage.PostMech)]
    [InlineData("262",true,false,AdventureStage.PostPlantera)]
    [InlineData("245",true,false,AdventureStage.PostGolem)]
    [InlineData("398",true,false,AdventureStage.PostMoonLord)]
    public async Task RequestContainsCorrectStageAndOrderedVoiceLayers(string flags,bool hard,bool evil,AdventureStage expected)
    {
        var bosses=flags.Split(',',StringSplitOptions.RemoveEmptyEntries).ToDictionary(int.Parse,_=>true);
        var stage=AiPromptCatalog.StageFor(new(ProgressionStageId.PreBoss,hard,bosses,true){EvilBossMilestone=evil});
        Assert.Equal(expected,stage);
        string[] known=["这片宁静","夜晚高空","邪恶巢穴的核心","地牢的古老诅咒已被解除","随着地底","三尊冰冷","丛林深处的怒意","神庙里沉睡","笼罩泰拉瑞亚"];
        using var svc=Assistant(async (req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var prompt=json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            var markers=new[]{"自然表达与人味准则","健康界限与防幻觉底线","极简速答模式",known[(int)expected],"角色设定：巴卡","单次问答"};
            int last=-1;
            foreach(var marker in markers){int pos=prompt.IndexOf(marker,StringComparison.Ordinal);Assert.True(pos>last,marker);last=pos;}
            bool gated=stage!=AdventureStage.PostMoonLord;
            Assert.Equal(gated,prompt.Contains("本阶段禁提："));
            for(int i=0;i<known.Length;i++)Assert.Equal(!gated || i==(int)stage,prompt.Contains(known[i]));
            return Reply("查看进度。");
        },capture:()=>new(){WorldKey="world-A",Stage=stage,DefeatedMoonLord=bosses.ContainsKey(398)});
        Assert.True((await svc.ChatAsync(Settings with {ActivePersonaId="baka"},"如何推进",AiChatMode.MinimalL)).Success);
    }

    [Fact]
    public void ManualUnlockPersonasAndRichText()
    {
        var words=new WikiRepository([Item(1,"测试巨剑") with {Aliases=["神剑"]},Item(2,"测试"),Item(3,"一个"),
            Item(4,"物品甲") with {Aliases=["重名"]},Item(5,"物品乙") with {Aliases=["重名"]}]);
        using var svc=Assistant((_,_)=>throw new InvalidOperationException(),words);
        Assert.False(svc.LoadSettings().AiEnabled);Assert.True(svc.LoadSettings().StoryPlayMode);
        var builtIns=svc.GetAllPersonas();
        Assert.Equal(new[]{"nameless","baka","veteran","builder","modscholar","speedrunner"},builtIns.Select(p=>p.Id));
        Assert.All(builtIns,p=>{Assert.True(p.IsBuiltIn);Assert.False(svc.DeleteCustomPersona(p.Id));});
        Assert.False(svc.UpsertCustomPersona(new("baka","另一个","","")));
        Assert.False(svc.DeleteCustomPersona("nameless"));
        svc.SaveSettings(Settings);
        Assert.True(svc.UpsertCustomPersona(new("guide","甲","","简单说明")));
        Assert.True(svc.UpsertCustomPersona(new("guide","新角色","","请说短句")));
        var options=svc.LoadSettings() with {ActivePersonaId="guide",StoryPlayMode=false};
        svc.SaveSettings(options);
        var prompt=AiPromptCatalog.Build(options,new(),AiChatMode.PlannerPopup,"喜欢近战");
        Assert.Contains("请说短句",prompt);Assert.Contains("全量原版世界观",prompt);Assert.DoesNotContain("喜欢近战",prompt);Assert.Contains("喜欢近战",AiPromptCatalog.Build(options,new(),AiChatMode.FullK,"喜欢近战"));
        Assert.DoesNotContain("本阶段禁提：",prompt);Assert.Contains("快速 AI · 极简速答",prompt);
        Assert.True(svc.DeleteCustomPersona("guide"));Assert.Equal("nameless",svc.LoadSettings().ActivePersonaId);
        Assert.Equal(FixtureKey,svc.LoadSettings().ApiKey);
        var runs=svc.ParseAssistantRichText("一个**要点**，佩戴**神剑**，测试巨剑「重名」。\n相关词条：[[神剑]]、[[测试巨剑]]、[[重名]]");
        Assert.Contains(runs,x=>x is TextInline {Text:"要点",Bold:true,HexColor:"#FFE745"});
        Assert.Contains(runs,x=>x is LinkInline {DisplayText:"神剑",Bold:true});
        Assert.Equal(new[]{"神剑","测试巨剑","神剑","测试巨剑"},runs.OfType<LinkInline>().Select(l=>l.DisplayText));
        Assert.DoesNotContain(runs.OfType<TextInline>(),t=>t.Text.Contains("**"));
    }

    [Theory]
    [InlineData("max_tokens exceeds maximum",400,true)]
    [InlineData("invalid model",400,false)]
    [InlineData("max_tokens is unsupported",400,false)]
    [InlineData("max_tokens exceeds maximum",401,false)]
    [InlineData("max_tokens exceeds maximum",402,false)]
    [InlineData("max_tokens exceeds maximum",429,false)]
    public async Task OnlyTokenLimit400RetriesOnce(string reason,int status,bool retry)
    {
        var budgets=new List<int>();
        using var svc=Assistant(async(req,ct)=>{
            using var payload=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            budgets.Add(payload.RootElement.GetProperty("max_tokens").GetInt32());
            return new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent(reason)};
        });
        var response=await svc.ChatAsync(Settings,svc.CaptureContext(),[new("user","问题")]);
        Assert.False(response.Success);
        Assert.Equal(retry?new[]{6144,4096}:new[]{6144},budgets);
    }
    [Fact]
    public async Task LegacySpacedCredentialCannotTravelToNewOriginInHeaderOrHistory()
    {
        var disk=Path.Combine(root,"ai_settings.json");
        File.WriteAllText(disk,JsonSerializer.Serialize(new {apiKey="  "+FixtureKey+"  ",endpointUrl=Settings.EndpointUrl}));
        using var svc=Assistant(async(req,ct)=>{
            Assert.Null(req.Headers.Authorization);
            Assert.DoesNotContain(FixtureKey,await req.Content!.ReadAsStringAsync(ct));
            return Reply("好的");
        });
        var local=AiPlannerPresets.GetPreset("Ollama") with {ApiKey=FixtureKey};
        svc.SaveSettings(local);
        var answer=await svc.ChatAsync(local,"误贴 "+FixtureKey,AiChatMode.FullK);
        Assert.True(answer.Success);
        Assert.DoesNotContain(FixtureKey,svc.GetActiveSession()!.Messages[0].Content);
    }

    [Fact]
    public async Task ValidRangeErrorRetriesSuccessfullyAt4096AndKeepsOneTurn()
    {
        int calls=0;
        using var svc=Assistant(async(req,ct)=>{
            using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var budget=json.RootElement.GetProperty("max_tokens").GetInt32();
            Assert.Equal(++calls==1?16384:4096,budget);
            return calls==1?new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent(
                "Invalid max_tokens value, the valid range of max_tokens is [1, 8192]")}:Reply("成功");
        });
        var turn=await svc.ChatAsync(Settings with {MaxOutputTokens=int.MaxValue},"下一步",AiChatMode.FullK);
        Assert.True(turn.Success); Assert.Equal(2,svc.GetActiveSession()!.Messages.Count);
        Assert.Equal(1024,(Settings with {MaxOutputTokens=-1}).MaxOutputTokens);
        Assert.Equal(100,(Settings with {ContextWindowMessages=123}).ContextWindowMessages);
    }

    [Fact]
    public async Task SwitchingOriginCannotSendOldKeyEvenWhenUiPassesItsOldCopy()
    {
        var headers=new List<string?>();
        using var svc=Assistant((req,_)=>{headers.Add(req.Headers.Authorization?.Parameter);return Task.FromResult(Reply("ok"));});
        var other=Settings with {EndpointUrl="https://elsewhere.invalid/chat",ProviderPreset="Custom"};
        svc.SaveSettings(Settings);
        Assert.False((await svc.TestConnectionAsync(other)).Success);
        svc.SaveSettings(other);
        Assert.Empty(svc.LoadSettings().ApiKey);
        Assert.False((await svc.TestConnectionAsync(other)).Success);
        Assert.Empty(headers);
        var local=other with {EndpointUrl="http://localhost:11434/v1",ProviderPreset="Ollama"};
        Assert.True((await svc.TestConnectionAsync(local)).Success);Assert.Null(Assert.Single(headers));
        svc.SaveSettings(other with {ApiKey="new-test-secret"});
        Assert.True((await svc.TestConnectionAsync(svc.LoadSettings())).Success);
        Assert.Equal("new-test-secret",headers[^1]);
        svc.SaveSettings(other with {ApiKey=""},allowClearApiKey:true);
        Assert.Empty(svc.LoadSettings().ApiKey);
    }
}
