using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class TodoHudUIState : UIState
{
    private WikiFacade? facade;
    private TodoHudLayout layout = new();
    private float runtimeScaleOverride = -1f;

    private bool dragging;
    private Vector2 dragOffset;
    private Vector2 hudPos;
    private bool posInitialized;
    private bool prevLeftDown;

    private readonly List<ClickZone> clickZones = [];

    private sealed record ClickZone(Rectangle Rect, Action OnClick, WikiIconRef? HoverIcon, string? HoverTip);

    public event Action<WikiLinkTarget>? OnOpenWikiEntry;
    public event Action? OnOpenTodoTab;

    public void BindFacade(WikiFacade wikiFacade)
    {
        facade = wikiFacade;
        layout = facade.Todos.LoadHudLayout();
        posInitialized = false;
    }

    public void Unbind()
    {
        facade = null;
        dragging = false;
    }

    private float GetEffectiveScale()
    {
        float cfg = ModContent.GetInstance<WikiClientConfig>()?.TodoHudScale ?? 1f;
        float s = runtimeScaleOverride > 0f ? runtimeScaleOverride : cfg;
        return Math.Clamp(s, 0.6f, 1.6f);
    }

    private void AdjustScale(float delta)
    {
        float next = Math.Clamp(GetEffectiveScale() + delta, 0.6f, 1.6f);
        runtimeScaleOverride = next;
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private Vector2 ComputeDefaultPosition(float boxWidth)
    {
        // Default: upper-right edge below the Terraria minimap (avoids hearts, minimap, hotbar, and chat)
        float x = Math.Max(12f, Main.screenWidth - boxWidth - 18f);
        float y = Math.Clamp(Main.screenHeight * 0.30f, 250f, Math.Max(250f, Main.screenHeight - 260f));
        return new Vector2(x, y);
    }

    private Rectangle GetHudBounds(out float scale, out IReadOnlyList<TodoTask> pinned)
    {
        scale = GetEffectiveScale();
        pinned = facade?.Todos.GetPinnedTasks() ?? [];

        float baseW = layout.Collapsed ? 164f : 276f;
        float width = baseW * scale;
        float headerH = 28f * scale;
        float height = headerH;

        if (!layout.Collapsed)
        {
            if (pinned.Count == 0)
            {
                height += 32f * scale;
            }
            else
            {
                int shownTasks = Math.Min(pinned.Count, 5);
                for (int i = 0; i < shownTasks; i++)
                {
                    height += 34f * scale;
                    int shownSubs = Math.Min(pinned[i].SubTasks.Count(s => !s.IsCompleted), 3);
                    height += shownSubs * 22f * scale;
                }
                if (pinned.Count > shownTasks)
                    height += 20f * scale;
            }
            height += 6f * scale;
        }

        if (!posInitialized)
        {
            hudPos = layout.HasCustomPosition
                ? new Vector2(layout.AnchorX * Main.screenWidth, layout.AnchorY * Main.screenHeight)
                : ComputeDefaultPosition(width);
            posInitialized = true;
        }

        hudPos.X = Math.Clamp(hudPos.X, 6f, Math.Max(6f, Main.screenWidth - width - 6f));
        hudPos.Y = Math.Clamp(hudPos.Y, 6f, Math.Max(6f, Main.screenHeight - height - 6f));

        return new Rectangle((int)Math.Round(hudPos.X), (int)Math.Round(hudPos.Y), (int)Math.Round(width), (int)Math.Round(height));
    }

    internal bool Hits(Point p) => facade is not null && (dragging || GetHudBounds(out _, out _).Contains(p));

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (facade is null)
            return;

        Rectangle bounds = GetHudBounds(out float scale, out _);
        Point mouse = Main.MouseScreen.ToPoint();
        bool hovered = bounds.Contains(mouse) || dragging;

        if (hovered)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("TerrariaInGameWiki_Hud");
        }

        bool leftDown = Main.mouseLeft;
        bool leftPressed = leftDown && !prevLeftDown;
        bool leftReleased = !leftDown && prevLeftDown;

        if (leftPressed && bounds.Contains(mouse))
        {
            bool handled = false;
            for (int i = clickZones.Count - 1; i >= 0; i--)
            {
                if (clickZones[i].Rect.Contains(mouse))
                {
                    clickZones[i].OnClick();
                    handled = true;
                    break;
                }
            }

            if (!handled)
            {
                Rectangle dragHeader = new(bounds.X, bounds.Y, bounds.Width, (int)(28f * scale));
                if (dragHeader.Contains(mouse))
                {
                    dragging = true;
                    dragOffset = Main.MouseScreen - hudPos;
                }
            }
        }
        else if (dragging && leftDown)
        {
            hudPos = Main.MouseScreen - dragOffset;
        }
        else if (dragging && leftReleased)
        {
            dragging = false;
            float ax = Math.Clamp(hudPos.X / Math.Max(1f, Main.screenWidth), 0f, 0.98f);
            float ay = Math.Clamp(hudPos.Y / Math.Max(1f, Main.screenHeight), 0f, 0.98f);
            layout = layout with { AnchorX = ax, AnchorY = ay, HasCustomPosition = true };
            facade.Todos.SaveHudLayout(layout);
        }

        prevLeftDown = leftDown;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        if (facade is null)
            return;

        clickZones.Clear();
        Rectangle bounds = GetHudBounds(out float scale, out IReadOnlyList<TodoTask> pinned);
        int headerH = (int)Math.Round(28f * scale);

        VanillaWikiTheme.DrawShadow(spriteBatch, bounds, spread: 4, alpha: 0.28f);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, bounds, VanillaWikiTheme.WindowBg * 0.88f, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

        Rectangle headerRect = new(bounds.X + 2, bounds.Y + 2, Math.Max(1, bounds.Width - 4), Math.Max(1, headerH - 2));
        VanillaWikiTheme.DrawVerticalGradient(spriteBatch, headerRect, new Color(40, 54, 106) * 0.94f, new Color(25, 34, 70) * 0.94f, bands: 5);

        // Collapse button
        int btnSz = Math.Max(16, (int)(20f * scale));
        int btnY = bounds.Y + (headerH - btnSz) / 2;
        Rectangle collapseRect = new(bounds.X + (int)(5f * scale), btnY, btnSz, btnSz);
        DrawMiniButton(spriteBatch, collapseRect, layout.Collapsed ? "▸" : "▾", scale);
        clickZones.Add(new ClickZone(collapseRect, () =>
        {
            layout = layout with { Collapsed = !layout.Collapsed };
            facade.Todos.SaveHudLayout(layout);
            SoundEngine.PlaySound(SoundID.MenuTick);
        }, null, layout.Collapsed ? WikiUi.T("展开待办 HUD","Expand task HUD") : WikiUi.T("折叠待办 HUD","Collapse task HUD")));

        int activeCount = pinned.Count(t => !t.IsCompleted);
        string headerTitle = WikiUi.Format("待办 ({0})","Tasks ({0})",activeCount);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, headerTitle, new Vector2(collapseRect.Right + 5f * scale, bounds.Y + 5f * scale), VanillaWikiTheme.AccentGold, 0.74f * scale);

        // Scale -, Scale +, Open Todo button on right of header
        int openW = Math.Max(24, (int)(30f * scale));
        Rectangle openRect = new(bounds.Right - openW - (int)(4f * scale), btnY, openW, btnSz);
        DrawMiniButton(spriteBatch, openRect, WikiUi.T("管理","Manage"), scale);
        clickZones.Add(new ClickZone(openRect, () =>
        {
            SoundEngine.PlaySound(SoundID.MenuTick);
            OnOpenTodoTab?.Invoke();
        }, null, WikiUi.T("打开待办任务管理页","Open tasks")));

        if (!layout.Collapsed)
        {
            Rectangle plusRect = new(openRect.X - btnSz - 3, btnY, btnSz, btnSz);
            Rectangle minusRect = new(plusRect.X - btnSz - 2, btnY, btnSz, btnSz);
            DrawMiniButton(spriteBatch, plusRect, "+", scale);
            DrawMiniButton(spriteBatch, minusRect, "-", scale);
            clickZones.Add(new ClickZone(plusRect, () => AdjustScale(0.1f), null, WikiUi.T("放大任务 HUD","Larger HUD")));
            clickZones.Add(new ClickZone(minusRect, () => AdjustScale(-0.1f), null, WikiUi.T("缩小任务 HUD","Smaller HUD")));
        }

        if (!layout.Collapsed)
        {
            float y = bounds.Y + headerH + 3f * scale;
            if (pinned.Count == 0)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("暂无置顶任务，可在百科中添加","Pin tasks in the wiki to show them here."), new Vector2(bounds.X + 10f * scale, y + 4f * scale), VanillaWikiTheme.TextMuted, 0.68f * scale);
            }
            else
            {
                int shownTasks = Math.Min(pinned.Count, 5);
                for (int i = 0; i < shownTasks; i++)
                {
                    TodoTask task = pinned[i];
                    TodoProgressState prog = facade.Todos.EvaluateProgress(task);
                    int rowH = (int)(32f * scale);
                    Rectangle rowRect = new(bounds.X + (int)(5f * scale), (int)y, bounds.Width - (int)(10f * scale), rowH);
                    Color rowBorder = task.IsCompleted
                        ? new Color(108, 226, 146) * 0.65f
                        : (prog.IsReady || prog.BossDefeated ? VanillaWikiTheme.AccentGold * 0.85f : VanillaWikiTheme.WindowBorder);
                    VanillaWikiTheme.DrawVanillaBox(spriteBatch, rowRect, VanillaWikiTheme.CardAltBg * 0.90f, rowBorder);

                    int cbSz = Math.Max(15, (int)(18f * scale));
                    Rectangle cbRect = new(rowRect.X + (int)(4f * scale), rowRect.Y + (rowH - cbSz) / 2, cbSz, cbSz);
                    DrawMiniButton(spriteBatch, cbRect, task.IsCompleted ? "✓" : "", scale, task.IsCompleted);
                    TodoTask capturedTask = task;
                    clickZones.Add(new ClickZone(cbRect, () =>
                    {
                        facade.Todos.ToggleTaskCompleted(capturedTask.Id);
                        SoundEngine.PlaySound(SoundID.MenuTick);
                    }, null, WikiUi.T("手动切换完成状态","Toggle completion")));

                    float tx = cbRect.Right + 5f * scale;
                    if (task.Icon is not null && task.Icon.Kind != WikiIconKind.None)
                    {
                        int icSz = Math.Max(16, (int)(22f * scale));
                        Rectangle icRect = new((int)tx, rowRect.Y + (rowH - icSz) / 2, icSz, icSz);
                        VanillaWikiTheme.DrawNativeIcon(spriteBatch, task.Icon, icRect, drawSlotFrame: false);
                        tx = icRect.Right + 4f * scale;
                    }

                    string progStr = FormatCompactProgress(task, prog);
                    float progW = string.IsNullOrEmpty(progStr) ? 0f : VanillaWikiTheme.MeasureText(progStr, 0.66f * scale).X + 8f * scale;
                    float maxTitleW = Math.Max(40f, rowRect.Right - tx - progW - 6f * scale);
                    string titleClipped = Truncate(task.Title, maxTitleW, 0.72f * scale);
                    Color titleCol = task.IsCompleted ? new Color(142, 228, 168) * 0.8f : VanillaWikiTheme.TextPrimary;
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, titleClipped, new Vector2(tx, rowRect.Y + 5f * scale), titleCol, 0.72f * scale);
                    if (task.IsCompleted)
                    {
                        float tw = VanillaWikiTheme.MeasureText(titleClipped, 0.72f * scale).X;
                        spriteBatch.Draw(TextureAssets.MagicPixel.Value,
                            new Rectangle((int)tx, (int)(rowRect.Y + 13f * scale), Math.Max(4, (int)tw), 1),
                            new Color(142, 228, 168) * 0.75f);
                    }

                    // Mini progress bar at the bottom of the task row
                    float barRatio = -1f;
                    if (task.IsCompleted || prog.BossDefeated)
                        barRatio = 1f;
                    else if (prog.RequiredCount > 0 && (task.TargetItemId.HasValue || !string.IsNullOrEmpty(task.TargetModItemFullName)))
                        barRatio = Math.Clamp((float)prog.OwnedCount / prog.RequiredCount, 0f, 1f);
                    else if (task.SubTasks.Count > 0)
                        barRatio = (float)task.SubTasks.Count(s => s.IsCompleted) / task.SubTasks.Count;

                    if (barRatio >= 0f)
                    {
                        Rectangle barRect = new(rowRect.X + 4, rowRect.Bottom - Math.Max(4, (int)(5f * scale)), Math.Max(12, rowRect.Width - 8), Math.Max(3, (int)(3.5f * scale)));
                        Color barCol = barRatio >= 1f ? new Color(112, 236, 152) : VanillaWikiTheme.LinkColor;
                        VanillaWikiTheme.DrawProgressBar(spriteBatch, barRect, barRatio, barCol);
                    }

                    if (!string.IsNullOrEmpty(progStr))
                    {
                        Color pCol = (prog.IsReady || prog.BossDefeated) ? new Color(118, 240, 156) : VanillaWikiTheme.TextMuted;
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, progStr, new Vector2(rowRect.Right - progW + 2f * scale, rowRect.Y + 7f * scale), pCol, 0.66f * scale);
                    }

                    if (task.LinkTarget is WikiLinkTarget link)
                    {
                        Rectangle titleHit = new((int)tx, rowRect.Y, Math.Max(10, rowRect.Right - (int)tx), rowH);
                        clickZones.Add(new ClickZone(titleHit, () =>
                        {
                            SoundEngine.PlaySound(SoundID.MenuTick);
                            OnOpenWikiEntry?.Invoke(link);
                        }, task.Icon, WikiUi.Format("点击查看「{0}」百科词条","Open {0} in the wiki",task.Title)));
                    }

                    y += 34f * scale;

                    // Compact uncompleted sub-tasks
                    int subShown = 0;
                    foreach (TodoSubTask sub in task.SubTasks)
                    {
                        if (sub.IsCompleted || subShown >= 3)
                            continue;
                        subShown++;
                        TodoProgressState subProg = facade.Todos.EvaluateSubTaskProgress(sub);
                        int subH = (int)(20f * scale);
                        Rectangle subRect = new(bounds.X + (int)(22f * scale), (int)y, bounds.Width - (int)(28f * scale), subH);

                        int scbSz = Math.Max(13, (int)(15f * scale));
                        Rectangle scbRect = new(subRect.X, subRect.Y + (subH - scbSz) / 2, scbSz, scbSz);
                        DrawMiniButton(spriteBatch, scbRect, "", scale);
                        TodoSubTask capturedSub = sub;
                        clickZones.Add(new ClickZone(scbRect, () =>
                        {
                            facade.Todos.ToggleSubTaskCompleted(capturedTask.Id, capturedSub.Id);
                            SoundEngine.PlaySound(SoundID.MenuTick);
                        }, null, WikiUi.T("手动勾选子任务完成","Toggle subtask")));

                        string subProgStr = FormatCompactProgress(sub, subProg);
                        string subLine = string.IsNullOrEmpty(subProgStr) ? sub.Title : $"{sub.Title}  {subProgStr}";
                        Color subCol = subProg.IsReady ? new Color(118, 240, 156) : VanillaWikiTheme.TextSecondary;
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(subLine, subRect.Width - scbSz - 8f * scale, 0.64f * scale), new Vector2(scbRect.Right + 5f * scale, subRect.Y + 2f * scale), subCol, 0.64f * scale);

                        if (sub.LinkTarget is WikiLinkTarget subLink)
                        {
                            Rectangle subHit = new(scbRect.Right + 2, subRect.Y, Math.Max(10, subRect.Right - scbRect.Right - 2), subH);
                            clickZones.Add(new ClickZone(subHit, () =>
                            {
                                SoundEngine.PlaySound(SoundID.MenuTick);
                                OnOpenWikiEntry?.Invoke(subLink);
                            }, sub.Icon, WikiUi.Format("点击查看「{0}」","View {0}",sub.Title)));
                        }

                        y += 22f * scale;
                    }
                }

                if (pinned.Count > shownTasks)
                {
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.Format("其余 {0} 条置顶任务请点「管理」查看","{0} more pinned tasks",pinned.Count - shownTasks), new Vector2(bounds.X + 10f * scale, y + 2f * scale), VanillaWikiTheme.TextMuted, 0.62f * scale);
                }
            }
        }

        // Hover tooltip
        Point mouse = Main.MouseScreen.ToPoint();
        if (bounds.Contains(mouse) && !dragging)
        {
            for (int i = clickZones.Count - 1; i >= 0; i--)
            {
                if (clickZones[i].Rect.Contains(mouse))
                {
                    WikiHover.Offer(this,clickZones[i].HoverIcon, clickZones[i].HoverTip);
                    break;
                }
            }
        }
    }

    private static string FormatCompactProgress(TodoGoal goal, TodoProgressState prog)
    {
        if (prog.RecipeUnavailable) return WikiUi.T("配方已失效","Recipe unavailable");
        if(prog.UnconfirmedLabel is {} unknown)return unknown;
        if(prog.RequiredCount==0)return WikiUi.T("上级已满足","Parent fulfilled");
        if (goal.TargetNpcId.HasValue)
            return prog.BossDefeated ? WikiUi.T("已击败✓","Defeated ✓") : "";
        if (goal.TargetItemId.HasValue || !string.IsNullOrEmpty(goal.TargetModItemFullName))
            return prog.IsReady ? $"{prog.OwnedCount}/{prog.RequiredCount}✓" : $"{prog.OwnedCount}/{prog.RequiredCount}";
        return "";
    }

    private static void DrawMiniButton(SpriteBatch sb, Rectangle rect, string label, float scale, bool highlight = false)
    {
        bool hover = rect.Contains(Main.MouseScreen.ToPoint());
        Color fill = highlight ? new Color(56, 128, 86) * 0.92f : (hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
        VanillaWikiTheme.DrawVanillaBox(sb, rect, fill, highlight ? new Color(118, 240, 156) : VanillaWikiTheme.WindowBorder);
        if (!string.IsNullOrEmpty(label))
        {
            float ts = 0.64f * scale;
            Vector2 sz = VanillaWikiTheme.MeasureText(label, ts);
            VanillaWikiTheme.DrawBorderedText(sb, label, new Vector2(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f), highlight || hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, ts);
        }
    }

    private static string Truncate(string s, float maxW, float scale)
    {
        if (string.IsNullOrEmpty(s) || maxW <= 10f || VanillaWikiTheme.MeasureText(s, scale).X <= maxW)
            return s;
        for (int len = s.Length - 1; len > 1; len--)
        {
            string cand = s[..len] + "…";
            if (VanillaWikiTheme.MeasureText(cand, scale).X <= maxW)
                return cand;
        }
        return s[..1];
    }
}
