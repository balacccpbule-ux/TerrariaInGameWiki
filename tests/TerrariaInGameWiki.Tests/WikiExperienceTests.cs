using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Theory]
    [InlineData("Vanilla: Cursor",true)]
    [InlineData("Vanilla: Mouse Text",false)]
    [InlineData("Vanilla: Inventory",false)]
    [InlineData("Vanilla: Resource Bars",false)]
    [InlineData("Other: Hotbar",false)]
    [InlineData("TerrariaInGameWiki: Todo HUD",false)]
    [InlineData("TerrariaInGameWiki: Main Panel",true)]
    [InlineData("TerrariaInGameWiki: Activity and Tooltip",true)]
    [InlineData("TerrariaInGameWiki: Translation",true)]
    [InlineData(null,false)]
    public void FullscreenLayersKeepTheCursorAndWikiOnly(string? name,bool visible)
        =>Assert.Equal(visible,WikiPointerShield.VisibleInFullscreen(name));

    [Theory]
    [InlineData(" 中文 ","zh-Hans")]
    [InlineData("繁體中文","zh-Hant")]
    [InlineData("zh_TW","zh-Hant")]
    [InlineData("英文","en-US")]
    [InlineData("日语","ja")]
    [InlineData("法文","fr")]
    [InlineData("japanese","ja")]
    [InlineData("pT-BR","pt")]
    [InlineData("Русский","ru")]
    [InlineData("français","fr")]
    [InlineData("English\\nother",null)]
    [InlineData("zh-unknown",null)]
    [InlineData("../zh",null)]
    [InlineData("",null)]
    public void LanguagePickerOnlyAcceptsKnownLanguageNamesOrCodes(string name,string? code)
        =>Assert.Equal(code,WikiArticleLanguage.Parse(name));

    [Fact]
    public void LanguageSelectorRoundtripsEveryOptionAndRecognizesForeignProse()
    {
        foreach(var (code,zh,en,native) in WikiArticleLanguage.Choices)
            foreach(var value in new[]{code,zh,en,native})Assert.Equal(code,WikiArticleLanguage.Parse(value));
        var page=EnglishArticle() with {Summary="The item can be crafted from an ore found underground."};
        Assert.False(WikiTranslationService.NeedsTranslation(page,"en-US"));
        foreach(string code in new[]{"zh-Hans","zh-Hant","de","fr","ja","ru","ko"})
            Assert.True(WikiTranslationService.NeedsTranslation(page,code));
        Assert.False(WikiTranslationService.NeedsTranslation(page with {Summary="按住 Shift 键查看物品详情。"},"zh-Hans"));
        var chinese=page with {Summary="这种装备可以用地下的矿石来制作。"};
        Assert.True(WikiTranslationService.NeedsTranslation(chinese,"en-US"));
        Assert.True(WikiTranslationService.NeedsTranslation(chinese,"zh-Hant"));
        Assert.False(WikiTranslationService.NeedsTranslation(chinese,"zh-Hans"));
        Assert.True(WikiTranslationService.NeedsTranslation(page with {Summary="Cet objet est obtenu dans les grottes profondes."},"en-US"));
        Assert.False(WikiTranslationService.NeedsTranslation(page with {Summary="Cet objet est obtenu dans les grottes profondes."},"fr"));
    }

    [Fact]
    public async Task ArticleTranslationSendsTheSelectedLanguageAndKeepsIndependentCaches()
    {
        var targets=new List<string>();
        using var provider=Assistant(async (req,ct)=>{
            using var request=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var prompt=request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            targets.Add(prompt);
            return Reply(prompt.Contains("French")?"[\"Un objet fabriqué avec du minerai.\"]":"[\"Ein Gegenstand aus Erz.\"]");
        });
        using var tr=new WikiTranslationService(root,provider);
        var page=EnglishArticle() with {Summary="The item can be crafted from an ore found underground."};
        foreach(var code in new[]{"fr","de","fr"})
            Assert.True((await tr.TranslateEntryAsync(page,Settings,code)).Success);
        Assert.Equal(2,targets.Count);
        Assert.Contains("French",targets[0]);Assert.Contains("German",targets[1]);
        Assert.StartsWith("Un objet",tr.TryGetCached(page,"fr")!.Summary);
        Assert.StartsWith("Ein Gegenstand",tr.TryGetCached(page,"de")!.Summary);
        Assert.Null(tr.TryGetCached(page,"zh-Hans"));
        provider.SaveSettings(Settings with {WikiTranslationChoiceMade=true,WikiTargetLanguage="de",AutoTranslateWiki=false});
        var saved=provider.LoadSettings();
        Assert.True(saved.WikiTranslationChoiceMade);
        Assert.False(saved.AutoTranslateWiki);
        Assert.Equal("de",saved.WikiTargetLanguage);
    }
}
