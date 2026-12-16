using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class AiSetupHint(Action open) : UIElement,IReflowableElement
{
    internal static bool Needed=>!AiPlannerService.IsConfigured(AdventureChat.Settings);
    public float Reflow(float availableWidth)
    {
        Width.Set(availableWidth,0);Height.Set(38,0);return 38;
    }
    public override void LeftClick(UIMouseEvent e)
    {
        base.LeftClick(e);
        if(AdventureLayout.ContainsVisible(this,e.MousePosition.ToPoint()))open();
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        var r=GetDimensions().ToRectangle();
        var gold=WikiChrome.Gold;
        VanillaWikiTheme.DrawVanillaBox(sb,r,IsMouseHovering?WikiChrome.Hover:WikiChrome.Deep,IsMouseHovering?gold:WikiChrome.Steel);
        VanillaWikiTheme.DrawNativeIcon(sb,new(WikiIconKind.Item,ItemID.FallenStar),new(r.X+10,r.Y+7,24,24));
        string title=WikiL10n.T("强烈建议配置AI，体验模组完整功能","Set up AI to experience all mod features");
        float scale=Math.Min(.84f,Math.Max(1,r.Width-144)/VanillaWikiTheme.MeasureText(title,1).X);
        VanillaWikiTheme.DrawBorderedText(sb,title,new(r.X+44,r.Y+11),gold,scale);
        WikiChrome.Label(sb,WikiL10n.T("去配置 ›","Set up ›"),new(r.Right-94,r.Y,90,r.Height),VanillaWikiTheme.LinkColor);
    }
}
