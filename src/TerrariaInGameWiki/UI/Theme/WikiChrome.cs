using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameContent;

namespace TerrariaInGameWiki.UI;

internal static class WikiChrome
{
    internal static readonly Color ToggleGold=new(255,218,119);
    internal static Color Gold => WikiPalette.Classic ? ToggleGold : WikiPalette.Current.Accent;
    internal static Color Steel => WikiPalette.Classic ? new Color(64,88,148) : WikiPalette.Current.Line;
    internal static Color Deep => WikiPalette.Classic ? new Color(23,34,69) : WikiPalette.Current.Dark;
    internal static Color Row => WikiPalette.Classic ? new Color(38,55,103) : WikiPalette.Current.Sidebar;
    internal static Color Active => WikiPalette.Classic ? new Color(57,87,148) : WikiPalette.Current.Active;
    internal static Color Hover => WikiPalette.Classic ? new Color(48,73,132) : WikiPalette.Current.Hover;

    // MouseText measures the tall Latin line box, leaving CJK ink above the visual centre.
    internal static void Label(SpriteBatch sb, string text, Rectangle rect, Color color, float scale=.74f)
    {
        rect.Y+=VanillaWikiTheme.ContainsCjk(text)?3:2;
        VanillaWikiTheme.DrawCenteredButtonText(sb,text,rect,color,scale);
    }

    internal static void Arrow(SpriteBatch sb,int x,int y,int direction,Color color)
    {
        for(int k=-4;k<=4;k++)
            sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(x-direction*System.Math.Abs(k),y+k,3,1),color);
    }

    internal static void Lens(SpriteBatch sb,int x,int y,Color color)
    {
        var pixel=TextureAssets.MagicPixel.Value;
        sb.Draw(pixel,new Rectangle(x+2,y,7,2),color);
        sb.Draw(pixel,new Rectangle(x+2,y+9,7,2),color);
        sb.Draw(pixel,new Rectangle(x,y+2,2,7),color);
        sb.Draw(pixel,new Rectangle(x+9,y+2,2,7),color);
        for(int i=0;i<6;i++)sb.Draw(pixel,new Rectangle(x+9+i,y+9+i,3,2),color);
    }

    internal static void ListTile(SpriteBatch sb,Rectangle r,bool selected,bool hover)
    {
        Color fill=selected?Active:hover?Hover:Row;
        Texture2D px=TextureAssets.MagicPixel.Value;
        sb.Draw(px,r,fill*VanillaWikiTheme.SurfaceAlpha);
        sb.Draw(px,new Rectangle(r.X,r.Y,r.Width,1),hover?VanillaWikiTheme.LinkColor:Steel*.62f);
        sb.Draw(px,new Rectangle(r.X,r.Bottom-1,r.Width,1),Deep);
        if(selected||hover)
            sb.Draw(px,new Rectangle(r.X,r.Y,3,r.Height),selected?Gold:VanillaWikiTheme.LinkColor);
    }

    internal static void Button(SpriteBatch sb, Rectangle r, bool enabled, bool hover, bool active, Color? border=null)
    {
        Color edge=!enabled?(WikiPalette.Classic?new(40,55,96):WikiPalette.Current.Border):hover?VanillaWikiTheme.LinkColor:active?Gold:Steel;
        Color fill=!enabled?Deep:hover?Hover:active?Active:WikiPalette.Classic?new(39,57,107):WikiPalette.Current.Card;
        VanillaWikiTheme.DrawVanillaBox(sb,r,fill,border??edge);
    }
}
