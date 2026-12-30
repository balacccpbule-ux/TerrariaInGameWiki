using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiSettingsView
{
    private bool choosingPalette;
    private void PaletteSettings()
    {
        Foldout(L("界面配色","Color theme")+"  ·  "+WikiPalette.Current.Name,
            L("只调整配色，保留布局、透明度和物品稀有度颜色。","Changes the colors only. Layout, opacity and item rarity stay the same."),
            choosingPalette,()=>choosingPalette=!choosingPalette);
        if(!choosingPalette)return;
        foreach(var family in WikiPalette.All.GroupBy(p=>p.Contrast))
        {
            int cols=Math.Clamp((lastWidth-44)/139,1,family.Count());
            float step=(lastWidth-44f)/cols;
            foreach(var group in family.Chunk(cols))
            {
                var row=AdventureLayout.Row(41);
                foreach(var palette in group)
                {
                    var button=new PaletteChoice(palette,()=>{
                        Commit();
                        if(dirty.Count!=0)return;
                        notice=palette.Select()?L("已更新","Saved"):L("无法保存配色","Could not save theme");
                        rebuild=true;
                    });
                    AdventureLayout.Place(row,button,row.Children.Count()*step,0,step-7,39);
                }
                list.Add(row);
            }
        }
    }
    private sealed class PaletteChoice(WikiPalette palette,Action select):UIElement
    {
        internal string Id=>palette.Id;
        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if(AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))select();
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var b=GetDimensions().ToRectangle();
            bool chosen=palette==WikiPalette.Current;
            VanillaWikiTheme.DrawVanillaBox(sb,b,IsMouseHovering?palette.Hover:chosen&&palette.Contrast?palette.Active:palette.Panel,chosen?palette.Accent:palette.Line);
            var swatch=new Rectangle(b.X+9,b.Y+10,17,19);
            VanillaWikiTheme.DrawVanillaBox(sb,swatch,palette.Dark,palette.Line);
            swatch.X+=12;swatch.Y+=3;swatch.Height-=6;
            VanillaWikiTheme.DrawVanillaBox(sb,swatch,palette.Contrast?palette.Accent:palette.Bright,palette.Accent);
            WikiChrome.Label(sb,palette.Name,new(b.X+41,b.Y,b.Width-46,b.Height),chosen?palette.Accent:VanillaWikiTheme.TextPrimary);
        }
    }
}
