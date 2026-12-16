using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>One coordinator for the header and every chapter action in a single wiki view.</summary>
internal sealed class WikiTranslateBarElement : UIElement, IReflowableElement
{
    private readonly WikiFacade facade;
    private readonly WikiEntry original;
    private readonly Action<bool,string?> refresh;
    private readonly bool showingTranslated;
    private readonly string language = WikiTranslationService.CurrentTargetLang;
    private WikiTranslationView view;
    private bool translating;
    private int? activeSection;
    private int? refreshProgress;
    private int cacheRevision;
    private string? message;
    private readonly List<(Rectangle Rect,Action Click)> actions = [];

    internal WikiTranslateBarElement(WikiFacade facade, WikiEntry original, WikiTranslationView view,
        bool showingTranslated, Action<bool,string?> refresh, string? message = null)
    {
        this.facade = facade;
        this.original = original;
        this.view = view;
        this.showingTranslated = showingTranslated;
        this.refresh = refresh;
        this.message = message;
        cacheRevision = facade.Translator.CacheRevision;
        if (view.Entry == null && message == null && AdventureChat.Settings is { AiEnabled:true, AutoTranslateWiki:true })
            Trigger(null,false);
    }

    internal void Attach(CollapsibleSectionCard card, int index)
    {
        if (!view.Chapters.ContainsKey(index)) return;
        card.TranslationAction = () =>
        {
            var state = view.Chapters[index];
            string label = translating && activeSection == index
                ? WikiL10n.T("翻译中…","Working…")
                : state == WikiChapterState.Ready ? WikiL10n.T("已译 · 重译","Retranslate")
                : state == WikiChapterState.Partial || message != null || view.Entry != null ? WikiL10n.T("补译本节","Retry")
                : WikiL10n.T("翻译本节","Translate");
            return (label,!translating,state == WikiChapterState.Ready);
        };
        card.Translate = () => Trigger(index,view.Chapters[index] == WikiChapterState.Ready);
    }

    private void Trigger(int? index, bool force)
    {
        if (translating) return;
        var settings = AdventureChat.Settings;
        if (!settings.AiEnabled)
        {
            message = WikiL10n.T("请在配置中启用 AI","Enable AI in settings");
            return;
        }
        translating = true;
        activeSection = index;
        refreshProgress = force && !index.HasValue ? 0 : null;
        message = null;
        _ = Task.Run(async () =>
        {
            WikiTranslationResult result;
            try
            {
                result = await facade.Translator.TranslateAsync(original,settings,language,default,index,force,
                    (chapter,done) => AdventureChat.Post(() =>
                    {
                        activeSection = chapter;
                        if (refreshProgress.HasValue) refreshProgress = done;
                    })).ConfigureAwait(false);
            }
            catch (Exception)
            {
                result = new(false,original,WikiL10n.T("请求失败，请重试。","Translation failed. Please retry."));
            }
            AdventureChat.Post(() =>
            {
                translating = false;
                refreshProgress = null;
                if (Parent == null || language != WikiTranslationService.CurrentTargetLang) return;
                message = result.Success ? null : result.Message;
                if (result.HasTranslation) refresh(true,message);
            });
        });
    }

    public float Reflow(float availableWidth)
    {
        Width.Set(availableWidth,0f);
        Height.Set(64f,0f);
        return 64f;
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        var point = evt.MousePosition.ToPoint();
        if (translating || !AdventureLayout.ContainsVisible(this,point)) return;
        foreach (var action in actions)
            if (action.Rect.Contains(point))
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                action.Click();
                return;
            }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (cacheRevision == facade.Translator.CacheRevision) return;
        cacheRevision = facade.Translator.CacheRevision;
        view = facade.Translator.Inspect(original,language);
    }

    protected override void DrawSelf(SpriteBatch sb)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(sb,rect,WikiChrome.Deep,WikiChrome.Steel);
        bool hasCache = view.Entry != null;
        int done = refreshProgress ?? view.Completed, total = view.Total;
        string status = translating ? WikiL10n.T("翻译中","Translating") :
            hasCache && !showingTranslated ? WikiL10n.T("原文","Original") : WikiL10n.T("已翻译","Translated");
        status += WikiL10n.T($" {done}/{total} 章",$" {done}/{total}");
        if (message != null) status += "  ·  " + message;
        else if (!translating && hasCache && done < total) status += WikiL10n.T("  ·  未完成部分显示原文","  ·  Missing text shown in original");
        VanillaWikiTheme.DrawBorderedText(sb,FitText(status,rect.Width-16,.72f),new Vector2(rect.X+8,rect.Y+5),
            message != null || translating ? WikiChrome.Gold : VanillaWikiTheme.TextPrimary,.72f);
        var rail = new Rectangle(rect.X+8,rect.Y+25,Math.Max(1,rect.Width-16),3);
        sb.Draw(TextureAssets.MagicPixel.Value,rail,WikiChrome.Steel);
        if (done > 0) sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(rail.X,rail.Y,rail.Width*done/total,3),new Color(110,225,186));

        actions.Clear();
        int count = hasCache ? (done < total ? 3 : 2) : 1;
        int width = (rect.Width-16-5*(count-1))/count;
        void Button(string label,Action action,bool primary)
        {
            var r = new Rectangle(rect.X+8+actions.Count*(width+5),rect.Y+33,width,25);
            bool hover = !translating && r.Contains(Main.MouseScreen.ToPoint());
            WikiChrome.Button(sb,r,!translating,hover,primary);
            float scale = VanillaWikiTheme.MeasureText(label,.72f).X > width-8 ? .62f : .72f;
            VanillaWikiTheme.DrawCenteredButtonText(sb,FitText(label,width-6,scale),r,
                hover || primary ? WikiChrome.Gold : VanillaWikiTheme.TextPrimary,scale);
            actions.Add((r,action));
        }
        if (!hasCache)
            Button(translating ? WikiL10n.T("翻译中…","Translating…") : WikiL10n.T("AI 翻译全文","Translate all"),()=>Trigger(null,false),true);
        else
        {
            Button(showingTranslated ? WikiL10n.T("查看原文","Original") : WikiL10n.T("查看译文","Translated"),
                ()=>refresh(!showingTranslated,null),false);
            if (done < total) Button(WikiL10n.T("补译缺失","Fill gaps"),()=>Trigger(null,false),true);
            Button(width < 103 ? WikiL10n.T("全文重译","Redo all") : WikiL10n.T("重新翻译全文","Retranslate all"),
                ()=>Trigger(null,true),false);
        }
    }

    internal static string FitText(string text,float maxWidth,float scale)
    {
        if (VanillaWikiTheme.MeasureText(text,scale).X <= maxWidth) return text;
        int length = text.Length;
        while (length > 0 && VanillaWikiTheme.MeasureText(text[..length]+"…",scale).X > maxWidth) length--;
        return text[..length]+"…";
    }
}
