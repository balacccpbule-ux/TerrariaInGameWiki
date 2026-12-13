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
        VanillaWikiTheme.DrawVanillaBox(sb,rect,Selected?VanillaWikiTheme.CardSelected:hover?VanillaWikiTheme.ButtonHover:VanillaWikiTheme.ButtonBg,
            hover?VanillaWikiTheme.AccentGold:VanillaWikiTheme.WindowBorder);
        if(Selected)VanillaWikiTheme.DrawActiveUnderline(sb,rect,VanillaWikiTheme.AccentGold);
        VanillaWikiTheme.DrawCenteredButtonText(sb,Label,rect,Disabled?VanillaWikiTheme.TextMuted:Selected?VanillaWikiTheme.AccentGold:VanillaWikiTheme.TextPrimary,0.74f);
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
    internal static void Offer(UIElement owner,WikiIconRef? icon,string? text,Rectangle? bounds=null)
    {
        if(Active is null)return;
        var mouse=Main.MouseScreen;
        if(!(bounds??owner.GetDimensions().ToRectangle()).Contains(mouse.ToPoint()))return;
        UIElement? hit=Active.GetElementAt(mouse);
        while(hit!=owner && hit?.GetType()==typeof(UIElement))hit=hit.Parent;
        if(hit!=owner)return;
        for(var p=owner.Parent;p!=null;p=p.Parent)
            if(p.OverflowHidden && !p.GetInnerDimensions().ToRectangle().Contains(mouse.ToPoint()))return;
        draw=()=>VanillaWikiTheme.DrawHoverTooltip(icon,text);
    }
    internal static void Draw(){var action=draw;draw=null;action?.Invoke();}
}
