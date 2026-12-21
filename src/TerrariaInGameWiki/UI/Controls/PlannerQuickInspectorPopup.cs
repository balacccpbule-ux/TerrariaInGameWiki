using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>
/// Modeless, draggable Quick-Inspector & Live Hot-Editor popup opened by double-clicking any Planner node.
/// - Same sleek single-column visual style as the L Minimal Mode window
/// - Live auto-saving Title, Note, Status, and Card Scale edits
/// - Left-click any recipe/station/shimmer/drop block inside to drag-out & hot-drop directly onto the Planner canvas!
/// </summary>
internal sealed class PlannerQuickInspectorPopup : UIElement
{
    private readonly WikiFacade facade;
    private readonly string nodeId;
    private readonly Func<PlannerNode?> findLiveNode;
    private readonly Action<WikiLinkTarget, string?, bool> onStartDragMaterial;
    private readonly Action<WikiLinkTarget> onOpenInFullWiki;
    private readonly Action<string> onStatusMessage;
    private readonly Action onClose;

    private WikiEntry? previewEntry;
    private readonly VanillaSearchInput titleInput;
    private readonly VanillaSearchInput noteInput;
    private readonly SmoothScrollList contentList;
    private readonly UIScrollbar contentScrollbar;

    private readonly MiniBtn openFullBtn;
    private readonly MiniBtn closeBtn;
    private readonly MiniBtn statusPendingBtn;
    private readonly MiniBtn statusProgressBtn;
    private readonly MiniBtn statusDoneBtn;
    private readonly MiniBtn scaleDownBtn;
    private readonly MiniBtn scaleUpBtn;

    private bool dragging;
    private Vector2 dragOffset;
    private bool prevLeftDown;

    private const float HeaderH = 30f;
    private const float EditAreaH = 114f;

    public string NodeId => nodeId;
    public bool IsInputFocused => titleInput.Focused || noteInput.Focused;

