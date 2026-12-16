using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static async Task<JsonElement> TranslationItems(HttpRequestMessage request, CancellationToken token)
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        string prompt = body.RootElement.GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString()!;
        return JsonSerializer.Deserialize<JsonElement>(prompt.Split('\n').Last());
    }

    [Fact]
    public async Task TranslationKeepsWikiControlLinkAndPunctuationWhenResultsArriveOutOfOrder()
    {
        var page = MediaWikiHtml.Convert(
            """<p>Press <a href="/wiki/Game_controls"><kbd>⚷ Open / Activate</kbd></a>.</p>""",
            new Uri("https://terrariamods.wiki.gg/wiki/Wrath_of_the_Gods/Moonscreen"));
        var entry = EnglishArticle() with { Summary = page.Summary, Sections = page.Sections };
        var input = new List<string>();
        int calls = 0;
        using var ai = Assistant(async (request, token) =>
        {
            calls++;
            var items = await TranslationItems(request, token);
            var result = new Dictionary<string, string>();
            foreach (var item in items.EnumerateObject().Reverse())
            {
                string text = item.Value.GetString()!;
                input.Add(text);
                result[item.Name] = text.Replace("Press ", "按下").Replace("Open / Activate", "打开 / 激活");
            }
            return Reply(JsonSerializer.Serialize(result));
        });
        using var tr = new WikiTranslationService(root, ai);
        var translated = await tr.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.True(translated.Success, translated.Message);
        Assert.DoesNotContain(input, text => text.Trim() == ".");
        Assert.Single(input, text => text.Contains("Press <w0>⚷ Open / Activate</w0>."));
        Assert.DoesNotContain(input, text => text == page.Summary);
        Assert.Equal("按下⚷ 打开 / 激活.", translated.Entry.Summary);
        using var reader = new WikiTranslationService(root, ai);
        var cached = await reader.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.True(cached.FromCache);
        Assert.Equal(1, calls);
        var paragraph = Assert.IsType<ParagraphBlock>(cached.Entry.Sections.Single().Blocks.Single());
        Assert.Equal("按下", Assert.IsType<TextInline>(paragraph.Inlines[0]).Text);
        var link = Assert.IsType<LinkInline>(paragraph.Inlines[1]);
        Assert.Equal("Game controls", link.Target.Title);
        Assert.Equal("⚷ 打开 / 激活", link.DisplayText);
        Assert.Equal(".", Assert.IsType<TextInline>(paragraph.Inlines[2]).Text);
    }

    [Fact]
    public async Task TranslationPreservesNumbersAndResumesOnlyUnfinishedCellsFromDisk()
    {
        var rows = new List<List<List<WikiInline>>>();
        for (int i = 0; i < 41; i++)
            rows.Add([[new TextInline($"Name {i}")],[new TextInline($"{i}%")]]);
        rows.Add([[new TextInline("⚷")]]);
        var entry = EnglishArticle() with { Summary = "", Sections = [new("s", "", [new TableBlock([],rows)])] };
        var sizes = new List<int>();
        using var ai = Assistant(async (request, token) =>
        {
            var items = await TranslationItems(request, token);
            var mapped = items.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString()!.Replace("Name", "名称"));
            sizes.Add(mapped.Count);
            return Reply(sizes.Count == 2 ? "{}" : JsonSerializer.Serialize(mapped));
        });
        using var tr = new WikiTranslationService(root, ai);
        var failed = await tr.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.False(failed.Success);
        Assert.True(failed.HasTranslation);
        Assert.Equal(0,failed.Completed);
        var draft = Assert.IsType<TableBlock>(failed.Entry.Sections.Single().Blocks.Single());
        Assert.Equal("名称 39",WikiTranslationUnit.VisibleText(draft.Rows[39][0]));
        Assert.Equal("Name 40",WikiTranslationUnit.VisibleText(draft.Rows[40][0]));
        Assert.Null(tr.TryGetCached(entry, "zh-Hans"));
        using var reader = new WikiTranslationService(root,ai);
        Assert.Equal(WikiChapterState.Partial,reader.Inspect(entry,"zh-Hans").Chapters[0]);
        var retry = await reader.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.True(retry.Success, retry.Message);
        Assert.Equal(new[] {40, 1, 1}, sizes);
        var table = Assert.IsType<TableBlock>(retry.Entry.Sections.Single().Blocks.Single());
        Assert.Equal(rows.SelectMany(r => r).Select(WikiTranslationUnit.VisibleText).Select(x => x.Replace("Name", "名称")),
            table.Rows.SelectMany(r => r).Select(WikiTranslationUnit.VisibleText));
    }

    [Theory]
    [InlineData("<think>[1]</think>\n```json\n[\"⚷ [译文]\"]\n```")]
    [InlineData("{\"translations\":[\"⚷ [译文]\"]}")]
    [InlineData("{\"0\":\"⚷ [译文]\",}")]
    public async Task TranslationAcceptsWrappedReplies(string content)
    {
        using var ai = Assistant((_, _) => Task.FromResult(Reply(content)));
        using var tr = new WikiTranslationService(root, ai);
        var result = await tr.TranslateEntryAsync(EnglishArticle() with { Summary = "⚷ [Text]" }, Settings, "zh-Hans");
        Assert.True(result.Success, result.Message);
        Assert.Equal("⚷ [译文]", result.Entry.Summary);
    }

    [Theory]
    [InlineData("[\"合并了两段\"]")]
    [InlineData("{\"0\":\"重复\",\"0\":\"重复\"}")]
    [InlineData("{\"0\":\"译文\",\"2\":\"越界\"}")]
    [InlineData("{\"0\":\"译文\",\"1\":\" \"}")]
    [InlineData("{\"0\":\"译文\",\"1\":null}")]
    [InlineData("<think>[\"示例\",\"示例\"]</think>")]
    [InlineData("[\"甲\",\"乙\"] [\"丙\",\"丁\"]")]
    public async Task TranslationRejectsAmbiguousOrIncompleteResultsWithoutCaching(string content)
    {
        var entry = EnglishArticle() with { Sections = [new("s", "Heading", [])] };
        int calls = 0;
        using var ai = Assistant((_, _) => Task.FromResult(Reply(++calls == 1 ? content : """{"0":"正文","1":"标题"}""")));
        using var tr = new WikiTranslationService(root, ai);
        var failed = await tr.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.False(failed.Success);
        Assert.Same(entry, failed.Entry);
        Assert.Null(tr.TryGetCached(entry, "zh-Hans"));
        Assert.Equal(1, calls);
        var retry = await tr.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.True(retry.Success, retry.Message);
        Assert.Equal("标题", retry.Entry.Sections.Single().Heading);
        Assert.Equal(2, calls);
    }
}
