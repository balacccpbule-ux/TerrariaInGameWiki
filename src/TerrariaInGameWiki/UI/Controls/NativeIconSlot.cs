using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class NativeIconSlot : UIElement
{
    public WikiIconRef? Icon { get; set; }
    public string? FallbackTooltip { get; set; }
    public int Stack { get; set; } = 1;
    public bool GoldenFrame { get; set; }
    public bool Interactive { get; set; } = true;
    public Func<int>? RequiredCountProvider {get;set;}
    internal Func<ChestCoverage>? CoverageProvider {get;set;}
    internal string StockDescription(int owned,int need)
    {
        var scope=CoverageProvider?.Invoke()??ChestCoverage.Complete;
        string label=WikiUi.Format("{0}：{1} / 需要 {2}","{0} · {1} / {2} needed",StockLabel,owned,need);
        if(scope!=ChestCoverage.Complete)return label+" · "+(owned>=need?WikiUi.T("已核实齐备，","Stock verified, "):"")+KnownMaterialCounts.DisplayLabel(scope);
        return label+(owned>=need?WikiUi.T("（✓ 已齐备）"," (✓ Owned)"):WikiUi.Format("（还缺 {0}）"," ({0} missing)",need-owned));
    }
    public string StockLabel {get;set;}=WikiUi.T("个人与工作区库存","Personal and workshop inventory");
    public Func<int>? OwnedCountProvider { get; set; }
    public Action? OnActivated { get; set; }
    public Action? OnRightActivated { get; set; }

    public NativeIconSlot(
        WikiIconRef? icon,
        float size = 40f,
        int stack = 1,
        bool goldenFrame = false,
        string? fallbackTooltip = null,
        Action? onActivated = null,
        Action? onRightActivated = null)
    {
        Icon = icon;
        Stack = stack;
        GoldenFrame = goldenFrame;
        FallbackTooltip = fallbackTooltip;
        OnActivated = onActivated;
        OnRightActivated = onRightActivated;
        Width.Set(size, 0f);
        Height.Set(size, 0f);
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if (!Interactive || OnActivated is null)
            return;
        SoundEngine.PlaySound(SoundID.MenuTick);
        OnActivated.Invoke();
    }

    public override void RightClick(UIMouseEvent evt)
    {
        base.RightClick(evt);
        if (!Interactive || OnRightActivated is null)
            return;
        SoundEngine.PlaySound(SoundID.MenuTick);
        OnRightActivated.Invoke();
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        bool hover = IsMouseHovering && Interactive;

        VanillaWikiTheme.DrawNativeIcon(spriteBatch, Icon, rect, drawSlotFrame: true, goldenSlot: GoldenFrame || hover);

        int? owned = OwnedCountProvider?.Invoke();
        int required=RequiredCountProvider?.Invoke()??Stack;
        bool hasEnough = owned.HasValue && owned.Value >= required;

        bool unknown=owned.HasValue && !hasEnough && (CoverageProvider?.Invoke()??ChestCoverage.Complete)!=ChestCoverage.Complete;
        if (owned.HasValue)
        {
            Color dotCol = hasEnough ? new Color(108, 236, 146) : unknown?Color.Khaki:new Color(255, 118, 118);
            Rectangle dot = new(rect.Right - 8, rect.Y + 3, 5, 5);
            spriteBatch.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value, new Rectangle(dot.X - 1, dot.Y - 1, 7, 7), Color.Black * 0.7f);
            spriteBatch.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value, dot, dotCol);
        }

        if (required > 1 || owned.HasValue)
        {
            string stackStr = required!=1 ? required.ToString() : (hasEnough ? "✓" : unknown?"?":"0");
            Color stackCol = owned.HasValue
                ? (hasEnough ? new Color(138, 245, 168) : unknown?Color.Khaki:new Color(255, 152, 142))
                : Color.White;
            Vector2 pos = new(rect.X + 4, rect.Bottom - 16);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, stackStr, pos, stackCol, 0.70f);
        }

        if (IsMouseHovering)
        {
            string? tip = FallbackTooltip;
            if (owned.HasValue)
            {
                int need=required;
                string stockLine=StockDescription(owned.Value,need);
                tip = string.IsNullOrEmpty(tip) ? stockLine : tip + "\n" + stockLine;
            }
            WikiHover.Offer(this, Icon, tip);
        }
    }
}
