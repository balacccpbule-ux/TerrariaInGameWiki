using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class AdventureButton(string label,Action click) : UIElement
{
    public string Label=label;
    internal bool Disabled {get;set;}
    internal bool Selected {get;set;}
    public override void LeftClick(UIMouseEvent evt){base.LeftClick(evt);if(!Disabled && AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))click();}
    protected override void DrawSelf(SpriteBatch sb)
    {
        var rect=GetDimensions().ToRectangle();
        bool hover=!Disabled && IsMouseHovering && rect.Contains(Main.MouseScreen.ToPoint());
        WikiChrome.Button(sb,rect,!Disabled,hover,Selected&&!Disabled);
        float size=Math.Min(.74f,Math.Max(1,rect.Width-6)/Math.Max(1f,VanillaWikiTheme.MeasureText(Label,1).X));
        WikiChrome.Label(sb,Label,rect,Disabled?VanillaWikiTheme.TextMuted:
            Selected||hover?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,size);
    }
}

internal static class AdventureLayout
{
    internal static bool ContainsVisible(UIElement element,Point point)
    {
        if(!element.GetDimensions().ToRectangle().Contains(point))return false;
        for(var parent=element.Parent;parent!=null;parent=parent.Parent)
            if(parent.OverflowHidden && !parent.GetInnerDimensions().ToRectangle().Contains(point))return false;
        return true;
    }

    internal static T Place<T>(UIElement parent,T child,float x,float y,float width,float height) where T:UIElement
    {
        child.Left.Set(x,0);child.Top.Set(y,0);child.Width.Set(width,0);child.Height.Set(height,0);parent.Append(child);return child;
    }
    // Prefer spaces in item names. Fall back to grapheme boundaries for long tokens and CJK.
    internal static string[] WrapWords(string text,float width,float scale)
    {
        if(!text.Contains(' '))return Wrap(text,width,scale);
        List<string> lines=[];
        foreach(string para in text.Split('\n'))
        {
            if(VanillaWikiTheme.MeasureText(para,scale).X<=width){lines.Add(para);continue;}
            string line="";
            foreach(string token in para.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate=line.Length==0?token:line+" "+token;
                if(VanillaWikiTheme.MeasureText(candidate,scale).X<=width){line=candidate;continue;}
                if(line.Length>0)lines.Add(line);
                var pieces=Wrap(token,width,scale);
                if(pieces.Length>1)lines.AddRange(pieces[..^1]);
                line=pieces[^1];
            }
            lines.Add(line);
        }
        return lines.ToArray();
    }

    internal static string[] Wrap(string text,float width,float scale)
    {
        var lines=new List<string>();var line=new System.Text.StringBuilder();float measured=0;
        foreach(var glyph in System.Globalization.StringInfo.GetTextElementEnumerator(text).AsElements())
        {
            if(glyph=="\r")continue;
            float size=VanillaWikiTheme.MeasureText(glyph,scale).X;
            if(glyph=="\n" || line.Length>0 && measured+size>width){lines.Add(line.ToString());line.Clear();measured=0;}
            if(glyph!="\n"){line.Append(glyph);measured+=size;}
        }
        lines.Add(line.ToString());return lines.ToArray();
    }
    private static IEnumerable<string> AsElements(this System.Globalization.TextElementEnumerator elements)
    {
        while(elements.MoveNext())yield return elements.GetTextElement();
    }
    internal static UIElement Row(float height=32)
    {
        var row=new UIElement();row.Height.Set(height,0);row.Width.Set(0,1);return row;
    }
    internal static void Button(UIElement row,float x,float width,string text,Action click)=>
        Place(row,new AdventureButton(text,click),x,1,width,28);
}

internal static class WikiHover
{
    internal static UIState? Active;
    private static Action? draw;
    internal static void Clear()=>draw=null;
    internal static void Offer(UIElement owner,WikiIconRef? icon,string? text,Rectangle? bounds=null,bool details=false)
    {
        if(Active is null)return;
        var mouse=Main.MouseScreen;
        if(!(bounds??owner.GetDimensions().ToRectangle()).Contains(mouse.ToPoint()))return;
        UIElement? hit=Active.GetElementAt(mouse);
        while(hit!=owner && hit?.GetType()==typeof(UIElement))hit=hit.Parent;
        if(hit!=owner)return;
        for(var p=owner.Parent;p!=null;p=p.Parent)
            if(p.OverflowHidden && !p.GetInnerDimensions().ToRectangle().Contains(mouse.ToPoint()))return;
        draw=details && !string.IsNullOrEmpty(text)?()=>DrawDetails(icon,text):()=>VanillaWikiTheme.DrawHoverTooltip(icon,text);
    }

    // Native item tooltips ignore fallback text. Keep planner and loadout information together instead.
    private static void DrawDetails(WikiIconRef? icon,string text)
    {
        int width=(int)(Main.screenWidth/Main.UIScale),height=(int)(Main.screenHeight/Main.UIScale);
        int available=Math.Max(80,Math.Min(450,width-96));
        var lines=AdventureLayout.WrapWords(text,available,.78f);
        int count=Math.Min(lines.Length,Math.Max(1,(height-40)/22));
        int w=Math.Min(width-8,74+(int)Math.Ceiling(lines.Take(count).Max(l=>VanillaWikiTheme.MeasureText(l,.78f).X)));
        int h=Math.Max(62,24+22*count);
        var mouse=Main.MouseScreen.ToPoint();
        int x=mouse.X+w+24<width?mouse.X+19:mouse.X-w-18;
        int y=mouse.Y+h+24<height?mouse.Y+19:mouse.Y-h-12;
        var box=new Rectangle(Math.Clamp(x,4,Math.Max(4,width-w-4)),Math.Clamp(y,4,Math.Max(4,height-h-4)),w,h);
        var sb=Main.spriteBatch;
        VanillaWikiTheme.DrawVanillaBox(sb,box,new Color(15,24,50),WikiChrome.Steel);
        VanillaWikiTheme.DrawNativeIcon(sb,icon,new Rectangle(box.Left+10,box.Top+10,40,40),drawSlotFrame:true);
        for(int i=0;i<count;i++)
        {
            string line=i==count-1 && lines.Length>count?"…":lines[i];
            VanillaWikiTheme.DrawBorderedText(sb,line,new Vector2(box.Left+60,box.Top+12+i*22),
                i==0?WikiChrome.Gold:i==1?new Color(156,231,247):VanillaWikiTheme.TextSecondary,.78f);
        }
    }
    internal static void Draw(){var action=draw;draw=null;action?.Invoke();}
}
