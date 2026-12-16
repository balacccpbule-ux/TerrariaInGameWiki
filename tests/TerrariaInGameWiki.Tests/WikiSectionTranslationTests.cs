using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WikiEntry ChapterArticle() => EnglishArticle() with
    {
        Summary="",
        Sections=[
            new("intro","Overview",[new ParagraphBlock([new TextInline("A long English paragraph about items.")])]),
            new("content","Content",[new ParagraphBlock([new TextInline("Press the button to activate the effect.")])]),
            new("tips","Tips",[new ParagraphBlock([new TextInline("Keep it inside your inventory.")])]),
            new("wiki-source","Source",[new ParagraphBlock([new TextInline("Source never goes to the AI")])])
        ]
    };

    [Fact]
    public async Task MissingEnglishGetsOneRetryThenSurvivesReloadAsPartial()
    {
        var inputs = new List<string[]>();
        using var ai = Assistant(async (req,ct)=>
        {
            var items = await TranslationItems(req,ct);
            inputs.Add(items.EnumerateObject().Select(x=>x.Value.GetString()!).ToArray());
            return Reply(inputs.Count switch
            {
                1 => """{"0":"概述","1":"A long English paragraph about items."}""",
                2 => """{"0":"A long English paragraph about items."}""",
                3 => """{"0":"内容","1":"按下按钮即可激活效果。"}""",
                4 => """{"0":"提示","1":"请放在物品栏中。"}""",
                _ => """{"0":"物品介绍。"}"""
            });
        });
        var e=ChapterArticle();
        using var tr=new WikiTranslationService(root,ai);
        var progress = new List<int>();
        var initial=await tr.TranslateAsync(e,Settings,"zh-Hans",default,null,false,(_,count)=>progress.Add(count));
        Assert.False(initial.Success);
        Assert.True(initial.HasTranslation);
        Assert.Equal(3,initial.Total);
        Assert.Equal(2,initial.Completed);
        Assert.Equal(new[]{0,0,1},progress);
        Assert.Equal(new[]{"概述","内容","提示","Source"},initial.Entry.Sections.Select(s=>s.Heading));
        Assert.Same(e.Sections[^1],initial.Entry.Sections[^1]);
        Assert.Equal(4,inputs.Count);
        Assert.Equal(new[]{"A long English paragraph about items."},inputs[1]);
        using var reader=new WikiTranslationService(root,ai);
        Assert.Equal(WikiChapterState.Partial,reader.Inspect(e,"zh-Hans").Chapters[0]);
        Assert.Null(reader.TryGetCached(e,"zh-Hans"));
        var repaired=await reader.TranslateEntryAsync(e,Settings,"zh-Hans");
        Assert.True(repaired.Success,repaired.Message);
        Assert.Equal(3,repaired.Completed);
        Assert.Equal(5,inputs.Count);
        Assert.Equal(inputs[1],inputs[4]);
        Assert.NotNull(reader.TryGetCached(e,"zh-Hans"));
        Assert.True((await reader.TranslateEntryAsync(e,Settings,"zh-Hans")).FromCache);
        Assert.Equal(5,inputs.Count);
    }

    [Fact]
    public async Task ChapterFailureDoesNotPreventLaterSectionsAndRefreshDoesNotEraseGoodCache()
    {
        var entry=ChapterArticle();
        var requests = new List<string>();
        using var ai=Assistant(async(req,ct)=>{
            var items=await TranslationItems(req,ct);
            requests.Add(items.GetProperty("0").GetString()!);
            if (requests.Count is 2 or 6) return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
            return Reply(JsonSerializer.Serialize(new[] {"章节","翻译正文 "+new string('好',requests.Count)}));
        });
        using var tr=new WikiTranslationService(root,ai);
        var partial=await tr.TranslateEntryAsync(entry,Settings,"zh-Hans");
        Assert.False(partial.Success);
        Assert.Equal(2,partial.Completed);
        Assert.Equal("Content",partial.Entry.Sections[1].Heading);
        Assert.Equal("章节",partial.Entry.Sections[2].Heading);
        using var reader=new WikiTranslationService(root,ai);
        var next=await reader.TranslateSectionAsync(entry,Settings,1,"zh-Hans");
        Assert.True(next.Success,next.Message);
        Assert.Equal(3,next.Completed);
        var redo=await reader.RetranslateEntryAsync(entry,Settings,"zh-Hans");
        Assert.False(redo.Success);
        Assert.Equal(3,redo.Completed);
        string Body(WikiEntry e,int i)=>WikiTranslationUnit.VisibleText(((ParagraphBlock)e.Sections[i].Blocks.Single()).Inlines);
        Assert.Equal(Body(next.Entry,1),Body(redo.Entry,1));
        Assert.NotEqual(Body(next.Entry,2),Body(redo.Entry,2));
        Assert.Equal(new[]{"Overview","Content","Tips","Content","Overview","Content","Tips"},requests);
        var one=await reader.TranslateSectionAsync(entry,Settings,1,"zh-Hans",force:true);
        Assert.Equal(8,requests.Count);
        Assert.NotEqual(Body(redo.Entry,1),Body(one.Entry,1));
        Assert.Equal(Body(redo.Entry,2),Body(one.Entry,2));
        Assert.False((await reader.TranslateSectionAsync(entry,Settings,3,"zh-Hans")).Success);
        Assert.Equal(8,requests.Count);
    }

    [Fact]
    public async Task MissingNumberedKeyCanBeFilledWithoutShiftingSubsequentFields()
    {
        int calls=0;
        var entry=ChapterArticle() with { Sections=[new("s","Overview",[new ParagraphBlock([new TextInline("One long sentence about the game.")]),new ParagraphBlock([new TextInline("Another sentence to translate.")])])] };
        var inputs = new List<string[]>();
        using var ai=Assistant(async (req,ct)=>{
            var items=await TranslationItems(req,ct);
            inputs.Add(items.EnumerateObject().Select(x=>x.Value.GetString()!).ToArray());
            return Reply(++calls==1 ? """{"2":"第二句。","0":"概述"}""" : """{"0":"第一句。"}""");
        });
        using var tr=new WikiTranslationService(root,ai);
        var result=await tr.TranslateEntryAsync(entry,Settings,"zh-Hans");
        Assert.True(result.Success,result.Message);
        Assert.Equal(2,calls);
        Assert.Equal(new[]{"One long sentence about the game."},inputs[1]);
        Assert.Equal(new[]{"第一句。","第二句。"},result.Entry.Sections.Single().Blocks.Cast<ParagraphBlock>().Select(p=>WikiTranslationUnit.VisibleText(p.Inlines)));
    }

    [Fact]
    public async Task RechecksOldCacheAndRepairsOnlyTheUntranslatedChapterHeading()
    {
        var e=ChapterArticle() with {Sections=[ChapterArticle().Sections[1]]};
        int calls=0;
        using var ai=Assistant((_,_)=>Task.FromResult(Reply(++calls==1 ? """["正文","按下按钮即可激活效果。"]""" : """["内容"]""")));
        using (var writer=new WikiTranslationService(root,ai))
            Assert.True((await writer.TranslateEntryAsync(e,Settings,"zh-Hans")).Success);
        string file=Directory.GetFiles(Path.Combine(root,"Translations"),"*.json",SearchOption.AllDirectories).Single();
        var json=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json.Remove("pending");
        json["segments"]![0]="Content";
        File.WriteAllText(file,json.ToJsonString());
        using var reader=new WikiTranslationService(root,ai);
        Assert.Equal(WikiChapterState.Partial,reader.Inspect(e,"zh-Hans").Chapters[0]);
        var recovered=await reader.TranslateEntryAsync(e,Settings,"zh-Hans");
        Assert.True(recovered.Success,recovered.Message);
        Assert.Equal("内容",recovered.Entry.Sections[0].Heading);
        Assert.Equal(2,calls);
    }

    [Theory]
    [InlineData("Content",true,true)]
    [InlineData("Type",false,true)]
    [InlineData("按下此键。When you use this item it will disappear.",false,true)]
    [InlineData("NPC",false,false)]
    [InlineData("Good Apple",false,false)]
    [InlineData("播放 worldgen.mp3，生成 NPC。",false,false)]
    [InlineData("打开物品栏。",false,false)]
    public void TranslationLanguageChecksProseAndExemptsNames(string value,bool heading,bool expected)
    {
        var glossary=new Dictionary<string,string>{{"Good Apple","Good Apple"}};
        Assert.Equal(expected,WikiTranslationLanguage.Untranslated(new WikiTranslationUnit("Some English text"),value,heading,"zh-Hans",glossary));
    }
}
