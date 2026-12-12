using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>
/// Reusable inline bar for real-time AI translation of foreign-language Wiki entries.
/// Works in both WikiMainUIState and QuickSearchUIState with instant disk-cache support
/// and optional auto-translate when AiPlannerSettings.AutoTranslateWiki is enabled.
/// </summary>
internal sealed class WikiTranslateBarElement : UIElement, IReflowableElement
{
    private readonly WikiFacade facade;
    private readonly WikiEntry original;
    private readonly Action<WikiEntry, bool> onStateChanged;
    private bool showingTranslated;
    private bool translating;
    private bool hasCache;
    private int cacheRevision;
    private readonly string language;
    private string statusText;
    private Rectangle buttonRect;

    internal WikiTranslateBarElement(WikiFacade facade, WikiEntry original, bool hasCached, bool showingTranslated, Action<WikiEntry, bool> onStateChanged)
    {
        this.facade = facade;
        this.original = original;
        hasCache = hasCached;
        cacheRevision = facade.Translator.CacheRevision;
        language = WikiTranslationService.CurrentTargetLang;
        this.showingTranslated = showingTranslated;
        this.onStateChanged = onStateChanged;

        statusText = hasCached
            ? (showingTranslated
                ? WikiL10n.T("🌐 已加载 AI 译文（本地缓存）", "🌐 AI Translation (cached)")
                : WikiL10n.T("🌐 当前显示原文（已有本地译文缓存）", "🌐 Showing original (translation cached)"))
            : WikiL10n.T("🌐 检测到外文词条，可使用已配置的 AI API 实时翻译", "🌐 Foreign entry detected — translate with your AI API");

        if (!hasCached && AdventureChat.Settings.AiEnabled && AdventureChat.Settings.AutoTranslateWiki)
            TriggerTranslate();
    }

    private void TriggerTranslate()
    {
        if (translating) return;
        if (!AdventureChat.Settings.AiEnabled)
        {
            statusText = WikiL10n.T("请先在「⚙ 配置」中启用 AI 并填入 API。", "Enable AI & set API key in Settings first.");
            return;
        }
        translating = true;
        statusText = WikiL10n.T("🌐 正在调用 AI 实时翻译，请稍候…", "🌐 Translating via AI...");
        var settings = AdventureChat.Settings;
        var captured = original;
        _ = Task.Run(async () =>
        {
            var res = await facade.Translator.TranslateEntryAsync(captured, settings, language).ConfigureAwait(false);
            AdventureChat.Post(() =>
            {
                translating = false;
                if (Parent == null || language != WikiTranslationService.CurrentTargetLang) return;
                if (res.Success)
                {
                    hasCache = true;
                    showingTranslated = true;
                    statusText = res.Message;
                    onStateChanged(res.Entry, true);
                }
                else
                {
                    statusText = res.Message;
                }
            });
        });
    }

    public float Reflow(float availableWidth)
    {
        Width.Set(availableWidth, 0f);
        Height.Set(34f, 0f);
        return 34f;
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if (!buttonRect.Contains(evt.MousePosition.ToPoint()) || !AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint())) return;
        SoundEngine.PlaySound(SoundID.MenuTick);
        if (translating) return;

        if (facade.Translator.TryGetCached(original) is { } cached)
        {
            bool nextShow = !showingTranslated;
            showingTranslated = nextShow;
            onStateChanged(nextShow ? cached : original, nextShow);
        }
        else
        {
            TriggerTranslate();
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (hasCache || translating || cacheRevision == facade.Translator.CacheRevision) return;
        cacheRevision = facade.Translator.CacheRevision;
        if (facade.Translator.TryGetCached(original, language) == null) return;
        hasCache = true;
        statusText = WikiL10n.T("本地译文已就绪", "Cached translation ready");
    }

    protected override void DrawSelf(SpriteBatch sb)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(sb, rect, new Color(30, 44, 78) * 0.92f, new Color(92, 134, 198), new Color(56, 82, 136));

        string btnLabel = translating
            ? WikiL10n.T("翻译中…", "Working...")
            : hasCache
                ? (showingTranslated ? WikiL10n.T("查看原文", "Original") : WikiL10n.T("切换译文", "Translated"))
                : WikiL10n.T("🌐 AI 翻译", "🌐 Translate");

        int btnW = (int)Math.Max(78f, VanillaWikiTheme.MeasureText(btnLabel, 0.72f).X + 18f);
        buttonRect = new Rectangle(rect.Right - btnW - 6, rect.Y + 5, btnW, 24);
        bool hover = !translating && buttonRect.Contains(Main.MouseScreen.ToPoint());

        VanillaWikiTheme.DrawVanillaBox(sb, buttonRect,
            hover ? VanillaWikiTheme.ButtonHover : (hasCache && showingTranslated ? VanillaWikiTheme.CardSelected : VanillaWikiTheme.ButtonBg),
            hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
        VanillaWikiTheme.DrawCenteredButtonText(sb, btnLabel, buttonRect,
            hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.72f);

        float textMaxW = Math.Max(40f, buttonRect.X - rect.X - 16f);
        string shown = FitText(statusText, textMaxW, 0.72f);
        VanillaWikiTheme.DrawBorderedText(sb, shown, new Vector2(rect.X + 10, rect.Y + 8),
            translating ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextSecondary, 0.72f);
    }

    private static string FitText(string text, float maxWidth, float scale)
    {
        if (string.IsNullOrEmpty(text) || VanillaWikiTheme.MeasureText(text, scale).X <= maxWidth)
            return text;
        int len = text.Length;
        while (len > 1 && VanillaWikiTheme.MeasureText(text[..len] + "…", scale).X > maxWidth)
            len--;
        return text[..len] + "…";
    }
}
