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
    private readonly bool localOverview;
    private readonly string language = WikiTranslationService.CurrentTargetLang;
    private WikiTranslationView view;
    internal static bool Ready=>AdventureChat.Settings.AiEnabled && AiPlannerService.IsConfigured(AdventureChat.Settings);
    private bool translating,autoStarted;
    private int visibleTicks;
    private int? activeSection;
    private int? refreshProgress;
    private int cacheRevision;
    private string? message;
    private readonly List<(Rectangle Rect,Action Click)> actions = [];

    internal WikiTranslateBarElement(WikiFacade facade, WikiEntry original, WikiTranslationView view,
        bool showingTranslated, Action<bool,string?> refresh, string? message = null, bool localOverview = false)
    {
        this.facade = facade;
        this.original = original;
        this.view = view;
        this.showingTranslated = showingTranslated;
        this.localOverview = localOverview;
        this.refresh = refresh;
        this.message = message;
        cacheRevision = facade.Translator.CacheRevision;
    }

    internal void Attach(CollapsibleSectionCard card, int index)
    {
        if (!Ready || !view.Chapters.ContainsKey(index)) return;
        card.TranslationAction = () =>
        {
            var state = view.Chapters[index];
            string label = translating && activeSection == index
                ? WikiUi.T("翻译中…","Working…")
                : state == WikiChapterState.Ready ? WikiUi.T("已译 · 重译","Retranslate")
                : state == WikiChapterState.Partial || message != null || view.Entry != null ? WikiUi.T("补译本节","Retry")
                : WikiUi.T("翻译本节","Translate");
            return (label,!translating,state == WikiChapterState.Ready);
        };
        card.Translate = () => Trigger(index,view.Chapters[index] == WikiChapterState.Ready);
    }

    private void Trigger(int? index, bool force)
    {
        if (translating) return;
        var settings = AdventureChat.Settings;
        if (!Ready)
        {
            message = WikiUi.T("请在配置中启用 AI","Enable AI in settings");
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
                result = new(false,original,WikiUi.T("请求失败，请重试。","Translation failed. Please retry."));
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
        if(!autoStarted && !translating && view.Entry==null && message==null && language==WikiTranslationService.CurrentTargetLang)
        {
            // A cached foreign page isn't being read until the player opens it. Keep opted-in auto translation.
            if(!localOverview) WikiUISystem.SawForeignArticle();
            // Do not bill players for transient results or UI that was built but never opened.
            if(Ready && AdventureChat.Settings.AutoTranslateWiki && ++visibleTicks>=24)
            {
                autoStarted=true;
                Trigger(null,false);
            }
        }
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
        string status = translating ? WikiUi.T("翻译中","Translating") :
            localOverview ? (original.Source.Origin==WikiOrigin.OnlineCache
                ? WikiUi.T("联网正文 · 已译","Wiki article · Translated")
                : WikiUi.T("离线原文 · 已译","Offline article · Translated")) :
            !showingTranslated ? WikiUi.T("原文","Original") : WikiUi.T("已翻译","Translated");
        status += WikiUi.T($" {done}/{total} 章",$" {done}/{total}");
        if (message != null) status += "  ·  " + message;
        else if (!translating && hasCache && done < total) status += WikiUi.T("  ·  未完成部分显示原文","  ·  Missing text shown in original");
        VanillaWikiTheme.DrawBorderedText(sb,FitText(status,rect.Width-16,.72f),new Vector2(rect.X+8,rect.Y+5),
            message != null || translating ? WikiChrome.Gold : VanillaWikiTheme.TextPrimary,.72f);
        var rail = new Rectangle(rect.X+8,rect.Y+25,Math.Max(1,rect.Width-16),3);
        sb.Draw(TextureAssets.MagicPixel.Value,rail,WikiChrome.Steel);
        if (done > 0) sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(rail.X,rail.Y,rail.Width*done/total,3),new Color(110,225,186));

        actions.Clear();
        int count = !Ready ? (hasCache?2:1) : hasCache ? (done < total ? 3 : 2) : 1;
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
        if (!Ready)
        {
            if(hasCache)Button(showingTranslated?WikiUi.T("查看原文","Original"):WikiUi.T("查看译文","Translated"),()=>refresh(!showingTranslated,null),false);
            Button(WikiUi.T("AI 翻译 · 需配置","AI translation · Setup required"),()=>Trigger(null,false),false);
        }
        else if (!hasCache)
            Button(translating ? WikiUi.T("翻译中…","Translating…") : WikiUi.T("AI 翻译全文","Translate all"),()=>Trigger(null,false),true);
        else
        {
            Button(showingTranslated ? WikiUi.T("查看原文","Original") : WikiUi.T("查看译文","Translated"),
                ()=>refresh(!showingTranslated,null),false);
            if (done < total) Button(WikiUi.T("补译缺失","Fill gaps"),()=>Trigger(null,false),true);
            Button(width < 103 ? WikiUi.T("全文重译","Redo all") : WikiUi.T("重新翻译全文","Retranslate all"),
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
