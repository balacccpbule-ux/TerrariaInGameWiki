using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal static class SourcePresentation
{
    private static readonly Dictionary<string,Texture2D?> icons=new(StringComparer.OrdinalIgnoreCase);
    internal static void Clear()
    {
        foreach(var icon in icons.Values)icon?.Dispose();
        icons.Clear();
    }
    internal static void Icon(SpriteBatch sb,string id,Rectangle rect)
    {
        if(id.Length==0 || id=="Terraria")
        {
            VanillaWikiTheme.DrawNativeIcon(sb,new WikiIconRef(WikiIconKind.Item,id.Length==0?Terraria.ID.ItemID.Book:Terraria.ID.ItemID.GrassSeeds),rect);
            return;
        }
        if(!icons.TryGetValue(id,out var icon))
        {
            try
            {
                if(ModLoader.TryGetMod(id,out var mod) && mod.FileExists("icon.png"))
                {
                    using var stream=mod.GetFileStream("icon.png");
                    icon=Texture2D.FromStream(sb.GraphicsDevice,stream);
                }
            }
            catch(Exception){icon=null;}
            icons[id]=icon;
        }
        if(icon!=null && !icon.IsDisposed)sb.Draw(icon,rect,Color.White);
        else VanillaWikiTheme.DrawCenteredButtonText(sb,id[..1].ToUpperInvariant(),rect,VanillaWikiTheme.AccentGold,.75f);
    }
    internal static string Fit(string s,float width,float scale)
    {
        if(VanillaWikiTheme.MeasureText(s,scale).X<=width)return s;
        if(width<=0)return "";
        var glyphs=System.Globalization.StringInfo.ParseCombiningCharacters(s);
        for(int n=Math.Min(glyphs.Length-1,Math.Max(1,(int)width));n>=1;n--)
        {
            int prefix=n/3;
            string label=s[..glyphs[prefix]]+"…"+s[glyphs[glyphs.Length-(n-prefix)]..];
            if(VanillaWikiTheme.MeasureText(label,scale).X<=width)return label;
        }
        return "…";
    }
    internal static void Snippet(SpriteBatch sb,SearchHit hit,Vector2 pos,float width,float scale)
    {
        string line=hit.MatchedReason,term=hit.DescriptionMatch!;
        int index=line.IndexOf(term,StringComparison.OrdinalIgnoreCase);
        if(index<0)return;
        float Measure(string s)=>VanillaWikiTheme.MeasureText(s,scale).X;
        string before=line[..index],word=line.Substring(index,term.Length);
        string left=Fit(before,Math.Max(0,Math.Min(width*.44f,width-Measure(word)-6)),scale);
        if(Measure(left)+Measure(word)>width)left="";
        void Part(string text,Color color)
        {
            if(width<5 || text.Length==0)return;
            string draw=VanillaWikiTheme.FitSearchText(text,width,scale);
            VanillaWikiTheme.DrawBorderedText(sb,draw,pos,color,scale);
            float dx=Measure(draw);pos.X+=dx;width-=dx;
        }
        Part(left,VanillaWikiTheme.TextSecondary);
        Part(word,VanillaWikiTheme.AccentGold);
        Part(line[(index+term.Length)..],VanillaWikiTheme.TextSecondary);
    }
}
