using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public async Task WholeParagraphMovesLinksAndSharesItsTranslationWithTheSummary()
    {
        var page = MediaWikiHtml.Convert(
            """<p>The <b>Moonscreen</b> is a <a href="/wiki/Tool">tool</a> dropped by the <a href="/wiki/Wrath_of_the_Gods/Nameless_Deity_of_Light">Nameless Deity of Light</a>.</p>""",
            new Uri("https://terrariamods.wiki.gg/wiki/Wrath_of_the_Gods/Moonscreen"));
        var entry = Item(1,"月之屏障","NoxusBoss/Moonscreen") with {
            Summary=page.Summary, Sections=page.Sections, SourceMod="NoxusBoss"
        };
        var boss = new WikiEntry { Id="boss", Title="无名光神", Kind=WikiEntryKind.Boss, SourceMod="NoxusBoss",
            PrimaryIcon=new(WikiIconKind.Npc,ModFullName:"NoxusBoss/NamelessDeityBoss") };
        string? prompt = null;
        using var ai = Assistant(async (request,token) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            prompt = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
            return Reply("""{"1":"<w0>月之屏障</w0>由<w2>无名光神</w2>掉落，属于<w1>工具</w1>。","0":"简介"}""");
        },new WikiRepository([],cached:[entry,boss]));
        using var tr = new WikiTranslationService(root,ai);
        var result = await tr.TranslateEntryAsync(entry, Settings, "zh-Hans");
        Assert.True(result.Success,result.Message);
        Assert.NotNull(prompt);
        using var context = JsonDocument.Parse(prompt.Split('\n')[0]);
        var glossary = context.RootElement.GetProperty("glossary");
        Assert.Equal("无名光神",glossary.GetProperty("Nameless Deity of Light").GetString());
        Assert.Equal("月之屏障",glossary.GetProperty("Moonscreen").GetString());
        Assert.Contains("The <w0>Moonscreen</w0> is a <w1>tool</w1>",prompt);
        var paragraph = Assert.IsType<ParagraphBlock>(result.Entry.Sections.Single().Blocks.Single());
        Assert.Equal("月之屏障由无名光神掉落，属于工具。",result.Entry.Summary);
        Assert.Equal(result.Entry.Summary,WikiTranslationUnit.VisibleText(paragraph.Inlines));
        Assert.True(Assert.IsType<TextInline>(paragraph.Inlines[0]).Bold);
        Assert.Equal(new[]{"Wrath of the Gods/Nameless Deity of Light","Tool"},
            paragraph.Inlines.OfType<LinkInline>().Select(l=>l.Target.Title));
        var file = Directory.GetFiles(root,"*.json",SearchOption.AllDirectories).Single(x=>x.Contains("Translations"));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        json["segments"]![1] = "<w0>月之屏障</w0>。";
        File.WriteAllText(file,json.ToJsonString());
        using var reader = new WikiTranslationService(root,ai);
        Assert.Null(reader.TryGetCached(entry,"zh-Hans"));
    }

    [Fact]
    public async Task LongArticlesSupplyNeighboringContextWithoutSplittingAParagraph()
    {
        string first = "First " + new string('a',1900) + " first-end";
        string last = "Second " + new string('b',1900) + " last-end";
        var entry = EnglishArticle() with { Summary="", Sections=[new("s","",[
            new ParagraphBlock([new TextInline(first)]),new ParagraphBlock([new TextInline(last)])])] };
        var prompts = new List<string>();
        using var ai = Assistant(async (request,token) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            prompts.Add(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            return Reply("""{"0":"段落"}""");
        });
        using var tr = new WikiTranslationService(root,ai);
        var result = await tr.TranslateEntryAsync(entry,Settings,"zh-Hans");
        Assert.True(result.Success,result.Message);
        Assert.Equal(2,prompts.Count);
        using var c1 = JsonDocument.Parse(prompts[0].Split('\n')[0]);
        using var c2 = JsonDocument.Parse(prompts[1].Split('\n')[0]);
        Assert.StartsWith("Second ",c1.RootElement.GetProperty("next").GetString());
        Assert.EndsWith(" first-end",c2.RootElement.GetProperty("previous").GetString());
        Assert.Contains(first,prompts[0]);
        Assert.Contains(last,prompts[1]);
    }

    [Theory]
    [InlineData("按下按钮。概率 15%")]
    [InlineData("按下<w0>⚷ 打开</w0><w0>⚷ 打开</w0>。概率 15%")]
    [InlineData("按下<w1>⚷ 打开</w1>。概率 15%")]
    [InlineData("按下<w0>打开</w0>。概率 15%")]
    [InlineData("按下<w0>⚷ 打开</w0>。概率 51%")]
    [InlineData("按下<w0>⚷ 打开</w0>。概率 15")]
    [InlineData("按下<w0>⚷ 打开</w0>。概率 15%<w3/>")]
    [InlineData("按下<w0 href='bad'>⚷ 打开</w0>。概率 15%")]
    public async Task BrokenParagraphCannotPoisonTheCache(string bad)
    {
        var entry = EnglishArticle() with { Summary="", Sections=[new("s","",[
            new ParagraphBlock([new TextInline("Press "),new LinkInline("⚷ Open",new(Title:"controls")),new TextInline(". Chance 15%")])])] };
        using var ai = Assistant((_,_)=>Task.FromResult(Reply(JsonSerializer.Serialize(new[]{bad}))));
        using var tr = new WikiTranslationService(root,ai);
        var result = await tr.TranslateEntryAsync(entry,Settings,"zh-Hans");
        Assert.False(result.Success);
        Assert.Same(entry,result.Entry);
        Assert.Null(tr.TryGetCached(entry,"zh-Hans"));
    }

    [Fact]
    public void UnlinkedTermsPreferThisModsLocalizedItems()
    {
        var article = EnglishArticle() with {SourceMod="Example", Summary="Try Blue Moon and Green Apple Tree."};
        var other = Item(1,"错误模组","Other/BlueMoon") with { SourceMod="Other" };
        var blue = Item(2,"蓝月","Example/BlueMoon") with { SourceMod="Example" };
        var apple = Item(3,"Green Apple","Example/GreenApple") with { SourceMod="Example" };
        var document = new WikiTranslationDocument(article,new WikiRepository([], cached:[other,blue,apple]),"zh-Hans");
        Assert.Equal("蓝月",document.Glossary["Blue Moon"]);
        Assert.Equal("Green Apple",document.Glossary["Green Apple"]);
    }

    [Fact]
    public void RepeatedStyledNameOnlyConsumesAnExistingPlainMention()
    {
        var unit = new WikiTranslationUnit([new TextInline("Moonscreen",Bold:true),new TextInline(". Use Moonscreen.")]);
        const string twice = "<w0>月之屏障</w0>。使用<w0>月之屏障</w0>。";
        Assert.True(unit.TryRestore(twice,out var translated));
        Assert.Single(translated.OfType<TextInline>(), t => t.Bold);
        Assert.Equal("月之屏障。使用月之屏障。",WikiTranslationUnit.VisibleText(translated));
        Assert.False(unit.TryRestore(twice + "<w0>月之屏障</w0>",out _));
        Assert.False(unit.TryRestore("<w0>月之屏障</w0>。使用<w0>另一个物品</w0>。",out _));
    }

    [Fact]
    public void ParagraphRetainsBadgesIconsEscapedTextAndFormatting()
    {
        var icon = new IconInline(new WikiIconRef(WikiIconKind.Heart));
        var unit = new WikiTranslationUnit([icon,new TextInline(" health < 2 & "),new BadgeInline("Magic","#00FFFF"),new TextInline("Hit",Italic:true)]);
        Assert.Contains("&lt; 2 &amp;",unit.Source);
        Assert.True(unit.TryRestore("<w1>魔法</w1><w2>命中</w2> &amp; <w0/>生命 &lt; 2",out var output));
        Assert.Equal("#00FFFF",Assert.IsType<BadgeInline>(output[0]).HexColor);
        Assert.True(Assert.IsType<TextInline>(output[1]).Italic);
        Assert.Same(icon,output[3]);
        Assert.Equal("魔法命中 & 生命 < 2",WikiTranslationUnit.VisibleText(output));
        Assert.False(unit.TryRestore("<w1>魔法</w1><w2>命中</w2>生命 &lt; 2",out _));
        var tooltip = new WikiTranslationUnit([new TextInline("Info",Italic:true),new TextInline(" ",Italic:true),new TextInline("here",Italic:true)]);
        Assert.True(tooltip.TryRestore("信息",out var translated));
        Assert.True(Assert.IsType<TextInline>(Assert.Single(translated)).Italic);
    }
}
