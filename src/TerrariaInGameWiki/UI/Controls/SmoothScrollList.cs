using System;
using Microsoft.Xna.Framework;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>
/// Drop-in UIList with smooth exponential-damping mouse wheel scrolling.
/// Preserves manual scrollbar thumb dragging and programmatic ViewPosition assignments.
/// </summary>
internal class SmoothScrollList : UIList
{
    private float targetScroll;
    private float lastAppliedScroll;
    private bool smoothing;

    public void SyncToScrollbar()
    {
        if (_scrollbar is null)
            return;
        targetScroll = _scrollbar.ViewPosition;
        lastAppliedScroll = targetScroll;
        smoothing = false;
    }

    public override void ScrollWheel(UIScrollWheelEvent evt)
    {
        if (_scrollbar is null)
        {
            base.ScrollWheel(evt);
            return;
        }

        if (!smoothing || Math.Abs(_scrollbar.ViewPosition - lastAppliedScroll) > 1.5f)
            SyncToScrollbar();

        float step = -evt.ScrollWheelValue * 0.72f;
        float maxView = Math.Max(0f, _scrollbar.MaxViewSize - _scrollbar.ViewSize);
        targetScroll = Math.Clamp(targetScroll + step, 0f, maxView);
        smoothing = true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (!smoothing || _scrollbar is null)
            return;

        // If user dragged scrollbar thumb or code explicitly jumped ViewPosition, yield smoothly.
        if (Math.Abs(_scrollbar.ViewPosition - lastAppliedScroll) > 2.0f)
        {
            SyncToScrollbar();
            return;
        }

        float maxView = Math.Max(0f, _scrollbar.MaxViewSize - _scrollbar.ViewSize);
        targetScroll = Math.Clamp(targetScroll, 0f, maxView);

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        float next = VanillaWikiTheme.SmoothApproach(_scrollbar.ViewPosition, targetScroll, 18f, dt);
        if (Math.Abs(next - targetScroll) < 0.35f)
        {
            next = targetScroll;
            smoothing = false;
        }

        _scrollbar.ViewPosition = next;
        lastAppliedScroll = next;
    }
}