    public PlannerQuickInspectorPopup(
        WikiFacade facade,
        PlannerNode node,
        Func<PlannerNode?> findLiveNode,
        Action<WikiLinkTarget, string?, bool> onStartDragMaterial,
        Action<WikiLinkTarget> onOpenInFullWiki,
        Action<string> onStatusMessage,
        Action onClose)
    {
        this.facade = facade;
        this.findLiveNode = findLiveNode;
        nodeId = node.Id;
        this.onStartDragMaterial = onStartDragMaterial;
        this.onOpenInFullWiki = onOpenInFullWiki;
        this.onStatusMessage = onStatusMessage;
        this.onClose = onClose;

        openFullBtn = new MiniBtn(WikiUi.T("↗ 百科","↗ Wiki"), WikiUi.T("在百科中打开该词条","Open this entry in the wiki"), () =>
        {
            WikiLinkTarget? target = previewEntry is not null
                ? new WikiLinkTarget(EntryId: previewEntry.Id, Title: previewEntry.Title)
                : findLiveNode()?.LinkTarget;
            if (target is not null)
                onOpenInFullWiki(target);
        });
        openFullBtn.Top.Set(4f, 0f);
        openFullBtn.Width.Set(78f, 0f);
        openFullBtn.Height.Set(22f, 0f);
        Append(openFullBtn);

        closeBtn = new MiniBtn("×", WikiUi.T("关闭浮窗 (Esc)","Close (Esc)"), onClose);
        closeBtn.Top.Set(4f, 0f);
        closeBtn.Width.Set(22f, 0f);
        closeBtn.Height.Set(22f, 0f);
        Append(closeBtn);

        // Live auto-saving title & note inputs
        titleInput = new VanillaSearchInput { Placeholder = WikiUi.T("节点标题（实时自动保存）...","Node title (auto-save)...") };
        titleInput.SetText(node.Title, notify: false);
        titleInput.Left.Set(52f, 0f);
        titleInput.Top.Set(HeaderH + 6f, 0f);
        titleInput.Height.Set(28f, 0f);
        titleInput.OnTextChanged += text =>
        {
            string trimmed = text.Trim();
            if (!string.IsNullOrEmpty(trimmed))
                facade.Planner.UpdateNode(nodeId, title: trimmed);
        };
        Append(titleInput);

        noteInput = new VanillaSearchInput { Placeholder = WikiUi.T("绑定便签备注（留空不显示，实时自动保存）...","Note (auto-save, blank to hide)...") };
        noteInput.SetText(node.Note, notify: false);
        noteInput.Left.Set(52f, 0f);
        noteInput.Top.Set(HeaderH + 40f, 0f);
        noteInput.Height.Set(28f, 0f);
        noteInput.OnTextChanged += text =>
        {
            facade.Planner.UpdateNode(nodeId, note: text.Trim());
        };
        Append(noteInput);

        float rowY = HeaderH + 76f;
        statusPendingBtn = new MiniBtn(WikiUi.T("○未开始","○ To do"), WikiUi.T("设为未开始","Mark as pending"), () => SetStatus(PlannerNodeStatus.Pending));
        statusPendingBtn.Left.Set(10f, 0f); statusPendingBtn.Top.Set(rowY, 0f); statusPendingBtn.Width.Set(64f, 0f); statusPendingBtn.Height.Set(24f, 0f);
        Append(statusPendingBtn);

        statusProgressBtn = new MiniBtn(WikiUi.T("●进行中","● Active"), WikiUi.T("设为进行中","Mark as active"), () => SetStatus(PlannerNodeStatus.InProgress));
        statusProgressBtn.Left.Set(78f, 0f); statusProgressBtn.Top.Set(rowY, 0f); statusProgressBtn.Width.Set(64f, 0f); statusProgressBtn.Height.Set(24f, 0f);
        Append(statusProgressBtn);

        statusDoneBtn = new MiniBtn(WikiUi.T("✓已完成","✓ Done"), WikiUi.T("标记完成（联动完成子任务）","Finish this task and its subtasks"), () => SetStatus(PlannerNodeStatus.Done));
        statusDoneBtn.Left.Set(146f, 0f); statusDoneBtn.Top.Set(rowY, 0f); statusDoneBtn.Width.Set(64f, 0f); statusDoneBtn.Height.Set(24f, 0f);
        Append(statusDoneBtn);

        scaleDownBtn = new MiniBtn("-", WikiUi.T("缩小此节点卡片","Smaller card"), () => AdjustNodeScale(-0.1f));
        scaleDownBtn.Top.Set(rowY, 0f); scaleDownBtn.Width.Set(24f, 0f); scaleDownBtn.Height.Set(24f, 0f);
        Append(scaleDownBtn);

        scaleUpBtn = new MiniBtn("+", WikiUi.T("放大此节点卡片","Larger card"), () => AdjustNodeScale(0.1f));
        scaleUpBtn.Top.Set(rowY, 0f); scaleUpBtn.Width.Set(24f, 0f); scaleUpBtn.Height.Set(24f, 0f);
        Append(scaleUpBtn);

        contentList = new SmoothScrollList();
        contentList.Left.Set(10f, 0f);
        contentList.Top.Set(HeaderH + EditAreaH + 6f, 0f);
        contentList.ListPadding = 6f;
        Append(contentList);

        contentScrollbar = new UIScrollbar();
        contentScrollbar.Top.Set(HeaderH + EditAreaH + 8f, 0f);
        contentScrollbar.Width.Set(18f, 0f);
        contentList.SetScrollbar(contentScrollbar);
        Append(contentScrollbar);

        if (node.LinkTarget is { } lt)
            previewEntry = facade.Repository.ResolveLink(lt);

        SyncStatusHighlights();
    }

    private void SetStatus(PlannerNodeStatus st)
    {
        facade.Planner.SetNodeStatusWithCascade(nodeId, st);
        SyncStatusHighlights();
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage($"已实时更新状态（自动保存）。");
    }

