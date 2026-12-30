using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal enum TranslationAnswer { Automatic,Manual,Later,Setup }

/// <summary>Own input only inside the card. The world can keep running outside it.</summary>
internal sealed class WikiTranslationPrompt(string initial,bool configured,bool enabled,Action<TranslationAnswer,string> accept):UIState
{
    private readonly UIElement card=new();
    private readonly VanillaSearchInput entry=new();
    private readonly List<AdventureButton> choices=[];
    private AdventureButton confirm=null!,manual=null!;
    private string? picked=initial;
    private int page=Math.Max(0,Array.FindIndex(WikiArticleLanguage.Choices,x=>x.Code==initial))/6;
    private int width;
    private static string T(string zh,string en)=>WikiUi.T(zh,en);
    internal Rectangle Bounds=>card.GetDimensions().ToRectangle();
    public override void OnInitialize()
    {
        Append(card);
        card.HAlign=card.VAlign=.5f;
        entry.Placeholder=T("输入语言名称或代码，例如 日语、English、fr","Enter a language or code, e.g. English, Deutsch, fr");
        entry.OnTextChanged+=text=>{picked=WikiArticleLanguage.Parse(text);Highlight();};
        entry.OnSubmitted+=_=>entry.Blur();
        Build();
    }
    private void Build()
    {
        width=Math.Clamp((int)GetDimensions().Width-28,320,610);
        card.RemoveAllChildren();choices.Clear();
        card.Width.Set(width,0);card.Height.Set(334,0);
        float span=width-40;
        AdventureButton Button(string text,float x,float y,float w,Action click)=>
            AdventureLayout.Place(card,new AdventureButton(text,click),20+x,y,w,32);
        float stride=(span+6)/3;
        for(int i=0;i<6;i++)
        {
            int slot=i;
            choices.Add(Button("",i%3*stride,88+i/3*38,stride-6,()=>{
                int index=page*6+slot;
                if(index>=WikiArticleLanguage.Choices.Length)return;
                picked=WikiArticleLanguage.Choices[index].Code;
                entry.SetText("",false);entry.Blur();Highlight();
            }));
        }
        int total=(WikiArticleLanguage.Choices.Length+5)/6;
        Button("<",span-110,47,32,()=>{page=(page+total-1)%total;Highlight();});
        Button(">",span-32,47,32,()=>{page=(page+1)%total;Highlight();});
        AdventureLayout.Place(card,entry,20,167,span,33);
        manual=Button(T("仅手动翻译","Manual only"),0,281,stride-6,()=>Choose(TranslationAnswer.Manual));
        Button(T("稍后再说","Later"),stride,281,stride-6,()=>Choose(TranslationAnswer.Later));
        confirm=Button(!configured?T("去配置 AI","Set up AI"):enabled?T("开启自动翻译","Auto-translate"):T("启用 AI 并翻译","Enable AI & translate"),
            stride*2,281,stride-6,()=>Choose(configured?TranslationAnswer.Automatic:TranslationAnswer.Setup));
        confirm.Selected=true;Highlight();Recalculate();
    }
    private void Highlight()
    {
        for(int i=0;i<choices.Count;i++)
        {
            int index=page*6+i;
            var b=choices[i];b.Disabled=index>=WikiArticleLanguage.Choices.Length;
            string code=b.Disabled?"":WikiArticleLanguage.Choices[index].Code;
            b.Label=b.Disabled?"–":WikiArticleLanguage.Label(code);
            b.Selected=!b.Disabled&&code==picked;
        }
        manual.Disabled=confirm.Disabled=picked==null;
    }
    private void Choose(TranslationAnswer answer)
    {
        if(answer!=TranslationAnswer.Later && (picked==null || entry.ImeOwnsKeys))return;
        entry.Blur();accept(answer,picked??"");
    }
    public override void Update(GameTime gameTime)
    {
        if(width!=Math.Clamp((int)GetDimensions().Width-28,320,610))Build();
        base.Update(gameTime);
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        var b=Bounds;
        VanillaWikiTheme.DrawVanillaBox(sb,b,VanillaWikiTheme.WindowSurface,WikiChrome.Steel,VanillaWikiTheme.WindowInnerBorder,1);
        void Line(string text,int y,Color color,float scale=.76f,int reserve=0)
        {
            float fit=(b.Width-40-reserve)/Math.Max(1,VanillaWikiTheme.MeasureText(text,1).X);
            VanillaWikiTheme.DrawBorderedText(sb,text,new(b.X+20,b.Y+y),color,Math.Min(scale,fit));
        }
        Line(T("自动翻译外文词条？","Translate foreign entries automatically?"),15,WikiChrome.Gold,.94f);
        Line(T("翻译为","Translate to")+"   "+(picked==null?T("未识别，请换个名称或代码","Unknown language or code"):WikiArticleLanguage.Label(picked)),
            55,picked==null?Color.LightSalmon:VanillaWikiTheme.LinkColor,.82f,116);
        WikiChrome.Label(sb,$"{page+1}/{(WikiArticleLanguage.Choices.Length+5)/6}",new(b.Right-98,b.Y+47,46,32),VanillaWikiTheme.TextPrimary);
        Line(configured?T("阅读时在后台翻译，译文保存在本机，可随时切回原文。","Translate as you read. Results stay on this device. Switch back at any time."):
            T("需要先配置 AI。也可以继续阅读原文，稍后再设置。","Set up AI first, or keep reading the original and decide later."),214,VanillaWikiTheme.TextPrimary);
        Line(AdventureChat.Settings.AutoTranslateNewMods
            ?T("也会批量翻译新模组的名称和说明。内容发给 AI，可能产生费用，可单独关闭。","New mod names and tips also go to AI in batches. Charges may apply. Toggle in Translation.")
            :T("外文正文和相关术语会发送给你选择的 AI 服务，可能产生费用。","Entry text and terms go to your AI provider. Charges may apply."),245,VanillaWikiTheme.TextSecondary);
    }
}
