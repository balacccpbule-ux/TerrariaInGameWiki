using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void UiLocalesHaveStableFallbackAndMatchingPlaceholders()
    {
        Assert.Equal("pt",WikiUi.Normalize("pt-BR"));
        Assert.Equal("zh",WikiUi.Normalize("zh-Hans"));
        Assert.Equal("en",WikiUi.Normalize("unknown"));
        Assert.Equal(29,WikiUi.Native.Concat(WikiUi.Additional).Select(x=>x.Code).Distinct().Count());
        Assert.True(WikiUi.Labels.Count>160);
        foreach(var (source,row) in WikiUi.Labels)
        {
            string[] Args(string x)=>Regex.Matches(x,@"\{\d+(?::\w+)?\}").Select(m=>m.Value).Order().ToArray();
            Assert.Equal(WikiUi.Native.Length-1,row.Length);
            foreach(var v in row)
            {
                Assert.Equal(Args(source),Args(v));
                Assert.False(string.IsNullOrWhiteSpace(v));
                _=string.Format(v,12,34,56);
            }
        }
        foreach(string code in new[]{"zh","../de","unlisted"})Assert.Empty(new UiTranslation(root,code).Sources);
        Assert.NotEmpty(new UiTranslation(root,"en").Sources);
        Assert.DoesNotContain("Planner",new UiTranslation(root,"de").Sources);
        Assert.Contains("Planner",new UiTranslation(root,"nl").Sources);
        Assert.Equal(UiSources.All.Length,UiSources.All.Distinct().Count());
    }

    [Fact]
    public void UiLanguageCacheIsOptionalAndValidated()
    {
        Assert.Equal("auto",UiTranslation.Preference(root));
        UiTranslation.Write(Path.Combine(root,"language.txt"),"../../outside");
        Assert.Equal("auto",UiTranslation.Preference(root));
        UiTranslation.Write(Path.Combine(root,"language.txt"),"fr");
        Assert.Equal("fr",UiTranslation.Preference(root));
        var dutch=new UiTranslation(root,"nl");
        var path=Path.Combine(root,"ui-v1-nl.json");
        File.WriteAllText(path,"{");
        Assert.Empty(dutch.Load());
        File.WriteAllText(path,"{\"Planner\":\"Planbord\",\"Home\":\"[i:45]\",\"Not a UI label\":\"Hidden\"}");
        var cache=dutch.Load();
        Assert.Single(cache);
        Assert.Equal("Planbord",cache["Planner"]);
        Assert.Empty(new UiTranslation(root,"tr").Load());
    }

    [Fact]
    public void UiRejectsSpoofingMissingDuplicateAndNumericChanges()
    {
        string[] batch=["Home","Page 2","Back"," Wiki ","Apply","View","A","B"];
        var decoded=UiTranslation.Decode(batch,"```json\n{\"0\":\"X\",\"0\":\"Y\",\"1\":\"Seite 4\",\"2\":\"a\\nb\",\"3\":\"Info\",\"4\":\"[i:1]\",\"5\":\"{0}\",\"6\":\"\\u202Eback\",\"7\":\"https://x\",\"999\":\"Extra\"}\n```");
        Assert.Equal(" Info ",Assert.Single(decoded).Value);
        Assert.Empty(UiTranslation.Decode(batch,"not json"));
        Assert.Empty(UiTranslation.Decode(batch,"[]"));
    }

    [Fact]
    public async Task UiTranslatorUsesOnlyFixedLabelsOverTheRealRequestPath()
    {
        var work=new UiTranslation(root,"nl");
        int calls=0;
        using var service=Assistant(async(req,ct)=>{
            using var payload=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var m=payload.RootElement.GetProperty("messages");
            Assert.Equal(2,m.GetArrayLength());
            var prompt=m[0].GetProperty("content").GetString();
            Assert.Contains("Nederlands",prompt);
            var labels=JsonSerializer.Deserialize<Dictionary<int,string>>(m[1].GetProperty("content").GetString()!)!;
            Assert.InRange(labels.Count,1,24);
            Assert.All(labels.Values,v=>Assert.Contains(v,UiSources.All));
            calls++;
            return Reply(calls==1?"{\"0\":\"Start\"}":"bad json");
        },capture:()=>throw new Exception("UI requests cannot capture game state"));
        int n=await work.FillAsync(async(system,input,ct)=>
            (await service.CompleteRawAsync(Settings,system,input,ct,3000)).Content,_=>{},default);
        Assert.Equal(2,calls);
        Assert.Equal(1,n);
        var key=Assert.Single(work.Load()).Key;
        Assert.Equal("Start",work.Load()[key].Trim());
        int resumed=await work.FillAsync((_,s,ct)=>{
            var batch=JsonSerializer.Deserialize<Dictionary<int,string>>(s)!;
            Assert.DoesNotContain(key,batch.Values);
            return Task.FromResult<string?>(null);
        },_=>{},default);
        Assert.Equal(1,resumed);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>work.FillAsync((_,_,_)=>throw new Exception(),_=>{},cts.Token));
        Assert.Single(work.Load());
    }

    [Theory]
    [InlineData("nl")]
    [InlineData("en")]
    [InlineData("ru")]
    public async Task UiBatchIsResumableAndNeverRechargesForCachedLabels(string language)
    {
        var work=new UiTranslation(root,language);
        int calls=0;
        Task<string?> Translate(string prompt,string input,CancellationToken token)
        {
            calls++;
            var batch=JsonSerializer.Deserialize<Dictionary<int,string>>(input)!;
            Assert.All(batch.Values,v=>Assert.True(UiSources.All.Contains(v)||UiSources.Hints.Contains(v)));
            var replies=batch.ToDictionary(x=>x.Key,x=>"OK"+string.Concat(x.Value.Where(char.IsDigit)));
            return Task.FromResult<string?>(JsonSerializer.Serialize(replies));
        }
        var total=await work.FillAsync(Translate,_=>{},default);
        Assert.Equal(work.Sources.Length,total);
        Assert.Equal(total,new UiTranslation(root,language).Load().Count);
        Assert.Equal(total,await work.FillAsync(Translate,_=>{},default));
        Assert.Equal((total+23)/24,calls);
    }
}