    private void AdjustNodeScale(float delta)
    {
        if (findLiveNode() is not { } n)
            return;
        float cur = n.Scale <= 0.01f ? 1f : n.Scale;
        float next = Math.Clamp(cur + delta, 0.65f, 1.80f);
        if (facade.Planner.SetNodeScale(nodeId, next))
        {
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage($"已调整「{n.Title}」框尺寸至 {(int)Math.Round(next * 100f)}%。");
        }
    }

    private void SyncStatusHighlights()
    {
        PlannerNodeStatus st = findLiveNode()?.Status ?? PlannerNodeStatus.Pending;
        statusPendingBtn.Selected = st == PlannerNodeStatus.Pending;
        statusProgressBtn.Selected = st == PlannerNodeStatus.InProgress;
        statusDoneBtn.Selected = st == PlannerNodeStatus.Done;
    }

    public void Blur()
    {
        titleInput.Blur();
        noteInput.Blur();
    }

    public bool ContainsScreenPoint(Point pt) => GetDimensions().ToRectangle().Contains(pt);

    public void SetSizeAndRebuild(float width, float height)
    {
        Width.Set(width, 0f);
        Height.Set(height, 0f);

        closeBtn.Left.Set(width - 28f, 0f);
        openFullBtn.Left.Set(width - 110f, 0f);
        titleInput.Width.Set(width - 64f, 0f);
        noteInput.Width.Set(width - 64f, 0f);

        scaleUpBtn.Left.Set(width - 34f, 0f);
        scaleDownBtn.Left.Set(width - 102f, 0f);

        contentList.Width.Set(width - 38f, 0f);
        contentList.Height.Set(Math.Max(80f, height - HeaderH - EditAreaH - 14f), 0f);
        contentScrollbar.Left.Set(width - 24f, 0f);
        contentScrollbar.Height.Set(Math.Max(76f, height - HeaderH - EditAreaH - 18f), 0f);

        Recalculate();
        RebuildWikiContent();
    }

    private void RebuildWikiContent()
    {
        contentList.Clear();
        contentScrollbar.ViewPosition = 0f;

        if (previewEntry is null)
        {
            var tip = new InlineFlowElement(
                [new TextInline(WikiUi.T("自定义规划卡片：上方修改标题、备注、状态和尺寸都会立即热保存。","Changes to the title, note, status and size save automatically."), HexColor: "#A4B3D6")],
                _ => { },
                0.76f);
            contentList.Add(tip);
        }
        else
        {
            var tip = new InlineFlowElement(
                [new TextInline(WikiUi.T("单击放置方块 · Shift+左键前往百科。箭头从材料指向成品。","Click to place. Shift-click for wiki. Arrows lead from ingredients to products."), HexColor: "#FFE745")],
                _ => { },
                0.72f);
            contentList.Add(tip);

            foreach (UIElement card in RuntimeDataCardBuilder.BuildCards(
                previewEntry,
                target=>onStartDragMaterial(target,null,false),
                ReflowContent,
                target => onStartDragMaterial(target, nodeId, false), SlotContext.Planner,
                onPickProduct: target => onStartDragMaterial(target, nodeId, true), selectedRecipe: findLiveNode()?.SelectedRecipe,planNode:findLiveNode()))
            {
                contentList.Add(card);
            }

            foreach (WikiSection sec in previewEntry.Sections.Take(3))
                contentList.Add(RichTextFlowRenderer.CreateSectionCard(sec, target=>onStartDragMaterial(target,null,false), ReflowContent));
        }

        ReflowContent();
    }

