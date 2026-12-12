using Xunit;
using System.Text.Json;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiEntry EnglishArticle()=>Item(1,"示例") with {Summary="A long English sentence for the encyclopedia."};

    [Fact] public async Task InvalidTranslationCanBeRetriedEvenAfterSynchronousFailure()
    {
        int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(Reply(++calls==1?"[null]":"[\"译文\"]")));
        using var tr=new WikiTranslationService(root,ai);
        var entry=EnglishArticle();
        Assert.False((await tr.TranslateEntryAsync(entry,Settings,"zh-Hans")).Success);
        Assert.Equal("译文",(await tr.TranslateEntryAsync(entry,Settings,"zh-Hans")).Entry.Summary);
        Assert.Equal(2,calls);
    }

    [Fact] public async Task ConcurrentReadersKeepOwnRuntimeDataAndOneCanCancel()
    {
        var reply=new TaskCompletionSource<System.Net.Http.HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls=0;
        using var ai=Assistant((_,ct)=>{Interlocked.Increment(ref calls);return reply.Task.WaitAsync(ct);});
        using var tr=new WikiTranslationService(root,ai);
        var entry=EnglishArticle();using var token=new CancellationTokenSource();
        var pending=tr.TranslateEntryAsync(entry,Settings,"zh-Hans",token.Token);
        var other=entry with {RuntimeData=null,Title="另一个视图"};
        var active=tr.TranslateEntryAsync(other,Settings,"zh-Hans");
        token.Cancel();
        var cancelled=await pending.WaitAsync(TimeSpan.FromSeconds(2));
        reply.SetResult(Reply("[\"译文\"]"));
        var result=await active;
        Assert.False(cancelled.Success);Assert.True(result.Success,result.Message);
        Assert.Equal(other.Title,result.Entry.Title);Assert.Null(result.Entry.RuntimeData);
        Assert.Equal(1,calls);
        Assert.Same(entry.RuntimeData,tr.TryGetCached(entry,"zh-Hans")!.RuntimeData);
    }

    [Fact] public async Task NullOrMismatchedCacheNeverPublishesBadData()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(Reply("[\"译文\"]")));
        var e=EnglishArticle();
        using(var writer=new WikiTranslationService(root,ai))Assert.True((await writer.TranslateEntryAsync(e,Settings,"zh-Hans")).Success);
        string file=Directory.GetFiles(Path.Combine(root,"Translations"),"*.json",SearchOption.AllDirectories).Single();
        var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        using var reader=new WikiTranslationService(root,ai);
        json["segments"]=null;File.WriteAllText(file,json.ToJsonString());
        Assert.Null(reader.TryGetCached(e,"zh-Hans"));
        json["segments"]=new System.Text.Json.Nodes.JsonArray("错误词条");json["entryId"]="other";
        File.WriteAllText(file,json.ToJsonString());Assert.Null(reader.TryGetCached(e,"zh-Hans"));
    }

    [Fact] public async Task BatchScansOffThreadCancelsCleanlyAndCanStartAgain()
    {
        int calls=0;
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            Assert.Equal("disabled",doc.RootElement.GetProperty("thinking").GetProperty("type").GetString());
            Assert.False(doc.RootElement.TryGetProperty("tools",out _));
            if(Interlocked.Increment(ref calls)==1){started.SetResult();await Task.Delay(Timeout.Infinite,ct);}
            return Reply("[\"译文\"]");
        });
        using var tr=new WikiTranslationService(root,ai);
        var entry=EnglishArticle();var cfg=Settings with{AiEnabled=true};
        Assert.True(tr.StartBatch([entry,entry],cfg,"zh-Hans"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(tr.StartBatch([entry],cfg,"zh-Hans"));
        tr.CancelBatch();
        await WaitForBatch();
        Assert.Equal(0,tr.BatchDone);Assert.Equal(0,tr.BatchFailed);Assert.Equal(1,tr.BatchTotal);
        Assert.True(tr.StartBatch([entry],cfg,"zh-Hans"));
        await WaitForBatch();
        Assert.Equal(1,tr.BatchDone);Assert.Equal(0,tr.BatchFailed);Assert.Equal(2,calls);
        Assert.Equal("译文",tr.TryGetCached(entry,"zh-Hans")!.Summary);
        async Task WaitForBatch()
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            while(tr.BatchRunning)await Task.Delay(10,timeout.Token);
        }
    }
    [Fact] public async Task SameArticleSynchronousNetworkFailureCanRetry()
    {
        int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(++calls==1?Reply("malformed"):Reply("[\"成功\"]")));
        using var tr=new WikiTranslationService(root,ai);
        var entry=EnglishArticle();
        Assert.False((await tr.TranslateEntryAsync(entry,Settings,"zh-Hans")).Success);
        Assert.True((await tr.TranslateEntryAsync(entry,Settings,"zh-Hans")).Success);
        Assert.Equal(2,calls);
    }
    [Fact] public async Task AnthropicReplyDoesNotLeakAnUnparsedToolInvocationIntoChat()
    {
        using var ai=Assistant((_,_)=>Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content=new StringContent("{\"content\":[{\"type\":\"tool_use\",\"name\":\"get_world_context\",\"id\":\"same\",\"input\":{}},{\"type\":\"tool_use\",\"name\":\"get_world_context\",\"id\":\"same\",\"input\":{}}]}")
        }));
        var cfg=AiPlannerPresets.GetPreset("Claude") with{ApiKey=FixtureKey};
        var result=await ai.ChatAsync(cfg,"查进度",AiChatMode.FullK);
        Assert.False(result.Success);Assert.Null(ai.GetActiveSession());
    }

    [Fact] public void ImportPreservesModelAndDoesNotCrossProviderBoundaries()
    {
        var current=Settings with {Model="my-local-choice"};
        Assert.True(AiProviderImporter.TryImport("API_KEY=new-value",current,out var keyOnly,out _));
        Assert.Equal(current.Model,keyOnly.Model);
        Assert.True(AiProviderImporter.TryImport("https://openrouter.ai/api/v1",current,out var router,out _));
        Assert.Equal("OpenRouter",router.ProviderPreset);Assert.Equal("",router.ApiKey);
        Assert.Equal(AiPlannerPresets.Find("OpenRouter")!.DefaultModel,router.Model);
        Assert.Equal("https://example.org/v1/chat/completions?api-version=2",AiProviderImporter.NormalizeEndpoint("https://example.org/v1?api-version=2"));
        Assert.False(AiProviderImporter.TryImport("http://example.org/v1",current,out var invalid,out _));
        Assert.Equal(current,invalid);
        Assert.False(AiProviderImporter.TryImport("GEMINI_API_KEY=one\nBASE_URL=https://api.anthropic.com",current,out _,out _));
        Assert.False(AiProviderImporter.TryImport("OPENAI_API_KEY=one\nGEMINI_API_KEY=two",current,out _,out _));
    }
}
