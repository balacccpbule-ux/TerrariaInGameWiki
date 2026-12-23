using System.Net;
using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("LM Studio",180)]
    [InlineData("Ollama",180)]
    [InlineData("DeepSeek",45)]
    [InlineData("OpenAI",45)]
    public void ProviderDefaultsAndTuningAreIndependentOfCredentials(string id,int timeout)
    {
        var initial=AiPlannerPresets.GetPreset(id) with {ApiKey=FixtureKey,ActivePersonaId="mine",StoryPlayMode=false};
        Assert.Equal(timeout,initial.TimeoutSeconds);
        var low=initial.Tune(AiRequestProfile.LowVram);
        Assert.Equal((180,12,1024),(low.TimeoutSeconds,low.ContextWindowMessages,low.MaxOutputTokens));
        var local=low.Tune(AiRequestProfile.Local);
        Assert.Equal((180,24,2048),(local.TimeoutSeconds,local.ContextWindowMessages,local.MaxOutputTokens));
        var reset=local.Tune(AiRequestProfile.Default);
        Assert.Equal((timeout,48,6144),(reset.TimeoutSeconds,reset.ContextWindowMessages,reset.MaxOutputTokens));
        Assert.Equal((id,initial.EndpointUrl,initial.Model,FixtureKey,"mine",false,false),
            (reset.ProviderPreset,reset.EndpointUrl,reset.Model,reset.ApiKey,reset.ActivePersonaId,reset.StoryPlayMode,reset.AiEnabled));
    }

    [Fact]
    public void LocalTimeoutSurvivesImportsAndExplicitCloudDefault()
    {
        Assert.True(AiProviderImporter.TryImport("http://127.0.0.1:1234/v1",Settings,out var local,out _));
        Assert.Equal(("LM Studio",180,""),(local.ProviderPreset,local.TimeoutSeconds,local.ApiKey));
        var template=AiProviderImporter.ExportTemplateJson(local with {TimeoutSeconds=95,ApiKey=FixtureKey});
        Assert.DoesNotContain(FixtureKey,template);
        Assert.True(AiProviderImporter.TryImport(template,Settings,out var imported,out _));
        Assert.Equal(95,imported.TimeoutSeconds);
        Assert.True(AiProviderImporter.TryImport("""{"model":"qwen"}""",imported,out var renamed,out _));
        Assert.Equal(95,renamed.TimeoutSeconds);
        Assert.True(AiProviderImporter.TryImport(Settings.EndpointUrl,renamed,out var cloud,out _));
        Assert.Equal(45,cloud.TimeoutSeconds);
        using var service=Assistant((_,_)=>throw new Exception("No network"));
        var file=Path.Combine(root,"ai_settings.json");
        Directory.CreateDirectory(root);
        File.WriteAllText(file,"""{"providerPreset":"LM Studio","endpointUrl":"http://localhost:1234/v1/chat/completions","model":"qwen","timeoutSeconds":45}""");
        Assert.Equal(180,service.LoadSettings().TimeoutSeconds);
        service.SaveSettings(service.LoadSettings() with {TimeoutSeconds=45,ApiKey=FixtureKey});
        Assert.Equal((45,FixtureKey),(service.LoadSettings().TimeoutSeconds,service.LoadSettings().ApiKey));
        service.SaveSettings(service.LoadSettings().Tune(AiRequestProfile.LowVram));
        Assert.Equal((180,FixtureKey),(service.LoadSettings().TimeoutSeconds,service.LoadSettings().ApiKey));
    }

    [Fact]
    public void VisitResetClearsRollingStateAndReinstatesFirstUse()
    {
        var visits=new AiVisitLimit();
        visits.Restore(VisitChoice.Enabled,2,60,1,20,[800],800);
        visits.ResetDefaults();
        Assert.Equal((VisitChoice.Undecided,0,30,2,5),(visits.Choice,visits.Openings,visits.Period,visits.Allowance,visits.Window));
        Assert.Empty(visits.Starts);
        Assert.Null(visits.WindowStart);
        Assert.True(visits.CanUse);
        Assert.False(visits.Inviting);
    }

    [Theory]
    [InlineData("LM Studio",400,"Trying to keep 9000 tokens when context overflows")]
    [InlineData("LM Studio",400,"This model's maximum context length is 8192 tokens")]
    [InlineData("Ollama",500,"input length exceeds context window")]
    [InlineData("Claude",400,"prompt is too long")]
    [InlineData("OpenAI",200,"context_length_exceeded")]
    public async Task ContextErrorsPointToHistoryWithoutLeakingResponse(string id,int status,string message)
    {
        using var service=Assistant((_,_)=>Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
            {Content=new StringContent(JsonSerializer.Serialize(new{error=new{message=message+FixtureKey}}))}));
        var result=await service.TestConnectionAsync(AiPlannerPresets.GetPreset(id) with {ApiKey=FixtureKey});
        Assert.False(result.Success);
        Assert.Contains("上下文",result.Message);
        Assert.DoesNotContain(FixtureKey,result.Message);
    }

    [Fact]
    public async Task MissingLocalServerDiffersFromCancellationAndGatewayTimeout()
    {
        var local=AiPlannerPresets.GetPreset("LM Studio");
        using var refused=Assistant((_,_)=>throw new HttpRequestException(FixtureKey));
        var failure=await refused.TestConnectionAsync(local);
        Assert.Contains("端口",failure.Message);
        Assert.DoesNotContain(FixtureKey,failure.Message);
        Assert.Contains("取消",(await refused.TestConnectionAsync(local,new CancellationToken(true))).Message);
        using var gateway=Assistant((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout)));
        Assert.Contains("服务端等待超时",(await gateway.TestConnectionAsync(local)).Message);
    }
}