    private void ReflowContent()
    {
        float availW = Math.Max(200f, Width.Pixels - 42f);
        foreach (UIElement el in contentList)
        {
            if (el is IReflowableElement r)
                r.Reflow(availW);
        }
        contentList.Recalculate();
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        SyncStatusHighlights();

        Rectangle rect = GetDimensions().ToRectangle();
        Point mouse = Main.MouseScreen.ToPoint();
        bool leftDown = Main.mouseLeft;
        bool leftPressed = leftDown && !prevLeftDown;
        bool leftReleased = !leftDown && prevLeftDown;

        if (rect.Contains(mouse) || dragging)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("TerrariaInGameWiki_QuickEdit");
        }

        Rectangle dragHeader = new(rect.X + 4, rect.Y + 2, Math.Max(40, rect.Width - 118), (int)HeaderH);
        if (leftPressed && dragHeader.Contains(mouse))
        {
            dragging = true;
            dragOffset = Main.MouseScreen - new Vector2(Left.Pixels, Top.Pixels);
        }
        else if (dragging && leftDown)
        {
            float parentW = Parent?.GetDimensions().Width ?? Main.screenWidth;
            float parentH = Parent?.GetDimensions().Height ?? Main.screenHeight;
            float nx = Math.Clamp(Main.MouseScreen.X - dragOffset.X, 6f, Math.Max(6f, parentW - Width.Pixels - 6f));
            float ny = Math.Clamp(Main.MouseScreen.Y - dragOffset.Y, 34f, Math.Max(34f, parentH - Height.Pixels - 6f));
            Left.Set(nx, 0f);
            Top.Set(ny, 0f);
            Recalculate();
        }
        else if (dragging && leftReleased)
        {
            dragging = false;
        }

        prevLeftDown = leftDown;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        Texture2D px = TextureAssets.MagicPixel.Value;
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.WindowBg * 0.97f, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);

        Rectangle header = new(rect.X + 2, rect.Y + 2, rect.Width - 4, (int)HeaderH);
        spriteBatch.Draw(px, header, VanillaWikiTheme.HeaderBg);
        spriteBatch.Draw(px, new Rectangle(rect.X + 2, header.Bottom, rect.Width - 4, 1), VanillaWikiTheme.WindowBorder);

        PlannerNode? live = findLiveNode();
        string headerTitle = $"⋮⋮ 实时热编辑 · {live?.Title ?? previewEntry?.Title ?? WikiUi.T("节点","Node")}";
        VanillaWikiTheme.DrawBorderedText(spriteBatch, headerTitle, new Vector2(rect.X + 10, rect.Y + 7), VanillaWikiTheme.AccentGold, 0.76f);

        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("标题:","Title"), new Vector2(rect.X + 10, rect.Y + HeaderH + 12), VanillaWikiTheme.TextSecondary, 0.74f);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("备注:","Note"), new Vector2(rect.X + 10, rect.Y + HeaderH + 46), VanillaWikiTheme.TextSecondary, 0.74f);

        float sc = live is not null && live.Scale > 0.01f ? live.Scale : 1f;
        Rectangle scRect = new(rect.Right - 76, rect.Y + (int)HeaderH + 76, 40, 24);
        VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, $"{(int)Math.Round(sc * 100f)}%", scRect, VanillaWikiTheme.AccentGold, 0.70f);

        spriteBatch.Draw(px, new Rectangle(rect.X + 6, rect.Y + (int)(HeaderH + EditAreaH), rect.Width - 12, 1), VanillaWikiTheme.DividerColor);
    }

    private sealed class MiniBtn : UIElement
    {
        private readonly string label;
        private readonly string tooltip;
        private readonly Action onClick;
        public bool Selected { get; set; }

        public MiniBtn(string label, string tooltip, Action onClick)
        {
            this.label = label;
            this.tooltip = tooltip;
            this.onClick = onClick;
        }

        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle r = GetDimensions().ToRectangle();
            Color fill = Selected ? VanillaWikiTheme.CardSelected : (IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
            Color border = Selected || IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, r, fill, border);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, label, r, Selected || IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.68f);
            if (IsMouseHovering && !string.IsNullOrEmpty(tooltip))
                WikiHover.Offer(this,null,tooltip);
        }
    }
}
