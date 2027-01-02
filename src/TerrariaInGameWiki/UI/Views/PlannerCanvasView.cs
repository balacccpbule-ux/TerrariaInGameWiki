using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView : WikiTextField
{
    private readonly Action<WikiLinkTarget> onNavigateToWiki;
    private readonly Action<string> onStatusMessage;

    private WikiFacade? facade;

    // Multi-board tab bar + action toolbar
    private readonly List<(Rectangle Rect, string BoardId, string Name)> boardTabZones = [];
    private readonly List<(Rectangle Rect, int Tier)> sizeTierZones = [];
    private Rectangle newBoardBtnRect;
    private Rectangle renameBoardBtnRect;
    private Rectangle deleteBoardBtnRect;
    private int sizeTier = 2;

    public event Action<int>? OnSizeTierChanged;
    public event Action? OnOpenAiPlannerRequested;
    public event Action<PlannerNode?>? OnOpenAiPlannerNodeRequested;
    public int SizeTier
    {
        get => sizeTier;
        set
        {
            sizeTier = Math.Clamp(value, 1, 3);
            if (facade?.Planner is PlannerService planner) planner.CardTier = sizeTier;
            if(firstLevelOnly){firstLevel.Reset();cachedBoard=null;}
        }
    }

    private (float W, float H, float StepX, float StepY) GetCardMetrics() => PlannerLayout.Metrics(sizeTier);

    private static float GetSafeNodeScale(PlannerNode node) =>
        float.IsFinite(node.Scale) && node.Scale > 0.01f ? Math.Clamp(node.Scale, 0.65f, 1.80f) : 1f;

    private ToolbarBtn addEntityBtn = null!;
    private ToolbarBtn addBlankBtn = null!;
    private ToolbarBtn relayoutBtn = null!;
    private ToolbarBtn originBtn = null!;
    private ToolbarBtn missingBtn = null!;
    private ToolbarBtn directBtn = null!;
    private ToolbarBtn allLevelsBtn = null!;
    private enum RecipeView { Smart,Direct,All }
    private ToolbarBtn smartBtn=null!;
    private RecipeView recipeView=RecipeView.Smart;
    private bool firstLevelOnly=>recipeView==RecipeView.Direct;
    private bool smart=>recipeView==RecipeView.Smart;
    private readonly PlannerFirstLevel firstLevel = new();
    private bool TemporaryView=>missingOnly || firstLevelOnly;
    private bool missingOnly;
    private PlannerFolds folds=new();
    private PlannerBoard? foldedBoard;
    private Dictionary<string, NodeLiveStatus>? filteredWith;
    private Dictionary<string, NodeLiveStatus>? filteredStatuses;
    private ToolbarBtn fitAllBtn = null!;
    private ToolbarBtn aiPlanBtn = null!;
    private ToolbarBtn zoomOutBtn = null!;
    private ToolbarBtn zoomLabelBtn = null!;
    private ToolbarBtn zoomInBtn = null!;
    private ToolbarBtn clearBtn = null!;

    // Inline popups & modeless floating Quick-Inspector
    private EntityPickerOverlay? entityPicker;
    private SmartGoalPickerOverlay? smartPicker;
    private NodeEditOverlay? nodeEditor;
    private BoardRenameOverlay? boardRenamer;
    private PlannerQuickInspectorPopup? quickInspector;
    private (WikiEntry Entry, string? AnchorNodeId, string BoardId, bool PickedProduct, PlannerPlacementEdge PreviewEdge)? draggingMaterialBlock;
    private bool waitPlacementRelease;
    internal void CancelKeywordPlacement()=>draggingMaterialBlock=null;
    internal void BeginKeywordPlacement(WikiLinkTarget target,string? parentNodeId=null, bool pickedProduct=false)
    {
        if(facade?.Repository.ResolveLink(target) is not {} entry)return;
        if(WikiUISystem.ShiftDown){CloseQuickInspector();onNavigateToWiki(target);return;}
        var board=GetCachedBoard(out var nodes);
        WikiEntry? anchor = parentNodeId != null && nodes.TryGetValue(parentNodeId, out var node) && node.LinkTarget is { } link
            ? facade.Repository.ResolveLink(link) : null;
        var previewEdge = PlannerService.PlacementDirection(facade.Relations, anchor, entry, pickedProduct);
        CloseMenusAndPopups();CloseQuickInspector();linkingFromNodeId=null;CancelPasteMode();
        draggingMaterialBlock=(entry,parentNodeId,board.Id,pickedProduct,previewEdge);waitPlacementRelease=Main.mouseLeft;
        onStatusMessage(WikiUi.Format("点击画布空白处放置「{0}」，右键或 Esc 取消。","Click to place {0}. Right-click or Esc to cancel.",entry.Title));
    }

    // Right-click context menu & right-drag marquee multi-selection
    private int suppressChildClicksFrames;

    private bool IsToolbarBlocked(Point pt) =>
        contextMenuOpen
        || suppressChildClicksFrames > 0
        || entityPicker is not null
        || smartPicker is not null
        || nodeEditor is not null
        || boardRenamer is not null
        || (quickInspector is not null && quickInspector.ContainsScreenPoint(pt));

    private readonly HashSet<string> selectedNodeIds = [];
    private bool rightPressingCanvas;
    private Vector2 rightPressStart;
    private bool marqueeSelecting;
    private Rectangle marqueeRect;
    private bool marqueeAdditive;

    // Connecting mode
    private string? linkingFromNodeId;
    private PlannerEdgeStyle linkingStyle = PlannerEdgeStyle.Arrow;

    // Recipe ghosts have explicit offsets. A temporary board is laid out by the planner.
    private WikiRecipe? pasteRecipe;
    private IReadOnlyList<PlannerImportNode>? pasteNodes;
    private IReadOnlyList<PlannerImportEdge>? pasteEdges;
    private IReadOnlyList<Vector2>? pasteOffsets;
    private (int Tier,float Aspect)? automaticPaste;
    private Vector2 pasteCenter;

    // Left-click drag node / Shift+drag subtree / drag attached sticky note / left-click pan canvas
    private string? selectedNodeId;
    private string? draggingNodeId;
    private Vector2 dragNodeOffset;
    private Vector2 dragPreviewPos;
    private readonly Dictionary<string, Vector2> subtreeDragInitial = [];

    private string? draggingNoteNodeId;
    private Vector2 dragNoteStartMouseWorld;
    private Vector2 dragNoteInitialOffset;
    private Vector2 dragNotePreviewOffset;

    private bool panningCanvas;
    private Vector2 panStartMouse;
    private Vector2 panStartOffset;
    private Vector2 viewOffset;
    private float viewZoom = 1f;
    private Vector2 targetViewOffset;
    private float targetViewZoom = 1f;
    private bool cameraAnimating;

    private PlannerBoard? cachedBoard;
    private PlannerBoard? completeBoard;
    private PlannerForest forest=null!;
    private string? locatedNode;
    private long locatedUntil;
    private Dictionary<string, PlannerNode>? cachedNodeMap;
    private int cachedRevision = -1;
    private static readonly RasterizerState ScissorRasterizer = new() { ScissorTestEnable = true };

    private bool prevLeftDown;
    private bool prevRightDown;
    private bool prevW, prevA, prevS, prevD, prevEnter, prevDel, prevZ, prevY;
    private string? lastClickedNodeId;
    private double lastClickTime;

    private const float BoardBarHeight = 32f;
    private const float ToolbarHeight = 40f;
    private const float CanvasTopOffset = BoardBarHeight + ToolbarHeight;
    private const float NoteWidth = 176f;
    private const float NoteHeight = 42f;
    internal const float MinZoom = 0.015f;
    private const int DockClearance = 46;
    internal const float MaxZoom = 2.0f;
    private const float LodZoomThreshold = 0.38f;
    private static readonly Rectangle OnePixel = new(0, 0, 1, 1);

    public bool IsAnyInputFocused =>
        entityPicker?.IsInputFocused == true ||
        smartPicker?.IsInputFocused == true ||
        IsInlineEditingText ||
        nodeEditor?.IsInputFocused == true ||
        boardRenamer?.IsInputFocused == true ||
        quickInspector?.IsInputFocused == true;

    public bool IsPasteModeActive => pasteNodes is not null;

    public bool TryCancelTransientMode()
    {
        if (draggingMaterialBlock is not null)
        {
            draggingMaterialBlock = null;
            onStatusMessage(WikiUi.T("已取消拖放材料块。","Drag cancelled."));
            return true;
        }
        if (linkingFromNodeId is not null)
        {
            linkingFromNodeId = null;
            onStatusMessage(WikiUi.T("已取消连线。","Connection cancelled."));
            return true;
        }
        if (pasteNodes is not null)
        {
            CancelPasteMode();
            onStatusMessage(WikiUi.T("已取消选位粘贴。","Placement cancelled."));
            return true;
        }
        if (contextMenuOpen)
        {
            DismissMenu(true);
            return true;
        }
        if (IsInlineEditingText)
        {
            CommitInlineTextEdit();
            onStatusMessage(WikiUi.T("已完成原地文本编辑。","Editing complete."));
            return true;
        }
        if (entityPicker is not null || smartPicker is not null || nodeEditor is not null || boardRenamer is not null)
        {
            CloseMenusAndPopups();
            return true;
        }
        if (toolMode != CanvasToolMode.Select)
        {
            toolMode = CanvasToolMode.Select;
            activeStrokePoints = null;
            erasingDrag = false;
            onStatusMessage(WikiUi.T("已切回选择模式。","Selection mode."));
            return true;
        }
        if (quickInspector is not null)
        {
            CloseQuickInspector();
            return true;
        }
        return false;
    }

    public PlannerCanvasView(Action<WikiLinkTarget> onNavigateToWiki, Action<string> onStatusMessage)
    {
        this.onNavigateToWiki = onNavigateToWiki;
        this.onStatusMessage = onStatusMessage;
        BuildToolbar();
    }

    private void BuildToolbar()
    {
        float y = BoardBarHeight + 5f;
        addEntityBtn = new ToolbarBtn(WikiUi.T("+添加物品/Boss","+ Item/Boss"), WikiUi.T("优先推荐当前时期 Boss 与装备，支持滚轮翻页和一键合成树","Suggested gear and bosses for your stage. Scroll for more or create a tree."), () =>
        {
            Rectangle canvas = GetCanvasRect();
            OpenEntityPicker(ScreenToWorld(new Vector2(canvas.Center.X, canvas.Center.Y), canvas));
        });
        addEntityBtn.Top.Set(y, 0f); addEntityBtn.Width.Set(118f, 0f); addEntityBtn.Height.Set(30f, 0f);
        Append(addEntityBtn);

        addBlankBtn = new ToolbarBtn(WikiUi.T("+空白任务","+ Task"), WikiUi.T("在画布中央创建自定义规划卡片","Add a blank task at the center"), () =>
        {
            Rectangle canvas = GetCanvasRect();
            CreateBlankNodeAt(ScreenToWorld(new Vector2(canvas.Center.X, canvas.Center.Y), canvas));
        });
        addBlankBtn.Top.Set(y, 0f); addBlankBtn.Width.Set(82f, 0f); addBlankBtn.Height.Set(30f, 0f);
        Append(addBlankBtn);

        relayoutBtn = new ToolbarBtn(WikiUi.T("⊞ 均匀重排","⊞ Arrange"), WikiUi.T("沿当前主要方向按层级重排整张画板，紫色表示共享材料的额外连线","Arrange by level. Purple lines connect shared materials."), RelayoutCurrentBoardUniform);
        relayoutBtn.Top.Set(y, 0f); relayoutBtn.Width.Set(86f, 0f); relayoutBtn.Height.Set(30f, 0f);
        Append(relayoutBtn);

        originBtn = new ToolbarBtn(WikiUi.T("⌂ 原点","⌂ Reset"), WikiUi.T("视角回到 (0, 0) 并重置为 100% 缩放","Return to the origin at 100% zoom"), ReturnToOrigin);
        originBtn.Top.Set(y, 0f); originBtn.Width.Set(68f, 0f); originBtn.Height.Set(30f, 0f);
        Append(originBtn);

        fitAllBtn = new ToolbarBtn(WikiUi.T("居中全览","Fit"), WikiUi.T("自动缩放并居中显示当前可见节点","Center visible nodes and fit them to the screen"), FitAllNodes);
        fitAllBtn.Top.Set(y, 0f); fitAllBtn.Width.Set(74f, 0f); fitAllBtn.Height.Set(30f, 0f);
        Append(fitAllBtn);

        missingBtn = new ToolbarBtn(WikiUi.T("只看缺少材料","Missing only"),
            WikiUi.T("隐藏已备齐的材料及其前置分支，保留目标和待合成的中间件。再次点击显示全部。",
                "Hide supplied branches. Keep goals and items still to craft. Click again to show all."), ToggleMissing);
        missingBtn.Top.Set(y,0); missingBtn.Width.Set(110,0); missingBtn.Height.Set(30,0);
        Append(missingBtn);

        smartBtn=new ToolbarBtn(WikiUi.T("智能列树","Smart"),
            WikiUi.T("自动展开缺少的材料。已备齐的分支保留物品，点展开可查看下级配方。","Expand missing branches. Open a stocked item to inspect its ingredients."),
            ()=>SetRecipeMode(RecipeView.Smart)){Active=true};
        directBtn=new ToolbarBtn(WikiUi.T("只看一级","Direct"),
            WikiUi.T("关闭智能列树，只显示目标和直接材料。","Show goals and their direct ingredients only."),
            ()=>SetRecipeMode(RecipeView.Direct));
        allLevelsBtn=new ToolbarBtn(WikiUi.T("全部列出","All levels"),
            WikiUi.T("关闭智能列树，列出所有层级，包括已备齐的材料。","Show all levels, including stocked ingredients."),
            ()=>SetRecipeMode(RecipeView.All));
        foreach(var btn in new[]{smartBtn,directBtn,allLevelsBtn})
        {
            btn.Top.Set(y,0);btn.Width.Set(76,0);btn.Height.Set(30,0);
            Append(btn);
        }

        aiPlanBtn = new ToolbarBtn(WikiUi.T("✦ 快速 AI","✦ Quick AI"), WikiUi.T("打开规划板快速 AI","Open quick AI for this board"), () =>
        {
            SoundEngine.PlaySound(SoundID.MenuTick);
            if(chatReturn is {} back){ClearChatReturn();back();}
            else OnOpenAiPlannerRequested?.Invoke();
        });
        aiPlanBtn.Top.Set(y, 0f); aiPlanBtn.Width.Set(78f, 0f); aiPlanBtn.Height.Set(30f, 0f);
        Append(aiPlanBtn);

        zoomOutBtn = new ToolbarBtn("-", WikiUi.T("缩小画布（支持 1.5%~200% 滚轮缩放）","Zoom out (1.5% to 200%)"), () => AdjustZoom(-0.12f, null));
        zoomOutBtn.Top.Set(y, 0f); zoomOutBtn.Width.Set(28f, 0f); zoomOutBtn.Height.Set(30f, 0f);
        Append(zoomOutBtn);

        zoomLabelBtn = new ToolbarBtn("100%", WikiUi.T("点击重置缩放到 100%","Reset zoom to 100%"), () => AdjustZoom(1f - viewZoom, null));
        zoomLabelBtn.Top.Set(y, 0f); zoomLabelBtn.Width.Set(50f, 0f); zoomLabelBtn.Height.Set(30f, 0f);
        Append(zoomLabelBtn);

        zoomInBtn = new ToolbarBtn("+", WikiUi.T("放大画布（支持 1.5%~200% 滚轮缩放）","Zoom in (1.5% to 200%)"), () => AdjustZoom(0.12f, null));
        zoomInBtn.Top.Set(y, 0f); zoomInBtn.Width.Set(28f, 0f); zoomInBtn.Height.Set(30f, 0f);
        Append(zoomInBtn);

        clearBtn = new ToolbarBtn(WikiUi.T("清空","Clear"), WikiUi.T("清空当前画板内容","Clear this board"), () =>
        {
            facade?.Planner.ClearBoard();
            selectedNodeId = null;
            selectedNodeIds.Clear();
            linkingFromNodeId = null;
            draggingMaterialBlock = null;
            CancelPasteMode();
            CloseMenusAndPopups();
            CloseQuickInspector();
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(WikiUi.T("已清空当前规划板。","Board cleared."));
        });
        clearBtn.Top.Set(y, 0f); clearBtn.Width.Set(52f, 0f); clearBtn.Height.Set(30f, 0f);
        Append(clearBtn);
    }

    public void BindFacade(WikiFacade wikiFacade)
    {
        if (facade is not null)
            facade.Planner.Changed -= SyncViewportFromBoard;
        facade = wikiFacade;folds=new();cachedBoard=null;cachedNodeMap=null;foldedBoard=null;
        if (facade.Planner is PlannerService planner) planner.CardTier = sizeTier;
        facade.Planner.Changed += SyncViewportFromBoard;
        SyncViewportFromBoard();
    }

    public void Unbind()
    {
        if (facade is not null)
            facade.Planner.Changed -= SyncViewportFromBoard;
        facade = null;
        draggingMaterialBlock = null;
        CancelPasteMode();
        CloseMenusAndPopups();
        CloseQuickInspector();
    }

    public void BlurInput()
    {
        entityPicker?.Blur();
        nodeEditor?.Blur();
        boardRenamer?.Blur();
        quickInspector?.Blur();
    }

    public void BeginPasteSubgraph(ExplorationTrailSidebar.ExportSubgraph subgraph)
    {
        CloseMenusAndPopups();
        linkingFromNodeId = null;
        pasteRecipe = null;
        pasteNodes = subgraph.Nodes;
        pasteEdges = subgraph.Edges;
        pasteOffsets = subgraph.RelativeOffsets;
        automaticPaste=null;
        pasteCenter=Vector2.Zero;
        RefreshPasteLayout();
        previewRoutes = null;
        onStatusMessage(WikiUi.Format("左键放置整棵树（{0} 个节点），右键或 Esc 取消。","Click to place the tree ({0} nodes). Right-click or Esc to cancel.",subgraph.Nodes.Count));
    }

    private void RefreshPasteLayout()
    {
        if(pasteNodes is not {Count:>0} || pasteEdges==null || facade?.Planner is not PlannerService planner ||
           (pasteOffsets!=null && automaticPaste==null) || automaticPaste==(planner.CardTier,planner.LayoutAspect))return;
        var placed=planner.PreviewPaste(pasteNodes,pasteEdges);
        pasteOffsets=placed.Select(n=>new Vector2(n.X,n.Y)).ToArray();
        pasteCenter=new((placed.Min(n=>n.X)+placed.Max(n=>n.X))/2,
            (placed.Min(n=>n.Y)+placed.Max(n=>n.Y)+GetCardMetrics().H)/2);
        automaticPaste=(planner.CardTier,planner.LayoutAspect);
        previewRoutes=null;
    }

    private Vector2 PasteOrigin(Rectangle canvas) =>
        ScreenToWorld(Main.MouseScreen,canvas)-pasteCenter-new Vector2(GetCardMetrics().W*.5f,0);

    public void CancelPasteMode()
    {
        pasteRecipe = null;
        pasteNodes = null;
        pasteEdges = null;
        pasteOffsets = null;
        automaticPaste=null;
        pasteCenter=Vector2.Zero;
        previewRoutes = null;
    }

    public void RelayoutCurrentBoardUniform()
    {
        if (facade is null)
            return;
        PlannerBoard board = facade.Planner.CurrentBoard;
        if (board.Nodes.Count == 0)
            return;

        var (cw, ch, _, _) = GetCardMetrics();
        bool vertical = PlannerRoutes.PreferVertical(board, cw, ch);
        facade.Planner.RelayoutBoardUniform(vertical);
        FitAllNodes();
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(WikiUi.Format("已按材料层级重排 {0} 个节点，Ctrl+Z 可撤销。","Arranged {0} nodes by level. Ctrl+Z to undo.",board.Nodes.Count));
    }

    private void CloseMenusAndPopups()
    {
        DismissMenu();
        if (entityPicker is not null) { entityPicker.Blur(); entityPicker.Remove(); entityPicker = null; }
        if (smartPicker is not null) { smartPicker.BlurInput(); smartPicker.Remove(); smartPicker = null; }
        CommitInlineTextEdit();
        if (nodeEditor is not null) { nodeEditor.Blur(); nodeEditor.Remove(); nodeEditor = null; }
        if (boardRenamer is not null) { boardRenamer.Blur(); boardRenamer.Remove(); boardRenamer = null; }
    }

    private void OpenSmartRelatedPicker(PlannerNode parentNode)
    {
        if (facade is null)
            return;
        CloseMenusAndPopups();
        WikiEntry? parentEntry = parentNode.LinkTarget is { } lt ? facade.Repository.ResolveLink(lt)
            : parentNode.ItemId is int iid ? facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: iid))
            : parentNode.NpcId is int nid ? facade.Repository.ResolveLink(new WikiLinkTarget(NpcId: nid))
            : null;

        smartPicker = new SmartGoalPickerOverlay(
            facade,
            WikiUi.Format("为「{0}」添加关联节点","Link a node to {0}",parentNode.Title),
            parentEntry,
            sel =>
            {
                CloseMenusAndPopups();
                var (_, _, stepX, stepY) = GetCardMetrics();
                bool isUpgrade = parentEntry is not null && sel.Entry is not null &&
                    facade.Relations.EvaluateDirectDependency(sel.Entry, parentEntry).Kind != EntityRelationKind.None &&
                    facade.Relations.EvaluateDirectDependency(parentEntry, sel.Entry).Kind == EntityRelationKind.None;

                // Place upgrades above parent, materials/sub-goals below parent (avoiding exact overlap)
                PlannerBoard curBoard = GetCachedBoard(out _);
                int siblingCount = curBoard.Edges.Count(e => isUpgrade ? e.FromNodeId == parentNode.Id : e.ToNodeId == parentNode.Id);
                float nx = parentNode.X + siblingCount * stepX * 0.85f;
                float ny = isUpgrade ? parentNode.Y - stepY : parentNode.Y + stepY;

                WikiLinkTarget? link = sel.Entry is not null ? new WikiLinkTarget(EntryId: sel.Entry.Id) : null;
                PlannerNode created = facade.Planner.AddNode(
                    sel.Title, nx, ny, sel.Entry?.PrimaryIcon, link, sel.ItemId, sel.NpcId, sel.Count);
                if (isUpgrade)
                    facade.Planner.AddEdge(parentNode.Id, created.Id);
                else
                    facade.Planner.AddEdge(created.Id, parentNode.Id);

                selectedNodeId = created.Id;
                selectedNodeIds.Clear();
                selectedNodeIds.Add(created.Id);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.T($"已添加关联节点「{created.Title}」{(sel.Count > 1 ? $" ×{sel.Count}" : "")} 并自动建立依赖箭头！",$"Linked {created.Title}{(sel.Count > 1 ? $" ×{sel.Count}" : "")}"));
            },
            CloseMenusAndPopups, parentNode.SelectedRecipe);
        PositionPopupCentered(smartPicker, 480f, 390f);
        Append(smartPicker);
        smartPicker.FocusInput();
    }

    private void OpenQuickInspector(PlannerNode node)
    {
        if (facade is null)
            return;
        CloseMenusAndPopups();
        CloseQuickInspector();

        quickInspector = new PlannerQuickInspectorPopup(
            facade,
            node,
            findLiveNode: () =>
            {
                GetCachedBoard(out var nodes);
                return nodes.GetValueOrDefault(node.Id);
            },
            onStartDragMaterial: BeginKeywordPlacement,
            onOpenInFullWiki: target =>
            {
                CloseQuickInspector();
                onNavigateToWiki(target);
            },
            onStatusMessage: onStatusMessage,
            onClose: CloseQuickInspector);

        float pw = Math.Clamp(Width.Pixels * 0.44f, 340f, 470f);
        float ph = Math.Clamp(Height.Pixels - CanvasTopOffset - 24f, 320f, 520f);
        float px = Math.Clamp(Width.Pixels - pw - 16f, 10f, Math.Max(10f, Width.Pixels - pw - 10f));
        float py = CanvasTopOffset + 10f;
        quickInspector.Left.Set(px, 0f);
        quickInspector.Top.Set(py, 0f);
        Append(quickInspector);
        quickInspector.SetSizeAndRebuild(pw, ph);
        SoundEngine.PlaySound(SoundID.MenuOpen);
        onStatusMessage(WikiUi.Format("已打开「{0}」浮窗热编辑（实时自动保存，支持左键材料块拖放到画布）。","Editing {0} · Auto-save on. Drag ingredients onto the board.",node.Title));
    }

    private void CloseQuickInspector()
    {
        if (quickInspector is not null)
        {
            quickInspector.Blur();
            quickInspector.Remove();
            quickInspector = null;
        }
    }

    private void OrganizeSelectionToTodo(IReadOnlyList<string> nodeIds)
    {
        if (facade is null || nodeIds.Count == 0)
            return;
        TodoTask? created = facade.Planner.OrganizeNodesToTodo(nodeIds, customTitle: null, pinToHud: true);
        if (created is not null)
        {
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(WikiUi.Format("已将选中的 {0} 个块一键整理为待办任务「{1}」（可在便携百科查看）！","Grouped {0} nodes into the task {1}.",nodeIds.Count,created.Title));
        }
    }

    private void DeleteNodesList(IReadOnlyList<string> ids)
    {
        if (facade is null || ids.Count == 0)
            return;
        facade.BoardEditor.RemoveNodes(ids);
        foreach (string id in ids)
        {
            selectedNodeIds.Remove(id);
            if (selectedNodeId == id) selectedNodeId = null;
            if (quickInspector?.NodeId == id) CloseQuickInspector();
        }
        selectedNodeId = selectedNodeIds.LastOrDefault();
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(WikiUi.Format("已删除 {0} 个规划节点。","Deleted {0} nodes.",ids.Count));
    }

    private string DirectSummary()=>missingOnly
        ?WikiUi.Format("缺少 {0} 项直接材料","{0} missing inputs",firstLevel.DirectCount)
        :WikiUi.Format("{0} 项直接材料","{0} direct inputs",firstLevel.DirectCount);

    private bool ShowNote(PlannerNode n)=>!string.IsNullOrWhiteSpace(n.Note) && !(firstLevelOnly && firstLevel.HideNote(n.Id));

    private void SetRecipeMode(RecipeView mode)
    {
        if(facade==null)return;
        GetCachedBoard(out _);
        recipeView=mode;
        missingOnly=false;
        folds=new();
        firstLevel.Reset();
        cachedBoard=null;
        CloseQuickInspector();
        var view=GetCachedBoard(out var visible);
        PruneHiddenSelection(visible);
        if(visible.Count>0)FrameNodes(view.Nodes);
        onStatusMessage(firstLevelOnly?DirectSummary():smart
            ?WikiUi.Format("智能列树 · 显示 {0} 个节点，已备齐的分支自动收起。","Smart · {0} nodes. Stocked branches folded.",visible.Count)
            :WikiUi.Format("全部列出 · 显示 {0} 个节点，已关闭智能列树。","All levels · {0} nodes. Smart folding off.",visible.Count));
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void ToggleMissing()
    {
        if(facade==null)return;
        missingOnly=!missingOnly;
        cachedBoard=null;
        var visible=GetCachedBoard(out var nodes);
        PruneHiddenSelection(nodes);
        int hidden=foldedBoard!.Nodes.Count-nodes.Count;
        // The filtered camera is temporary, including any zoom or pan while inspecting.
        if((firstLevelOnly || missingOnly && hidden>0) && nodes.Count>0)FrameNodes(visible.Nodes);
        if(!TemporaryView)
        {
            targetViewOffset=new Vector2(visible.ViewOffsetX,visible.ViewOffsetY);
            targetViewZoom=Math.Clamp(visible.Zoom,MinZoom,MaxZoom);
            cameraAnimating=true;
            UpdateZoomLabel();
        }
        onStatusMessage(firstLevelOnly ? DirectSummary() : missingOnly
            ? WikiUi.Format("只看缺少材料 · 已隐藏 {0} 个节点，保留目标和待合成物品。","Missing only · {0} nodes hidden. Goals and uncrafted items remain.",hidden)
            : WikiUi.T("已返回全部材料。已完成的物品可点击展开。","All materials. Expand completed items to inspect them."));
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void PruneHiddenSelection(Dictionary<string,PlannerNode> nodes)
    {
        if(menuAnchor!=null && !nodes.ContainsKey(menuAnchor.Id))DismissMenu();
        selectedNodeIds.RemoveWhere(id=>!nodes.ContainsKey(id));
        if(selectedNodeId!=null && !nodes.ContainsKey(selectedNodeId))selectedNodeId=null;
        if(linkingFromNodeId!=null && !nodes.ContainsKey(linkingFromNodeId))linkingFromNodeId=null;
        if(quickInspector!=null && !nodes.ContainsKey(quickInspector.NodeId))CloseQuickInspector();
    }

    private PlannerBoard GetCachedBoard(out Dictionary<string, PlannerNode> nodeMap)
    {
        int rev = facade!.Planner.Revision;
        if (foldedBoard is null || cachedRevision != rev)
        {
            completeBoard=facade.Planner.CurrentBoard;
            forest=new PlannerForest(completeBoard);
            if(foldedBoard?.Id!=completeBoard.Id)
            {
                missingOnly=false;recipeView=RecipeView.Smart;firstLevel.Reset();
            }
            foldedBoard=PlannerService.VisibleBoard(completeBoard);
            cachedBoard=null;
            cachedRevision=rev;
        }
        var statuses=LiveStatuses(completeBoard!);
        if(cachedBoard==null || !ReferenceEquals(filteredWith,statuses))
        {
            pinned=null;
            filteredStatuses=null;
            var stock=new PlannerReservations(forest);
            var all=folds.Project(completeBoard!,n=>{
                var live=statuses[n.Id];
                return live.OwnedEnough && live.RequiredCount>0 && stock.Credit(n,live.OwnedCount)>=live.RequiredCount;
            },smart);
            cachedBoard=missingOnly?FilterMaterials(foldedBoard,statuses):all;
            if(firstLevelOnly)cachedBoard=firstLevel.Project(cachedBoard,sizeTier,facade.Repository);
            directBtn.Active=firstLevelOnly;
            smartBtn.Active=smart;
            allLevelsBtn.Active=recipeView==RecipeView.All;
            filteredWith=statuses;
            cachedFrontier=null;
            cachedNodeMap=cachedBoard.Nodes.ToDictionary(n=>n.Id);
            missingBtn.Active=missingOnly;
            missingBtn.Label=missingOnly?"✓ "+WikiUi.T("只看缺少材料","Missing only"):WikiUi.T("只看缺少材料","Missing only");
        }
        nodeMap=cachedNodeMap!;
        return cachedBoard;
    }

    private PlannerBoard FilterMaterials(PlannerBoard board,Dictionary<string,NodeLiveStatus> statuses)
    {
        var stock=new PlannerReservations(forest);
        return PlannerBranches.Missing(board,node=>{
            var live=statuses[node.Id];
            int credit=stock.Credit(node,live.OwnedCount);
            if(credit==live.OwnedCount)return live.OwnedEnough;
            if(credit>=live.RequiredCount)return true;
            var scope=KnownMaterialCounts.Scope(liveMaterials!);
            // Keep the normal inventory and frontier caches untouched.
            filteredStatuses??=new(statuses);
            filteredStatuses[node.Id]=live with {
                OwnedEnough=false,OwnedCount=credit,Craftable=false,
                Shortfall=scope==ChestCoverage.Complete?live.RequiredCount-credit:0,
                LiveBadge=WikiUi.T($"已分配 {credit}/{live.RequiredCount} · {KnownMaterialCounts.Label(scope)}",
                    $"Allocated {credit}/{live.RequiredCount}"),BadgeColor=Color.Khaki
            };
            return false;
        });
    }

    private void SyncViewportFromBoard()
    {
        if (facade is null)
            return;
        PlannerBoard board = GetCachedBoard(out _);
        if(TemporaryView)return;
        viewOffset = new Vector2(board.ViewOffsetX, board.ViewOffsetY);
        viewZoom = Math.Clamp(board.Zoom <= 0f ? 1f : board.Zoom, MinZoom, MaxZoom);
        targetViewOffset = viewOffset;
        targetViewZoom = viewZoom;
        cameraAnimating = false;
        UpdateZoomLabel();
    }

    private void UpdateZoomLabel()
    {
        if (zoomLabelBtn is not null)
            zoomLabelBtn.Label = $"{(int)Math.Round((cameraAnimating ? targetViewZoom : viewZoom) * 100f)}%";
    }

    private void SaveCamera(float x,float y,float zoom)
    {
        if(TemporaryView || facade==null)return;
        if(completeBoard?.Nodes.Count>150 && facade.Planner is PlannerService ps)
            _=ps.SaveLargeViewport(x,y,zoom,action=>Main.QueueMainThreadAction(action),msg=>onStatusMessage(msg));
        else facade.Planner.SetViewport(x,y,zoom);
    }

    private void ReturnToOrigin()
    {
        targetViewZoom = 1f;
        targetViewOffset = Vector2.Zero;
        cameraAnimating = true;
        SaveCamera(0f, 0f, 1f);
        UpdateZoomLabel();
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(WikiUi.T("视角已回归原点 (0, 0)。","View reset."));
    }

    public void FitAllNodes()
    {
        if (facade is null)
            return;
        PlannerBoard board = GetCachedBoard(out _);
        if (board.Nodes.Count == 0)
        {
            ReturnToOrigin();
            return;
        }

        FrameNodes(board.Nodes);
        SaveCamera(targetViewOffset.X, targetViewOffset.Y, targetViewZoom);
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(WikiUi.Format("已自动居中全览全部 {0} 个节点（缩放 {1}%）。","Fit {0} nodes at {1}%.",board.Nodes.Count,(int)Math.Round(targetViewZoom * 100f)));
    }

    private Action? chatReturn;
    internal void ClearChatReturn(){chatReturn=null;aiPlanBtn.Label=WikiUi.T("✦ 快速 AI","✦ Quick AI");aiPlanBtn.Tooltip=WikiUi.T("打开规划板快速 AI","Open quick AI for this board");}
    internal void FocusChatChange(string[] nodeIds,Action returnToChat)
    {
        if(facade==null)return;
        var board=facade.Planner.CurrentBoard;
        chatReturn=returnToChat;aiPlanBtn.Label=WikiUi.T("返回对话","Back to chat");aiPlanBtn.Tooltip=WikiUi.T("返回查看这项改动时的对话","Return to the conversation for this change");
        var wanted=nodeIds.ToHashSet();
        var changed=board.Nodes.Where(n=>wanted.Contains(n.Id)).ToList();
        selectedNodeIds.Clear();selectedNodeIds.UnionWith(changed.Select(n=>n.Id));
        selectedNodeId=changed.FirstOrDefault()?.Id;
        if(board.Nodes.Count>0)FrameNodes(changed.Count>0?changed:board.Nodes);
        onStatusMessage(changed.Count>0?WikiUi.Format("「{0}」已定位本轮修改的 {1} 个节点","{0} · Located {1} changed nodes",board.Name,changed.Count):WikiUi.Format("当前画板 · {0}","Current board · {0}",board.Name));
    }

    internal void FocusRecipePlan(IReadOnlyList<PlannerNode> nodes)
    {
        CloseMenusAndPopups();
        CloseQuickInspector();
        selectedNodeIds.Clear();
        selectedNodeId = nodes[0].Id;
        selectedNodeIds.Add(selectedNodeId);
        locatedNode=nodes.Count==1?selectedNodeId:null;
        locatedUntil=Environment.TickCount64+1600;
        recipeView=RecipeView.Smart;
        missingOnly=false;
        folds=new();
        firstLevel.Reset();
        cachedBoard=null;
        GetCachedBoard(out var visible);
        if(locatedNode!=null && !visible.ContainsKey(locatedNode))
        {
            folds.RevealPath(forest,locatedNode);
            cachedBoard=null;
            GetCachedBoard(out visible);
        }
        var shown=nodes.Where(n=>visible.ContainsKey(n.Id)).ToArray();
        if(shown.Length>0)FrameNodes(shown);
        if(nodes.Count>150)
        {
            viewZoom=targetViewZoom;viewOffset=targetViewOffset;cameraAnimating=false;
        }
    }

    private void FrameNodes(IReadOnlyList<PlannerNode> nodes)
    {
        var (cw, ch, _, _) = GetCardMetrics();
        float minX = nodes.Min(n => n.X);
        float minY = nodes.Min(n => n.Y);
        float maxX = nodes.Max(n => n.X + cw * GetSafeNodeScale(n));
        float maxY = nodes.Max(n => n.Y + ch * GetSafeNodeScale(n) +
            (ShowNote(n) ? PlannerLayout.NoteReserve : 0));

        Rectangle canvas = GetCanvasRect();
        float contentW = Math.Max(200f, maxX - minX + 100f);
        float contentH = Math.Max(140f, maxY - minY + 100f);
        float usableHeight = canvas.Height - DockClearance;
        targetViewZoom = Math.Clamp(Math.Min(canvas.Width / contentW, usableHeight / contentH), MinZoom, 1.15f);

        float inset=targetViewZoom<LodZoomThreshold && nodes.Any(n=>forest.Goals.ContainsKey(n.Id))?Math.Min(160f,canvas.Width*.25f):0;
        if(inset>0)targetViewZoom=Math.Clamp(Math.Min((canvas.Width-inset)/contentW,(usableHeight-38)/contentH),MinZoom,1.15f);
        float centerX = (minX + maxX) * 0.5f;
        float centerY = (minY + maxY) * 0.5f;
        targetViewOffset = new Vector2((canvas.Width-inset) * 0.5f / targetViewZoom - centerX, usableHeight * 0.5f / targetViewZoom - centerY);
        cameraAnimating = true;
        UpdateZoomLabel();
    }

    private void AdjustZoom(float delta, Vector2? screenPivot)
    {
        float baseZoom = cameraAnimating ? targetViewZoom : viewZoom;
        Vector2 baseOffset = cameraAnimating ? targetViewOffset : viewOffset;
        float nextZoom = Math.Clamp(baseZoom + delta, MinZoom, MaxZoom);
        if (Math.Abs(nextZoom - baseZoom) < 0.001f)
            return;

        Rectangle canvas = GetCanvasRect();
        Vector2 pivot = screenPivot ?? new Vector2(canvas.Center.X, canvas.Center.Y);
        Vector2 worldBefore = new((pivot.X - canvas.X) / baseZoom - baseOffset.X, (pivot.Y - canvas.Y) / baseZoom - baseOffset.Y);
        Vector2 worldAfter = new((pivot.X - canvas.X) / nextZoom - baseOffset.X, (pivot.Y - canvas.Y) / nextZoom - baseOffset.Y);
        targetViewZoom = nextZoom;
        targetViewOffset = baseOffset + (worldAfter - worldBefore);
        cameraAnimating = true;

        SaveCamera(targetViewOffset.X, targetViewOffset.Y, targetViewZoom);
        UpdateZoomLabel();
    }

    private void CreateBlankNodeAt(Vector2 worldPos)
    {
        if (facade is null)
            return;
        var (cw, ch, _, _) = GetCardMetrics();
        int n = facade.Planner.CurrentBoard.Nodes.Count + 1;
        PlannerNode created = facade.Planner.AddNode(WikiUi.Format("规划事项 {0}","Task {0}",n), worldPos.X - cw * 0.5f, worldPos.Y - ch * 0.5f);
        selectedNodeId = created.Id;
        SoundEngine.PlaySound(SoundID.MenuTick);
        OpenNodeEditor(created);
    }

    private void BeginRecipeTreeGhost(int targetItemId)
    {
        if (facade is null)
            return;
        WikiEntry? rootEntry = facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: targetItemId));
        if (rootEntry is null)
            return;

        // Build recipe tree subgraph in memory for translucent cursor-follow placement (without moving camera!)
        var nodes = new List<PlannerImportNode>();
        var edges = new List<PlannerImportEdge>();
        var keys = new List<string>();
        var arrowEdges = new List<(string From, string To)>();

        string rootKey = "r0";
        nodes.Add(new PlannerImportNode(rootKey, rootEntry.Title, rootEntry.PrimaryIcon,
            new WikiLinkTarget(EntryId: rootEntry.Id), targetItemId, null, 1, ""));
        keys.Add(rootKey);

        var route=facade.Field.Best(rootEntry.RuntimeData?.Item,facade);
        int nextIdx = 1;

        // Preview direct inputs only. The selected root is the drop anchor.
        foreach (var (matId,needCount,_,_) in RecipeRoute.Materials(rootEntry,1,route==null?null:RecipeRoute.Key(route)))
        {
            if(matId==targetItemId)continue;
            if (facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: matId)) is not { } matEntry)
                continue;
            string k = $"r{nextIdx++}";
            nodes.Add(new PlannerImportNode(k, matEntry.Title, matEntry.PrimaryIcon,
                new WikiLinkTarget(EntryId: matEntry.Id), matId, null, needCount, ""));
            keys.Add(k);
            edges.Add(new PlannerImportEdge(k, rootKey, PlannerEdgeStyle.Arrow, WikiUi.T("原料","Material")));
            arrowEdges.Add((k, rootKey));
        }

        var (cw, ch, stepX, stepY) = GetCardMetrics();
        var layout = facade.Planner.ComputeUniformTreeLayout(keys, arrowEdges, cw, ch, stepX, stepY, topDown: true);
        if (keys.Count >= 12)
        {
            // The ghost uses rigid offsets after placement. Compare both
            // directions here, before those offsets become user coordinates.
            Rectangle canvas = GetCanvasRect();
            float extent(IReadOnlyDictionary<string,(float X,float Y)> p) =>
                Math.Max((p.Values.Max(v => v.X) + cw) / canvas.Width,
                    (p.Values.Max(v => v.Y) + ch) / (canvas.Height - DockClearance));
            var horizontal = facade.Planner.ComputeUniformTreeLayout(keys, arrowEdges, cw, ch, stepX, stepY, topDown: false);
            if (extent(horizontal) < extent(layout)) layout = horizontal;
        }
        var rootPos = layout[rootKey];
        var offsets = new List<Vector2>(keys.Count);
        var nodesWithOffsets = new List<PlannerImportNode>(keys.Count);
        for (int i = 0; i < keys.Count; i++)
        {
            var p = layout[keys[i]];
            float rx = p.X - rootPos.X;
            float ry = p.Y - rootPos.Y;
            offsets.Add(new Vector2(rx, ry));
            nodesWithOffsets.Add(nodes[i] with { OffsetX = rx, OffsetY = ry });
        }

        BeginPasteSubgraph(new ExplorationTrailSidebar.ExportSubgraph(rootEntry.Title, nodesWithOffsets, edges, offsets));
        pasteRecipe=route;
        onStatusMessage(WikiUi.Format("「{0}」预览直接材料，左键落位后智能列树，右键或 Esc 取消。","{0} · Click to place and expand. Right-click or Esc to cancel.",rootEntry.Title));
    }

    private void OpenEntityPicker(Vector2 worldPos)
    {
        if (facade is null)
            return;
        CloseMenusAndPopups();
        entityPicker = new EntityPickerOverlay(
            facade,
            onPickSingle: hit =>
            {
                CloseMenusAndPopups();
                BeginKeywordPlacement(new WikiLinkTarget(EntryId: hit.EntryId));
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("「{0}」已吸附光标：移动鼠标左键落位，右键或 Esc 取消。","Click to place {0}. Right-click or Esc to cancel.",hit.Title));
            },
            onPickRecipeTree: itemId =>
            {
                CloseMenusAndPopups();
                BeginRecipeTreeGhost(itemId);
                SoundEngine.PlaySound(SoundID.MenuTick);
            },
            onClose: CloseMenusAndPopups);
        PositionPopupCentered(entityPicker, 460f, 386f);
        Append(entityPicker);
        entityPicker.FocusSearch();
    }

    private void OpenNodeEditor(PlannerNode node)
    {
        if (facade is null)
            return;
        CloseMenusAndPopups();
        nodeEditor = new NodeEditOverlay(
            node,
            onSave: (title, note) =>
            {
                facade.Planner.UpdateNode(node.Id, title: title, note: note);
                CloseMenusAndPopups();
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(string.IsNullOrWhiteSpace(note) ? WikiUi.Format("已更新节点：{0}","Node updated: {0}",title) : WikiUi.Format("已更新「{0}」及绑定便签（可单拖便签调位置）","Updated {0} and its note. Drag the note to move it.",title));
            },
            onClose: CloseMenusAndPopups);
        PositionPopupCentered(nodeEditor, 390f, 198f);
        Append(nodeEditor);
        nodeEditor.FocusTitle();
    }

    private void OpenBoardRenamer(PlannerBoard board)
    {
        if (facade is null)
            return;
        CloseMenusAndPopups();
        boardRenamer = new BoardRenameOverlay(
            board.Name,
            onSave: newName =>
            {
                if (!string.IsNullOrWhiteSpace(newName))
                    facade.Planner.RenameBoard(board.Id, newName.Trim());
                CloseMenusAndPopups();
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("已重命名规划板：{0}","Board renamed: {0}",newName.Trim()));
            },
            onClose: CloseMenusAndPopups);
        PositionPopupCentered(boardRenamer, 360f, 138f);
        Append(boardRenamer);
        boardRenamer.FocusInput();
    }

    private void PositionPopupCentered(UIElement popup, float w, float h)
    {
        float pw = Math.Min(w, Math.Max(260f, Width.Pixels - 32f));
        float ph = Math.Min(h, Math.Max(130f, Height.Pixels - CanvasTopOffset - 24f));
        popup.Width.Set(pw, 0f);
        popup.Height.Set(ph, 0f);
        popup.Left.Set((Width.Pixels - pw) * 0.5f, 0f);
        popup.Top.Set(CanvasTopOffset + (Height.Pixels - CanvasTopOffset - ph) * 0.45f, 0f);
        popup.Recalculate();
    }

    public void UpdateSize(float width, float height)
    {
        Width.Set(width, 0f);
        Height.Set(height, 0f);

        float x = 10f;
        float scale=Math.Clamp((width-196f)/911f,0.2f,1f);
        void Place(ToolbarBtn btn,float step)
        {
            btn.Left.Set(x,0f);btn.Width.Set(Math.Max(12f,step*scale-5f),0f);x+=step*scale;
        }
        Place(smartBtn,89); Place(directBtn,81); Place(allLevelsBtn,81);
        Place(addEntityBtn,124); Place(addBlankBtn,88); Place(relayoutBtn,92);
        Place(originBtn,74); Place(fitAllBtn,80);
        Place(missingBtn,116); Place(aiPlanBtn,84);

        float rx = width - 10f;
        clearBtn.Left.Set(rx - 52f, 0f); rx -= 58f;
        zoomInBtn.Left.Set(rx - 28f, 0f); rx -= 31f;
        zoomLabelBtn.Left.Set(rx - 50f, 0f); rx -= 53f;
        zoomOutBtn.Left.Set(rx - 28f, 0f);

        if (entityPicker is not null) PositionPopupCentered(entityPicker, 460f, 386f);
        if (smartPicker is not null) PositionPopupCentered(smartPicker, 480f, 390f);
        if (nodeEditor is not null) PositionPopupCentered(nodeEditor, 390f, 198f);
        if (boardRenamer is not null) PositionPopupCentered(boardRenamer, 360f, 138f);
        if (quickInspector is not null)
        {
            float ql = Math.Clamp(quickInspector.Left.Pixels, 6f, Math.Max(6f, width - quickInspector.Width.Pixels - 6f));
            float qt = Math.Clamp(quickInspector.Top.Pixels, CanvasTopOffset + 4f, Math.Max(CanvasTopOffset + 4f, height - quickInspector.Height.Pixels - 6f));
            quickInspector.Left.Set(ql, 0f);
            quickInspector.Top.Set(qt, 0f);
        }

        Recalculate();
    }

    private static float CanvasAlpha=>Math.Clamp(Terraria.ModLoader.ModContent.GetInstance<WikiClientConfig>().PlannerBackgroundOpacity,0,100)/100f;
    internal Rectangle CanvasBounds=>GetCanvasRect();
    private Rectangle GetCanvasRect()
    {
        Rectangle dims = GetDimensions().ToRectangle();
        return new Rectangle(dims.X + 8, dims.Y + (int)CanvasTopOffset, Math.Max(100, dims.Width - 16), Math.Max(100, dims.Height - (int)CanvasTopOffset - 8));
    }

    private Vector2 WorldToScreen(Vector2 worldPos, Rectangle canvas) =>
        new(canvas.X + (worldPos.X + viewOffset.X) * viewZoom, canvas.Y + (worldPos.Y + viewOffset.Y) * viewZoom);

    private Vector2 ScreenToWorld(Vector2 screenPos, Rectangle canvas) =>
        new((screenPos.X - canvas.X) / viewZoom - viewOffset.X, (screenPos.Y - canvas.Y) / viewZoom - viewOffset.Y);

    private Vector2 GetNodeEffectiveWorldPos(PlannerNode node)
    {
        if (draggingNodeId == node.Id)
            return dragPreviewPos;
        if (draggingNodeId is not null && subtreeDragInitial.TryGetValue(node.Id, out Vector2 orig))
        {
            Vector2 delta = dragPreviewPos - subtreeDragInitial[draggingNodeId];
            return orig + delta;
        }
        return new Vector2(node.X, node.Y);
    }

    private Rectangle GetNodeScreenRect(PlannerNode node, Rectangle canvas)
    {
        var (cw, ch, _, pitch) = GetCardMetrics();
        float s = GetSafeNodeScale(node);
        Vector2 screen = WorldToScreen(GetNodeEffectiveWorldPos(node), canvas);
        float h=ch*s*viewZoom;
        // Keep tiny cards centred on the same ports as the world-space wires.
        int minHeight=Math.Clamp((int)((ch*s+pitch-ch+12)*viewZoom)-2,viewZoom<0.08f?2:4,14);
        int drawnHeight=Math.Max(minHeight,(int)Math.Round(h));
        return new Rectangle(
            (int)Math.Round(screen.X),
            (int)Math.Round(screen.Y+(h-drawnHeight)/2),
            Math.Max(2, (int)Math.Round(cw * s * viewZoom)),
            drawnHeight);
    }

    private Vector2 NoteOffset(PlannerNode node)
    {
        // The default starts six units below a medium card. Keep that gap on
        // other card sizes, but leave individually placed notes where they are.
        if (node.NoteOffsetX == 0f && node.NoteOffsetY == 74f)
            return new Vector2(0f, GetCardMetrics().H * GetSafeNodeScale(node) + 6f);
        return new Vector2(node.NoteOffsetX, node.NoteOffsetY);
    }

    private Rectangle GetNoteScreenRect(PlannerNode node, Rectangle canvas)
    {
        Vector2 nodeWorld = GetNodeEffectiveWorldPos(node);
        Vector2 offset = draggingNoteNodeId == node.Id
            ? dragNotePreviewOffset
            : NoteOffset(node);
        Vector2 screen = WorldToScreen(nodeWorld + offset, canvas);
        return new Rectangle(
            (int)Math.Round(screen.X),
            (int)Math.Round(screen.Y),
            Math.Max(40, (int)Math.Round(NoteWidth * viewZoom)),
            Math.Max(20, (int)Math.Round(NoteHeight * viewZoom)));
    }

    private static HashSet<string> CollectUpstreamSubtree(PlannerBoard board,string rootId)=>WikiInteraction.Upstream(board,rootId);

    private float? snapGuideWorldX;
    private float? snapGuideWorldY;

    public override void Update(GameTime gameTime)
    {
        if(!AdventureChat.Settings.AiEnabled)aiPlanBtn.Remove();
        else if(aiPlanBtn.Parent==null){Append(aiPlanBtn);aiPlanBtn.Recalculate();}
        base.Update(gameTime);
        if (facade is null)
            return;

        if (suppressChildClicksFrames > 0 && !Main.mouseLeft && !Main.mouseRight)
            suppressChildClicksFrames--;

        bool hasModal = entityPicker is not null || smartPicker is not null || nodeEditor is not null || boardRenamer is not null;
        Rectangle canvas = GetCanvasRect();
        if (facade.Planner is PlannerService layout && canvas.Width>100 && canvas.Height>100)
            layout.LayoutAspect = Math.Clamp((float)canvas.Width / (canvas.Height-DockClearance), 1f, 3.6f);
        Point mouse = Main.MouseScreen.ToPoint();
        bool overQuickInspector = quickInspector is not null && quickInspector.ContainsScreenPoint(mouse);
        bool inCanvas = canvas.Contains(mouse) && !overQuickInspector;

        bool leftDown = Main.mouseLeft;
        bool rightDown = Main.mouseRight;
        bool leftPressed = leftDown && !prevLeftDown;
        bool leftReleased = !leftDown && prevLeftDown;
        bool rightPressed = rightDown && !prevRightDown;
        bool rightReleased = !rightDown && prevRightDown;

        if (cameraAnimating && !panningCanvas)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            // Interpolate in screen space. Linear world offsets fling large
            // trees outside the canvas when moving between 3% and 100%.
            var screen=VanillaWikiTheme.SmoothApproach(viewOffset*viewZoom,targetViewOffset*targetViewZoom,16f,dt);
            viewZoom = VanillaWikiTheme.SmoothApproach(viewZoom, targetViewZoom, 16f, dt);
            viewOffset=screen/viewZoom;
            if (Math.Abs(viewZoom - targetViewZoom) < 0.001f && Vector2.DistanceSquared(viewOffset, targetViewOffset) < 0.25f)
            {
                viewZoom = targetViewZoom;
                viewOffset = targetViewOffset;
                cameraAnimating = false;
            }
        }

        PlannerBoard board = GetCachedBoard(out var nodeMap);
        // Prune deleted IDs from multi-selection set
        PruneHiddenSelection(nodeMap);

        // Mouse wheel: if cursor hovers OVER a selected card, resize THAT card (0.65x~1.80x) without zooming canvas!
        if (!hasModal && inCanvas && !contextMenuOpen)
        {
            int wheel = PlayerInput.ScrollWheelDeltaForUI;
            if (wheel != 0)
            {
                PlannerNode? hoveredNode = FindHitNode(board, canvas, mouse);
                if (viewZoom>=LodZoomThreshold && hoveredNode is not null && (selectedNodeIds.Contains(hoveredNode.Id) || hoveredNode.Id == selectedNodeId))
                {
                    float cur = GetSafeNodeScale(hoveredNode);
                    float next = Math.Clamp(cur + (wheel > 0 ? 0.10f : -0.10f), 0.65f, 1.80f);
                    if (facade.Planner.SetNodeScale(hoveredNode.Id, next))
                        onStatusMessage(WikiUi.Format("已调整「{0}」框体大小：{1}%","{0} · Size {1}%",hoveredNode.Title,(int)Math.Round(next * 100f)));
                }
                else
                {
                    float step = viewZoom < 0.22f ? Math.Min(0.06f,viewZoom*0.38f) : viewZoom < 0.5f ? 0.06f : 0.12f;
                    AdjustZoom(wheel > 0 ? step : -step, Main.MouseScreen);
                }
            }
        }

        if (hasModal)
        {
            prevLeftDown = leftDown;
            prevRightDown = rightDown;
            return;
        }

        HandleToolModeHotkeys();
        if (!contextMenuOpen && !overQuickInspector && HandleToolDockAndCanvasTools(gameTime, board, nodeMap, canvas, mouse, inCanvas, leftDown, leftPressed, leftReleased, rightPressed))
        {
            prevLeftDown = leftDown;
            prevRightDown = rightDown;
            return;
        }

        // Board Tab Bar clicks
        if (leftPressed && !contextMenuOpen && !overQuickInspector)
        {
            foreach (var (rect, tier) in sizeTierZones)
            {
                if (rect.Contains(mouse))
                {
                    if (sizeTier != tier)
                    {
                        SizeTier = tier;
                        OnSizeTierChanged?.Invoke(sizeTier);
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        onStatusMessage(WikiUi.Format("规划板卡片尺寸已切换为 {0} 级。","Card size: {0}",sizeTier));
                    }
                    prevLeftDown = leftDown; prevRightDown = rightDown; return;
                }
            }
            if (newBoardBtnRect.Contains(mouse))
            {
                int idx = facade.Planner.BoardHeaders.Count + 1;
                PlannerBoard created = facade.Planner.CreateBoard(WikiUi.T("规划板","Planner")+" "+idx, switchTo: true);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("已新建规划板：{0}","New board: {0}",created.Name));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if (renameBoardBtnRect.Contains(mouse))
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                OpenBoardRenamer(facade.Planner.CurrentBoard);
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if (deleteBoardBtnRect.Contains(mouse))
            {
                string oldName = facade.Planner.CurrentBoard.Name;
                facade.Planner.DeleteBoard(facade.Planner.ActiveBoardId);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("已删除规划板：{0}","Deleted board: {0}",oldName));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            foreach (var (rect, boardId, _) in boardTabZones)
            {
                if (rect.Contains(mouse))
                {
                    if (boardId != facade.Planner.ActiveBoardId)
                    {
                        facade.Planner.SwitchBoard(boardId);
                        selectedNodeId = null;
                        selectedNodeIds.Clear();
                        linkingFromNodeId = null;
                        draggingMaterialBlock = null;
                        CloseQuickInspector();
                        SoundEngine.PlaySound(SoundID.MenuTick);
                    }
                    prevLeftDown = leftDown; prevRightDown = rightDown; return;
                }
            }
        }
        else if (rightPressed && !contextMenuOpen)
        {
            foreach (var (rect, boardId, name) in boardTabZones)
            {
                if (rect.Contains(mouse))
                {
                    PlannerBoard? targetBoard = facade.Planner.Boards.FirstOrDefault(b => b.Id == boardId);
                    if (targetBoard is not null)
                    {
                        OpenBoardMenu(targetBoard,Main.MouseScreen);
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        prevLeftDown = leftDown; prevRightDown = rightDown; return;
                    }
                }
            }
        }

        if(contextMenuOpen)
        {
            if(leftPressed || rightPressed)HandleMenuClick(mouse,rightPressed);
            prevLeftDown=leftDown;prevRightDown=rightDown;return;
        }

        // Paste Ghost Preview mode
        if (pasteNodes is not null && pasteEdges is not null)
        {
            RefreshPasteLayout();
            if (rightPressed)
            {
                CancelPasteMode();
                onStatusMessage(WikiUi.T("已取消选位粘贴。","Placement cancelled."));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if (leftPressed && inCanvas)
            {
                var origin=PasteOrigin(canvas);
                float baseX=origin.X,baseY=origin.Y;
                if(pasteRecipe is {} route)
                {
                    CancelPasteMode();
                    Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().PlaceRecipe(route,baseX,baseY);
                    prevLeftDown=leftDown;prevRightDown=rightDown;return;
                }
                IReadOnlyList<PlannerNode> pasted = facade.Planner.PasteSubgraph(pasteNodes, pasteEdges, baseX, baseY, verticalLayout:false);
                CancelPasteMode();
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("已放置 {0} 个节点","Placed {0} nodes.",pasted.Count));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            prevLeftDown = leftDown; prevRightDown = rightDown; return;
        }

        // Drag-out material block from Quick-Inspector onto Planner canvas (instant hot-add & auto-save!)
        if (draggingMaterialBlock is { } dragMat)
        {
            if (rightPressed || dragMat.BoardId!=board.Id)
            {
                draggingMaterialBlock = null;
                onStatusMessage(WikiUi.T("已取消拖放材料块。","Drag cancelled."));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if(!leftDown)waitPlacementRelease=false;
            if (!waitPlacementRelease && leftPressed && inCanvas && FindHitNode(board,canvas,mouse)==null &&
                FindHitNote(board,canvas,mouse)==null && FindHitEdge(board,canvas,mouse)==null)
            {
                Vector2 dropWorld = ScreenToWorld(Main.MouseScreen, canvas);
                var (cw,ch,_,_)=GetCardMetrics();
                var created=facade.PlaceRelatedEntry(dragMat.Entry,dropWorld.X-cw/2,dropWorld.Y-ch/2,dragMat.AnchorNodeId,dragMat.PickedProduct);
                selectedNodeId = created.Id;
                selectedNodeIds.Clear();
                selectedNodeIds.Add(created.Id);
                draggingMaterialBlock = null;
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("已放置「{0}」。","Placed {0}.",created.Title));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            prevLeftDown = leftDown; prevRightDown = rightDown; return;
        }

        // Right-button: short click (< 6px) => context menu; drag (>= 6px) => marquee multi-select (Shift adds to selection!)
        if (rightPressed && inCanvas)
        {
            if (linkingFromNodeId is not null)
            {
                linkingFromNodeId = null;
                onStatusMessage(WikiUi.T("已取消连线。","Connection cancelled."));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            KeyboardState kbR = Keyboard.GetState();
            rightPressingCanvas = true;
            rightPressStart = Main.MouseScreen;
            marqueeSelecting = false;
            marqueeAdditive = kbR.IsKeyDown(Keys.LeftShift) || kbR.IsKeyDown(Keys.RightShift);
            prevLeftDown = leftDown; prevRightDown = rightDown; return;
        }
        else if (rightPressingCanvas && rightDown)
        {
            if (!marqueeSelecting && Vector2.Distance(Main.MouseScreen, rightPressStart) >= 6f)
                marqueeSelecting = true;
            if (marqueeSelecting)
            {
                int x1 = (int)Math.Min(rightPressStart.X, Main.MouseScreen.X);
                int y1 = (int)Math.Min(rightPressStart.Y, Main.MouseScreen.Y);
                int x2 = (int)Math.Max(rightPressStart.X, Main.MouseScreen.X);
                int y2 = (int)Math.Max(rightPressStart.Y, Main.MouseScreen.Y);
                marqueeRect = Rectangle.Intersect(canvas, new Rectangle(x1, y1, Math.Max(1, x2 - x1), Math.Max(1, y2 - y1)));
            }
            prevLeftDown = leftDown; prevRightDown = rightDown; return;
        }
        else if (rightPressingCanvas && rightReleased)
        {
            rightPressingCanvas = false;
            if (marqueeSelecting)
            {
                marqueeSelecting = false;
                if (!marqueeAdditive)
                    selectedNodeIds.Clear();
                foreach (PlannerNode n in board.Nodes)
                {
                    if (GetNodeScreenRect(n, canvas).Intersects(marqueeRect))
                        selectedNodeIds.Add(n.Id);
                }
                selectedNodeId = selectedNodeIds.LastOrDefault();
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(selectedNodeIds.Count > 0
                    ? WikiUi.Format("已框选 {0} 个节点（左键整体拖动 / 右键一键整理为待办 / Shift+右键叠加复选 / Delete 批量删除）","{0} selected. Drag to move, right-click for tasks, Shift to add or Delete to remove.",selectedNodeIds.Count)
                    : WikiUi.T("框选范围内没有节点。","No nodes in selection."));
            }
            else if (inCanvas)
            {
                PlannerNode? hitNode = FindHitNode(board, canvas, mouse);
                if (hitNode is not null)
                {
                    if (!selectedNodeIds.Contains(hitNode.Id))
                    {
                        selectedNodeIds.Clear();
                        selectedNodeIds.Add(hitNode.Id);
                    }
                    selectedNodeId = hitNode.Id;
                    OpenNodeContextMenu(hitNode, Main.MouseScreen);
                }
                else if (FindHitEdge(board, canvas, mouse) is PlannerEdge hitEdge)
                {
                    OpenEdgeContextMenu(hitEdge, Main.MouseScreen);
                }
                else
                {
                    OpenBlankContextMenu(Main.MouseScreen, ScreenToWorld(Main.MouseScreen, canvas));
                }
                SoundEngine.PlaySound(SoundID.MenuTick);
            }
            prevLeftDown = leftDown; prevRightDown = rightDown; return;
        }

        // Left-click: complete linking, drag sticky note, Shift+click multi-select, double-click Quick-Inspector, drag node/group/subtree, or pan canvas
        if (leftPressed && inCanvas)
        {
            PlannerNode? hitNode = FindHitNode(board, canvas, mouse);
            PlannerNode? hitNoteOwner = viewZoom >= .56f ? FindHitNote(board, canvas, mouse) : null;

            if (linkingFromNodeId is not null)
            {
                if (hitNode is not null && hitNode.Id != linkingFromNodeId)
                {
                    PlannerEdge? existing = board.Edges.FirstOrDefault(e => e.FromNodeId == linkingFromNodeId && e.ToNodeId == hitNode.Id);
                    if (existing is not null)
                    {
                        facade.Planner.SetEdgeStyle(existing.Id, linkingStyle);
                        onStatusMessage($"已更新连线样式为{(linkingStyle == PlannerEdgeStyle.Arrow ? WikiUi.T("指向箭头","Arrow") : WikiUi.T("普通连线","Link"))}。");
                    }
                    else
                    {
                        facade.Planner.AddStyledEdge(linkingFromNodeId, hitNode.Id, linkingStyle);
                        onStatusMessage($"已建立{(linkingStyle == PlannerEdgeStyle.Arrow ? WikiUi.T("指向箭头","Arrow") : WikiUi.T("普通连线","Link"))} →「{hitNode.Title}」");
                    }
                    SoundEngine.PlaySound(SoundID.MenuTick);
                }
                else
                {
                    onStatusMessage(WikiUi.T("已取消连线。","Connection cancelled."));
                }
                linkingFromNodeId = null;
            }
            else if (PinAt(board,mouse) is {} pin)
            {
                LocatePin(pin);
                prevLeftDown=leftDown;prevRightDown=rightDown;return;
            }
            else if (hitNode!=null && DisclosureRect(hitNode,GetNodeScreenRect(hitNode,canvas)).Contains(mouse))
            {
                lastClickedNodeId=null;
                ToggleSelectedRecipeTree(hitNode.Id);
                prevLeftDown=leftDown;prevRightDown=rightDown;return;
            }
            else if (hitNode is not null)
            {
                KeyboardState kb = Keyboard.GetState();
                bool shiftHeld = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
                double now = gameTime.TotalGameTime.TotalSeconds;

                if (!shiftHeld && lastClickedNodeId == hitNode.Id && now - lastClickTime < 0.35)
                {
                    lastClickedNodeId = null;
                    selectedNodeId = hitNode.Id;
                    selectedNodeIds.Clear();
                    selectedNodeIds.Add(hitNode.Id);
                    OpenQuickInspector(hitNode);
                }
                else
                {
                    lastClickedNodeId = hitNode.Id;
                    lastClickTime = now;

                    if (shiftHeld)
                    {
                        if (!selectedNodeIds.Add(hitNode.Id))
                            selectedNodeIds.Remove(hitNode.Id);
                        selectedNodeId = selectedNodeIds.Contains(hitNode.Id) ? hitNode.Id : selectedNodeIds.LastOrDefault();
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        onStatusMessage(WikiUi.Format("已复选 {0} 个节点（右键可一键整理为待办任务）。","{0} selected. Right-click for tasks.",selectedNodeIds.Count));
                    }
                    else if (!selectedNodeIds.Contains(hitNode.Id))
                    {
                        selectedNodeIds.Clear();
                        selectedNodeIds.Add(hitNode.Id);
                        selectedNodeId = hitNode.Id;
                    }
                    else
                    {
                        selectedNodeId = hitNode.Id;
                    }

                    draggingNodeId = hitNode.Id;
                    Vector2 worldMouse = ScreenToWorld(Main.MouseScreen, canvas);
                    dragNodeOffset = worldMouse - new Vector2(hitNode.X, hitNode.Y);
                    dragPreviewPos = new Vector2(hitNode.X, hitNode.Y);

                    subtreeDragInitial.Clear();
                    if (selectedNodeIds.Count > 1 && selectedNodeIds.Contains(hitNode.Id))
                    {
                        foreach (string id in selectedNodeIds)
                        {
                            if (nodeMap.TryGetValue(id, out PlannerNode? member))
                                subtreeDragInitial[id] = new Vector2(member.X, member.Y);
                        }
                    }
                    else if (shiftHeld)
                    {
                        foreach (string id in CollectUpstreamSubtree(board, hitNode.Id))
                        {
                            if (nodeMap.TryGetValue(id, out PlannerNode? member))
                                subtreeDragInitial[id] = new Vector2(member.X, member.Y);
                        }
                        if (subtreeDragInitial.Count > 1)
                            onStatusMessage(WikiUi.Format("Shift 子树联动拖动（共 {0} 个节点）...","Dragging a branch ({0} nodes)…",subtreeDragInitial.Count));
                    }
                }
            }
            else if (hitNoteOwner is not null)
            {
                double now = gameTime.TotalGameTime.TotalSeconds;
                if (lastClickedTextId == "note:" + hitNoteOwner.Id && now - lastTextClickTime < 0.35)
                {
                    lastClickedTextId = null;
                    OpenNodeNoteMultilineEditor(hitNoteOwner);
                }
                else
                {
                    lastClickedTextId = "note:" + hitNoteOwner.Id;
                    lastTextClickTime = now;
                    selectedNodeId = hitNoteOwner.Id;
                    draggingNoteNodeId = hitNoteOwner.Id;
                    dragNoteStartMouseWorld = ScreenToWorld(Main.MouseScreen, canvas);
                    dragNoteInitialOffset = NoteOffset(hitNoteOwner);
                    dragNotePreviewOffset = dragNoteInitialOffset;
                }
            }
            else
            {
                selectedNodeId = null;
                selectedNodeIds.Clear();
                panningCanvas = true;
                panStartMouse = Main.MouseScreen;
                panStartOffset = viewOffset;
            }
        }
        else if (draggingNodeId is not null && leftDown)
        {
            Vector2 worldMouse = ScreenToWorld(Main.MouseScreen, canvas);
            Vector2 rawPos = worldMouse - dragNodeOffset;
            snapGuideWorldX = null;
            snapGuideWorldY = null;
            const float snapThresh = 8f;
            foreach (PlannerNode other in board.Nodes)
            {
                if (other.Id == draggingNodeId || subtreeDragInitial.ContainsKey(other.Id))
                    continue;
                if (!snapGuideWorldX.HasValue && Math.Abs(other.X - rawPos.X) <= snapThresh)
                {
                    rawPos.X = other.X;
                    snapGuideWorldX = other.X;
                }
                if (!snapGuideWorldY.HasValue && Math.Abs(other.Y - rawPos.Y) <= snapThresh)
                {
                    rawPos.Y = other.Y;
                    snapGuideWorldY = other.Y;
                }
            }
            dragPreviewPos = rawPos;
        }
        else if (draggingNodeId is not null && leftReleased)
        {
            snapGuideWorldX = null;
            snapGuideWorldY = null;
            string movedId = draggingNodeId;
            draggingNodeId = null;
            if (subtreeDragInitial.Count > 1 && subtreeDragInitial.TryGetValue(movedId, out Vector2 rootOrig))
            {
                Vector2 delta = dragPreviewPos - rootOrig;
                var batch = new Dictionary<string, (float X, float Y)>(subtreeDragInitial.Count);
                foreach (var (id, orig) in subtreeDragInitial)
                    batch[id] = (orig.X + delta.X, orig.Y + delta.Y);
                subtreeDragInitial.Clear();
                if(firstLevelOnly && firstLevel.Compact)
                {
                    foreach(var (id,p) in batch)firstLevel.Move(id,p.X,p.Y);
                    cachedBoard=null;
                }
                else facade.Planner.MoveNodes(batch);
            }
            else
            {
                subtreeDragInitial.Clear();
                if(firstLevelOnly && firstLevel.Compact)
                {
                    firstLevel.Move(movedId,dragPreviewPos.X,dragPreviewPos.Y);
                    cachedBoard=null;
                }
                else facade.Planner.MoveNode(movedId, dragPreviewPos.X, dragPreviewPos.Y);
            }
        }
        else if (draggingNoteNodeId is not null && leftDown)
        {
            Vector2 curWorld = ScreenToWorld(Main.MouseScreen, canvas);
            dragNotePreviewOffset = dragNoteInitialOffset + (curWorld - dragNoteStartMouseWorld);
        }
        else if (draggingNoteNodeId is not null && leftReleased)
        {
            string ownerId = draggingNoteNodeId;
            draggingNoteNodeId = null;
            facade.Planner.MoveNodeNote(ownerId, dragNotePreviewOffset.X, dragNotePreviewOffset.Y);
            onStatusMessage(WikiUi.T("已保存备注便利贴相对位置。","Note position saved."));
        }
        else if (panningCanvas && leftDown)
        {
            cameraAnimating = false;
            Vector2 delta = (Main.MouseScreen - panStartMouse) / viewZoom;
            viewOffset = panStartOffset + delta;
            targetViewOffset = viewOffset;
            targetViewZoom = viewZoom;
        }
        else if (panningCanvas && leftReleased)
        {
            panningCanvas = false;
            SaveCamera(viewOffset.X, viewOffset.Y, viewZoom);
        }

        HandleKeyboardShortcuts(board, nodeMap, canvas);

        prevLeftDown = leftDown;
        prevRightDown = rightDown;
    }

    private void HandleKeyboardShortcuts(PlannerBoard board, Dictionary<string, PlannerNode> nodeMap, Rectangle canvas)
    {
        KeyboardState kb = Keyboard.GetState();
        bool kW = kb.IsKeyDown(Keys.W) || kb.IsKeyDown(Keys.Up);
        bool kS = kb.IsKeyDown(Keys.S) || kb.IsKeyDown(Keys.Down);
        bool kA = kb.IsKeyDown(Keys.A) || kb.IsKeyDown(Keys.Left);
        bool kD = kb.IsKeyDown(Keys.D) || kb.IsKeyDown(Keys.Right);
        bool kEnter = kb.IsKeyDown(Keys.Enter);
        bool kDel = kb.IsKeyDown(Keys.Delete);
        bool ctrl = kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl);
        bool shift = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
        bool kZ = kb.IsKeyDown(Keys.Z);
        bool kY = kb.IsKeyDown(Keys.Y);

        if (!IsAnyInputFocused && !contextMenuOpen && facade is not null)
        {
            if (ctrl && kZ && !prevZ)TravelHistory(shift);
            else if (ctrl && kY && !prevY)TravelHistory(true);
        }

        bool allowNav = !IsAnyInputFocused && !contextMenuOpen && !ctrl && pasteNodes is null && board.Nodes.Count > 0 && facade is not null;
        if (allowNav)
        {
            if (kDel && !prevDel)
            {
                var toDelete = selectedNodeIds.Count > 0
                    ? selectedNodeIds.Where(nodeMap.ContainsKey).ToList()
                    : (selectedNodeId is not null && nodeMap.ContainsKey(selectedNodeId) ? [selectedNodeId] : new List<string>());
                if (toDelete.Count > 0)
                    DeleteNodesList(toDelete);
            }
            else if (kEnter && !prevEnter && selectedNodeId is not null && nodeMap.TryGetValue(selectedNodeId, out PlannerNode? openNode))
            {
                OpenQuickInspector(openNode);
            }
            else if (kW && !prevW) SelectDirectionalNode(board, nodeMap, canvas, 0, -1);
            else if (kS && !prevS) SelectDirectionalNode(board, nodeMap, canvas, 0, 1);
            else if (kA && !prevA) SelectDirectionalNode(board, nodeMap, canvas, -1, 0);
            else if (kD && !prevD) SelectDirectionalNode(board, nodeMap, canvas, 1, 0);
        }

        prevW = kW;
        prevS = kS;
        prevA = kA;
        prevD = kD;
        prevEnter = kEnter;
        prevDel = kDel;
        prevZ = kZ;
        prevY = kY;
    }

    private void SelectDirectionalNode(PlannerBoard board, Dictionary<string, PlannerNode> nodeMap, Rectangle canvas, int dx, int dy)
    {
        if (board.Nodes.Count == 0)
            return;

        if (selectedNodeId is null || !nodeMap.TryGetValue(selectedNodeId, out PlannerNode? cur))
        {
            selectedNodeId = board.Nodes[0].Id;
            EnsureNodeInView(board.Nodes[0], canvas);
            SoundEngine.PlaySound(SoundID.MenuTick);
            return;
        }

        PlannerNode? next = null;

        // Topological priority first when moving Up/Down along arrow chains
        if (dy < 0)
        {
            var parents = board.Edges
                .Where(e => e.Style == PlannerEdgeStyle.Arrow && e.FromNodeId == cur.Id && nodeMap.ContainsKey(e.ToNodeId))
                .Select(e => nodeMap[e.ToNodeId])
                .Where(p => p.Y < cur.Y - 6f)
                .OrderBy(p => Math.Abs(p.X - cur.X))
                .ToList();
            if (parents.Count > 0) next = parents[0];
        }
        else if (dy > 0)
        {
            var children = board.Edges
                .Where(e => e.Style == PlannerEdgeStyle.Arrow && e.ToNodeId == cur.Id && nodeMap.ContainsKey(e.FromNodeId))
                .Select(e => nodeMap[e.FromNodeId])
                .Where(c => c.Y > cur.Y + 6f)
                .OrderBy(c => Math.Abs(c.X - cur.X))
                .ToList();
            if (children.Count > 0) next = children[0];
        }

        // Geometric directional fallback (covers siblings, free layouts, horizontal trees)
        if (next is null)
        {
            Vector2 dir = new(dx, dy);
            float bestScore = float.MaxValue;
            foreach (PlannerNode cand in board.Nodes)
            {
                if (cand.Id == cur.Id)
                    continue;
                Vector2 v = new(cand.X - cur.X, cand.Y - cur.Y);
                float forward = Vector2.Dot(v, dir);
                if (forward <= 8f)
                    continue;
                float lateral = Math.Abs(dx != 0 ? v.Y : v.X);
                float score = forward + lateral * 2.2f;
                if (score < bestScore)
                {
                    bestScore = score;
                    next = cand;
                }
            }
        }

        if (next is not null)
        {
            selectedNodeId = next.Id;
            selectedNodeIds.Clear();
            selectedNodeIds.Add(next.Id);
            EnsureNodeInView(next, canvas);
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(WikiUi.Format("已选中：{0}（悬停滚轮调大小 · Enter 浮窗热编辑 · Delete 删除）","Selected {0}. Scroll to resize, Enter to edit or Delete to remove.",next.Title));
        }
    }

    private void EnsureNodeInView(PlannerNode node, Rectangle canvas)
    {
        Rectangle nr = GetNodeScreenRect(node, canvas);
        if (canvas.Contains(nr))
            return;
        var (cw, ch, _, _) = GetCardMetrics();
        Vector2 centerWorld = new(node.X + cw * 0.5f, node.Y + ch * 0.5f);
        float z = cameraAnimating ? targetViewZoom : viewZoom;
        targetViewZoom = z;
        targetViewOffset = new Vector2(canvas.Width * 0.5f / z - centerWorld.X, canvas.Height * 0.5f / z - centerWorld.Y);
        cameraAnimating = true;
        SaveCamera(targetViewOffset.X, targetViewOffset.Y, targetViewZoom);
    }

    private PlannerNode? FindHitNode(PlannerBoard board, Rectangle canvas, Point mouse)
    {
        if(PinAt(board,mouse) is {} pin)return pin.Node;
        for (int i = board.Nodes.Count - 1; i >= 0; i--)
        {
            if (GetNodeScreenRect(board.Nodes[i], canvas).Contains(mouse))
                return board.Nodes[i];
        }
        return null;
    }

    private PlannerNode? FindHitNote(PlannerBoard board, Rectangle canvas, Point mouse)
    {
        for (int i = board.Nodes.Count - 1; i >= 0; i--)
        {
            PlannerNode n = board.Nodes[i];
            if (ShowNote(n) && GetPureNoteScreenBounds(n, canvas, out _, out _).Contains(mouse))
                return n;
        }
        return null;
    }


    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1f) return Vector2.Distance(p, a);
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    private static (Vector2 Start, Vector2 End) GetSmartEdgeEndpoints(Rectangle rFrom, Rectangle rTo)
    {
        int dx = rTo.Center.X - rFrom.Center.X;
        int dy = rTo.Center.Y - rFrom.Center.Y;
        if (Math.Abs(dy) > Math.Abs(dx) * 1.15f)
        {
            // Vertical layout (e.g., Exploration Trail pasted top-to-bottom)
            return dy < 0
                ? (new Vector2(rFrom.Center.X, rFrom.Top), new Vector2(rTo.Center.X, rTo.Bottom))
                : (new Vector2(rFrom.Center.X, rFrom.Bottom), new Vector2(rTo.Center.X, rTo.Top));
        }
        // Horizontal layout (e.g., Recipe Tree left-to-right)
        return dx >= 0
            ? (new Vector2(rFrom.Right, rFrom.Center.Y), new Vector2(rTo.Left, rTo.Center.Y))
            : (new Vector2(rFrom.Left, rFrom.Center.Y), new Vector2(rTo.Right, rTo.Center.Y));
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle dims = GetDimensions().ToRectangle();
        Texture2D px = TextureAssets.MagicPixel.Value;

        DrawBoardTabsBar(spriteBatch, dims, px);

        Rectangle canvas = GetCanvasRect();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, canvas, WikiPalette.Classic?new Color(22,30,58):WikiPalette.Current.Dark, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder,CanvasAlpha);

        if (facade is null)
            return;

        RasterizerState prevRaster = spriteBatch.GraphicsDevice.RasterizerState;
        Rectangle prevScissor = spriteBatch.GraphicsDevice.ScissorRectangle;
        spriteBatch.End();

        Rectangle scaledScissor = Rectangle.Intersect(
            spriteBatch.GraphicsDevice.Viewport.Bounds,
            new Rectangle(
                (int)(canvas.X * Main.UIScale),
                (int)(canvas.Y * Main.UIScale),
                (int)(canvas.Width * Main.UIScale),
                (int)(canvas.Height * Main.UIScale)));

        PlannerNode? hoveredNode = null;
        PlannerBranches? highlightChain = null;
        bool begun=false;
        try
        {
            spriteBatch.GraphicsDevice.ScissorRectangle = scaledScissor;
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer, null, Main.UIScaleMatrix);
            begun=true;
        DrawBlueprintGrid(spriteBatch, canvas, px);

        // Subtle origin crosshair
        Vector2 originScreen = WorldToScreen(Vector2.Zero, canvas);
        spriteBatch.Draw(px, new Rectangle((int)originScreen.X - 8, (int)originScreen.Y, 17, 1), VanillaWikiTheme.AccentGold * 0.45f);
        spriteBatch.Draw(px, new Rectangle((int)originScreen.X, (int)originScreen.Y - 8, 1, 17), VanillaWikiTheme.AccentGold * 0.45f);

        PlannerBoard board = GetCachedBoard(out var nodeMap);
        Point mouse = Main.MouseScreen.ToPoint();
        bool isLodBirdEye = viewZoom < LodZoomThreshold;

        // 1. Draw crisp 1x1-source connections (world-space routes shared with hit testing and previews)
        bool allowEdgeHover = !IsToolbarBlocked(mouse) && !OverToolDock(mouse) &&
            !IsInlineEditingText && !marqueeSelecting && !panningCanvas && pasteNodes==null &&
            draggingNodeId==null && draggingNoteNodeId==null && draggingMaterialBlock==null &&
            linkingFromNodeId==null && toolMode==CanvasToolMode.Select;
        var dependencyBoard=highlightFrontier || missingOnly?completeBoard??board:board;
        var liveMap=filteredStatuses??filteredWith??LiveStatuses(dependencyBoard);
        BuildPins(board,nodeMap,canvas,liveMap);
        hoveredNode=allowEdgeHover && canvas.Contains(mouse)?FindHitNode(board,canvas,mouse):null;
        highlightChain=FocusAt(board,hoveredNode);

        // Alignment snap guide lines while dragging a node
        if (draggingNodeId is not null)
        {
            if (snapGuideWorldX.HasValue)
            {
                float sx = WorldToScreen(new Vector2(snapGuideWorldX.Value, 0f), canvas).X;
                spriteBatch.Draw(px, new Rectangle((int)Math.Round(sx), canvas.Y, 1, canvas.Height), VanillaWikiTheme.AccentGold * 0.55f);
            }
            if (snapGuideWorldY.HasValue)
            {
                float sy = WorldToScreen(new Vector2(0f, snapGuideWorldY.Value), canvas).Y;
                spriteBatch.Draw(px, new Rectangle(canvas.X, (int)Math.Round(sy), canvas.Width, 1), VanillaWikiTheme.AccentGold * 0.55f);
            }
        }

        DrawBoardRoutes(spriteBatch, px, board, nodeMap, canvas, mouse, allowEdgeHover, highlightChain);

        // Preview line while connecting
        if (linkingFromNodeId is not null && nodeMap.TryGetValue(linkingFromNodeId, out PlannerNode? src))
        {
            Rectangle rSrc = GetNodeScreenRect(src, canvas);
            DrawConnection(spriteBatch, px, new Vector2(rSrc.Center.X, rSrc.Center.Y), Main.MouseScreen, VanillaWikiTheme.AccentGold, 2.5f, linkingStyle == PlannerEdgeStyle.Arrow);
        }

        // 2. Draw node descriptions as clean borderless unlimited multiline pure text (double-click for in-place IME edit, drag to move)
        if (viewZoom>=.56f || inlineEditNoteNodeId!=null)
        {
            foreach (PlannerNode node in board.Nodes)
            {
                bool editingThisNote = inlineEditNoteNodeId == node.Id;
                if (!editingThisNote && !ShowNote(node))
                    continue;
                Rectangle nr = GetNodeScreenRect(node, canvas);
                Rectangle noteRect = GetPureNoteScreenBounds(node, canvas, out string[] noteLines, out float ns);
                if (editingThisNote) inlineLastRect = noteRect;
                if (!nr.Intersects(canvas) && !noteRect.Intersects(canvas))
                    continue;

                bool hoverNote = !IsInlineEditingText && toolMode == CanvasToolMode.Select && canvas.Contains(mouse) && noteRect.Contains(mouse) && !contextMenuOpen;
                if (hoverNote || draggingNoteNodeId == node.Id)
                {
                    DrawConnection(spriteBatch, px, new Vector2(nr.Center.X, nr.Bottom), new Vector2(noteRect.Center.X, noteRect.Top), VanillaWikiTheme.AccentGold * 0.45f, 1.2f, arrow: false);
                    VanillaWikiTheme.DrawVanillaBox(spriteBatch, noteRect, new Color(24, 34, 68) * 0.30f, VanillaWikiTheme.AccentGold * 0.55f);
                }

                float lineH = Math.Max(13f, VanillaWikiTheme.MeasureText("测A", ns).Y + 2f);
                for (int li = 0; li < noteLines.Length; li++)
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, noteLines[li], new Vector2(noteRect.X + 3, noteRect.Y + 2 + li * lineH), new Color(255, 244, 204) * (highlightChain?.Contains(node.Id)==false?0.25f:1f), ns);

                if (editingThisNote)
                    DrawInlineCaretInLines(spriteBatch, noteRect, noteLines, ns, lineH, 3, 2);
            }
        }

        // 2.5 Draw freehand/preset strokes & independent/bound free text annotations
        DrawStrokesAndFreeTexts(spriteBatch, px, board, nodeMap, canvas, mouse);

        // 3. Draw node cards (normal vs bird's-eye LOD) with live inventory/craft/boss status & frontier pulse
        var frontierSet=highlightFrontier?(cachedFrontier??=ComputeActionableFrontier(dependencyBoard,liveMap)):null;
        int coldIcons=0;
        float pulse = 0.65f + 0.35f * MathF.Sin((float)Main.gameTimeCache.TotalGameTime.TotalSeconds * 4.5f);

        foreach (PlannerNode node in board.Nodes)
        {
            Rectangle nr = GetNodeScreenRect(node, canvas);
            if (!nr.Intersects(canvas))
                continue;

            bool isHovered=node==hoveredNode;
            NodeLiveStatus live = liveMap.GetValueOrDefault(node.Id);
            if(live.Craftable && node.Status!=PlannerNodeStatus.Done)live=CraftBadge(node,live);
            bool isFrontier = frontierSet is not null && frontierSet.Contains(node.Id);
            bool inChain = highlightChain?.Contains(node.Id) ?? (frontierSet==null || isFrontier);
            float chainFade = inChain ? 1f : 0.46f;
            bool isSelected = selectedNodeIds.Contains(node.Id) || node.Id == selectedNodeId;
            Color border = node.Id == linkingFromNodeId
                ? VanillaWikiTheme.AccentGold
                : isFrontier
                    ? Color.Lerp(VanillaWikiTheme.AccentGold, Color.White, 0.25f * pulse)
                    : (highlightChain is not null && inChain && !isHovered)
                        ? VanillaWikiTheme.AccentGold * 0.9f
                        : isSelected
                            ? new Color(110, 224, 255)
                            : node.Status switch
                            {
                                PlannerNodeStatus.Done => new Color(108, 226, 146),
                                PlannerNodeStatus.InProgress => VanillaWikiTheme.AccentGold,
                                _ => live.OwnedEnough
                                    ? new Color(108, 232, 152) * 0.9f
                                    : (live.Craftable || live.BossDefeated ? VanillaWikiTheme.AccentGold * 0.9f : VanillaWikiTheme.WindowBorder)
                            };
            if(pinIds.Contains(node.Id))continue;
            bool goal=goals.TryGetValue(node.Id,out var stage);
            if(goal && !isHovered && !live.OwnedEnough && inChain)border=VanillaWikiTheme.AccentGold;
            // At very small scales draw a branch ending in a stock dot.
            bool waitForIcon=false;
            if(isLodBirdEye && nr.Height>=10 && node.ItemId is int itemId && itemId>0 &&
                itemId<TextureAssets.Item.Length && TextureAssets.Item[itemId]?.IsLoaded!=true)
                waitForIcon=++coldIcons>4;
            if(nr.Height<10 || waitForIcon)
            {
                var tint=isHovered || isSelected?VanillaWikiTheme.AccentGold:
                    highlightChain!=null && inChain?MaterialColor:
                    live.OwnedEnough && live.RequiredCount>0 || node.Status==PlannerNodeStatus.Done?new Color(88,221,153):
                    live.RequiredCount==0 && node.MaterialRequirement!=null?new Color(117,148,171):
                    folds.HasInputs(node.Id)?new Color(154,192,255):new Color(93,126,210);
                var mid=nr.Center;
                int dot=isHovered || isSelected?6:Math.Clamp(nr.Height-1,2,5);
                spriteBatch.Draw(px,new Rectangle(nr.X,mid.Y,nr.Width,1),tint*(.78f*chainFade));
                spriteBatch.Draw(px,new Rectangle(mid.X-dot/2,mid.Y-dot/2,dot,dot),tint*chainFade);
                continue;
            }
            Color fill = node.Status switch
            {
                PlannerNodeStatus.Done => new Color(42, 86, 74) * (0.94f * chainFade),
                PlannerNodeStatus.InProgress => new Color(76, 86, 142) * (0.95f * chainFade),
                _ => (isSelected ? VanillaWikiTheme.CardSelected : (isHovered ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardBg)) * chainFade
            };
            if(highlightChain!=null && inChain)
            {
                border=isHovered?VanillaWikiTheme.AccentGold:
                    highlightChain.Materials.Contains(node.Id)?MaterialColor:ProductColor;
                fill=isHovered?new Color(100,78,43):Color.Lerp(VanillaWikiTheme.WindowSurface,border,0.16f);
                var rim=nr;
                rim.Inflate(isHovered?4:2,isHovered?4:2);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch,rim,border*(isHovered?0.4f:0.22f),border*(isHovered?1f:0.7f));
            }
            if(node.Id==locatedNode && Environment.TickCount64<locatedUntil)
            {
                var ring=nr;
                ring.Inflate(4,4);
                border=VanillaWikiTheme.AccentGold;
                VanillaWikiTheme.DrawVanillaBox(spriteBatch,ring,Color.Transparent,Color.Lerp(border,Color.White,pulse));
            }
            if (isFrontier && inChain)
            {
                Rectangle glow = new(nr.X - 2, nr.Y - 2, nr.Width + 4, nr.Height + 4);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, glow, Color.Transparent, VanillaWikiTheme.AccentGold * (0.45f * pulse));
            }
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, nr, fill, border * chainFade, inChain ? VanillaWikiTheme.WindowInnerBorder : null);

            bool hasIcon = node.Icon is not null && node.Icon.Kind != WikiIconKind.None;

            var disclosure=DisclosureRect(node,nr);
            if (isLodBirdEye)
            {
                // Bird's-eye LOD: crisp big centered icon + clear status border, no tiny garbled text!
                int sz = Math.Max(4, Math.Min(nr.Width - 2, nr.Height - 1));
                Rectangle ic = new(nr.X + (nr.Width - sz) / 2, nr.Y + (nr.Height - sz) / 2, sz, sz);
                if (hasIcon)
                    VanillaWikiTheme.DrawNativeIcon(spriteBatch, node.Icon, ic, drawSlotFrame: false);
                else
                    spriteBatch.Draw(px, new Rectangle(nr.Center.X - 4, nr.Center.Y - 4, 8, 8), border);
            }
            else
            {
                float nodeSc = GetSafeNodeScale(node);
                float tierScale = (sizeTier switch { 1 => 0.84f, 3 => 1.18f, _ => 1.0f }) * nodeSc;
                int iconSize = Math.Max(18, Math.Min(nr.Height - 10, (int)(38 * tierScale * viewZoom)));
                Rectangle iconRect = new(nr.X + 7, nr.Y + (nr.Height - iconSize) / 2, iconSize, iconSize);
                if (hasIcon)
                    VanillaWikiTheme.DrawNativeIcon(spriteBatch, node.Icon, iconRect, drawSlotFrame: true, goldenSlot: node.Status == PlannerNodeStatus.Done || live.OwnedEnough || live.Craftable);

                float textScale = Math.Clamp(0.78f * tierScale * viewZoom, 0.54f, 1.24f);
                float tx = hasIcon ? iconRect.Right + 7 : nr.X + 9;
                string title = node.Count > 1 ? $"{node.Title} ×{node.Count}" : node.Title;
                VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(title, nr.Right - tx - 7, textScale), new Vector2(tx, nr.Y + nr.Height * 0.14f), VanillaWikiTheme.TextPrimary, textScale);

                string statusTxt;
                Color stCol;
                if (node.Status == PlannerNodeStatus.Done)
                {
                    statusTxt = WikiUi.T("✓ 已完成","✓ Done");
                    stCol = new Color(132, 236, 162);
                }
                else if(node.LinkTarget?.TileId!=null && node.ItemId==null && node.Status==PlannerNodeStatus.Pending)
                {
                    statusTxt=WikiUi.T("工作站","Station");
                    stCol=VanillaWikiTheme.LinkColor;
                }
                else if(missingOnly && live.Shortfall>0)
                {
                    statusTxt=WikiUi.T($"还缺 {live.Shortfall}  ·  {live.OwnedCount}/{live.RequiredCount}",$"Need {live.Shortfall}  ·  {live.OwnedCount}/{live.RequiredCount}");
                    stCol=new Color(255,177,134);
                }
                else if (!string.IsNullOrEmpty(live.LiveBadge))
                {
                    statusTxt = live.LiveBadge;
                    stCol = live.BadgeColor;
                }
                else
                {
                    statusTxt = node.Status == PlannerNodeStatus.InProgress ? WikiUi.T("● 进行中","● Active") : WikiUi.T("○ 未开始","○ To do");
                    stCol = node.Status == PlannerNodeStatus.InProgress ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextMuted;
                }
                if(facade!=null && WikiMultiplayerSync.Assignment(facade.Planner.ActiveBoardId,node.Id) is {} duty){
                    statusTxt=(duty.Done?"✓ ":"● ")+Main.player[duty.Player].name+" · "+statusTxt;
                    stCol=duty.Done?Color.Aquamarine:Color.Gold;
                }
                float statusRight=disclosure.IsEmpty?nr.Right:disclosure.Left+3;
                if(goal)
                {
                    string inputs=WikiUi.Format("材料 {0}/{1}","Inputs {0}/{1}",stage.Ready,stage.Total);
                    string both=inputs+"  ·  "+statusTxt;
                    statusTxt=VanillaWikiTheme.MeasureText(both,textScale*.84f).X<=statusRight-tx-7?both:live.Craftable?statusTxt:inputs;
                    stCol=stage.Ready==stage.Total?new Color(103,235,166):VanillaWikiTheme.TextPrimary;
                    DrawGoalBar(spriteBatch,px,nr,node.Id,chainFade);
                }
                else if(viewZoom<.56f && live.IsEntity && live.RequiredCount>0)
                    statusTxt=$"{live.OwnedCount}/{live.RequiredCount}";
                VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(statusTxt, statusRight - tx - 7, textScale * 0.84f), new Vector2(tx, nr.Y + nr.Height * (goal ? .46f : .52f)), stCol, textScale * 0.84f);
            }
            if(!disclosure.IsEmpty)DrawDisclosure(spriteBatch,node,disclosure,mouse);
            // Dim the entire card, including the native item sprite and outlined text.
            if(highlightChain!=null && !inChain)
                spriteBatch.Draw(px,nr,new Color(18,26,51)*0.73f);
        }

        DrawPins(spriteBatch,px,board,mouse);

        // 4. Right-drag Marquee Selection Rectangle
        if (marqueeSelecting && marqueeRect.Width > 2 && marqueeRect.Height > 2)
        {
            spriteBatch.Draw(px, marqueeRect, new Color(110, 210, 255) * 0.22f);
            spriteBatch.Draw(px, new Rectangle(marqueeRect.X, marqueeRect.Y, marqueeRect.Width, 2), VanillaWikiTheme.AccentGold * 0.9f);
            spriteBatch.Draw(px, new Rectangle(marqueeRect.X, marqueeRect.Bottom - 2, marqueeRect.Width, 2), VanillaWikiTheme.AccentGold * 0.9f);
            spriteBatch.Draw(px, new Rectangle(marqueeRect.X, marqueeRect.Y, 2, marqueeRect.Height), VanillaWikiTheme.AccentGold * 0.9f);
            spriteBatch.Draw(px, new Rectangle(marqueeRect.Right - 2, marqueeRect.Y, 2, marqueeRect.Height), VanillaWikiTheme.AccentGold * 0.9f);
        }

        // 5. Translucent ghost block when dragging a material block out of Quick-Inspector
        if (draggingMaterialBlock is { } dragMatPreview && canvas.Contains(mouse))
        {
            var (cw, ch, _, _) = GetCardMetrics();
            int gw = Math.Max(40, (int)(cw * viewZoom));
            int gh = Math.Max(28, (int)(ch * viewZoom));
            Rectangle gr = new(mouse.X - gw / 2, mouse.Y - gh / 2, gw, gh);
            if (dragMatPreview.PreviewEdge != PlannerPlacementEdge.None && dragMatPreview.AnchorNodeId is {} parentId &&
                nodeMap.TryGetValue(parentId, out var parentPreview))
            {
                var anchor = GetNodeScreenRect(parentPreview, canvas);
                (Vector2 s, Vector2 e) = dragMatPreview.PreviewEdge == PlannerPlacementEdge.FromAnchor
                    ? GetSmartEdgeEndpoints(anchor, gr) : GetSmartEdgeEndpoints(gr, anchor);
                DrawConnection(spriteBatch, px, s, e, VanillaWikiTheme.AccentGold * 0.85f, 2.2f, arrow: true);
            }
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, gr, VanillaWikiTheme.CardSelected * 0.65f, VanillaWikiTheme.AccentGold * 0.95f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"+ {dragMatPreview.Entry.Title}", new Vector2(gr.X + 8, gr.Y + 8), VanillaWikiTheme.AccentGold, Math.Clamp(0.76f * viewZoom, 0.56f, 0.92f));
        }

        // 6. Translucent 2D branching ghost preview when placing Exploration Tree on canvas
        if (pasteNodes is { } pNodes && canvas.Contains(mouse))
        {
            var (cw, ch, _, _) = GetCardMetrics();
            var origin=PasteOrigin(canvas);
            float baseX=origin.X,baseY=origin.Y;
            var ghostRects = new Dictionary<string, Rectangle>(pNodes.Count);
            for (int i = 0; i < pNodes.Count; i++)
            {
                Vector2 rel = pasteOffsets is not null && i < pasteOffsets.Count ? pasteOffsets[i] : new Vector2(0f, i * 110f);
                Vector2 sc = WorldToScreen(new Vector2(baseX + rel.X, baseY + rel.Y), canvas);
                ghostRects[pNodes[i].LocalKey] = new Rectangle((int)sc.X, (int)sc.Y, (int)(cw * viewZoom), (int)(ch * viewZoom));
            }
            DrawPasteRoutes(spriteBatch, px, canvas, baseX, baseY);
            for (int i = 0; i < pNodes.Count; i++)
            {
                Rectangle ghost = ghostRects[pNodes[i].LocalKey];
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, ghost, VanillaWikiTheme.CardSelected * 0.55f, VanillaWikiTheme.AccentGold * 0.9f);
                if (!isLodBirdEye)
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, pNodes[i].Title, new Vector2(ghost.X + 10, ghost.Y + 12 * viewZoom), VanillaWikiTheme.AccentGold, Math.Clamp(0.76f * viewZoom, 0.54f, 0.9f));
            }
        }

        // An empty filtered view, a sketch and a text-only board are all work in progress.
        if (completeBoard is { IsBlank:true } && pasteNodes is null && toolMode==CanvasToolMode.Select &&
            !IsInlineEditingText && activeStrokePoints==null && !contextMenuOpen)
        {
            string hint=WikiUi.T("点上方「添加物品/Boss」开始，也可以从百科生成合成树。",
                "Start with an item or boss above, or build a tree from the wiki.");
            VanillaWikiTheme.DrawBorderedText(spriteBatch, VanillaWikiTheme.FitSearchText(hint,canvas.Width-32,.74f),
                new Vector2(canvas.X + 16, canvas.Y + 20),VanillaWikiTheme.TextMuted,.74f);
        }
        }
        finally
        {
            if(begun)spriteBatch.End();
            spriteBatch.GraphicsDevice.ScissorRectangle = prevScissor;
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, prevRaster, null, Main.UIScaleMatrix);
        }

        DrawFloatingToolDock(spriteBatch, canvas, Main.MouseScreen.ToPoint());
        DrawBranchLegend(spriteBatch,highlightChain);

        string bagHint="";
        if(hoveredNode?.ItemId is int bagItem && liveMaterials is KnownMaterialCounts {Breakdown:{} area}
            && area.Carried?.HasExtra(bagItem)==true)
            bagHint="\n"+area.Describe(bagItem,false);
        if(hoveredNode!=null && ShowPins && cachedBoard!=null)
        {
            var state=(filteredStatuses??filteredWith??nodeStatuses).GetValueOrDefault(hoveredNode.Id);
            var pin=PinAt(cachedBoard,Main.MouseScreen.ToPoint());
            string details=state.LiveBadge??"";
            if(state.IsEntity && state.RequiredCount>0 && state.Shortfall>0)
                details=WikiUi.Format("已分配 {0}/{1}   ·   还缺 {2}","Stock {0}/{1}   ·   Missing {2}",state.OwnedCount,state.RequiredCount,state.Shortfall);
            WikiHover.Offer(this,hoveredNode.Icon,hoveredNode.Title+
                (details.Length>0?"\n"+details:"")+bagHint+
                (pin!=null?WikiUi.T("\n点击定位 · 右键查看操作","\nClick to zoom · Right-click for actions"):
                    WikiUi.T("\n滚轮缩放 · 右键查看操作","\nScroll to zoom · Right-click for actions")),details:true);
        }
        else if (hoveredNode!=null && DisclosureRect(hoveredNode,GetNodeScreenRect(hoveredNode,canvas)).Contains(Main.MouseScreen.ToPoint()))
            WikiHover.Offer(this,null,folds.IsFolded(hoveredNode.Id)?WikiUi.T("展开材料","Expand materials"):WikiUi.T("收起材料","Fold materials"));
        else if (hoveredNode is not null && !panningCanvas && draggingNodeId is null && draggingNoteNodeId is null)
        {
            string stLabel = hoveredNode.Status switch
            {
                PlannerNodeStatus.Done => WikiUi.T("已完成","Done"),
                PlannerNodeStatus.InProgress => WikiUi.T("进行中","Active"),
                _ => WikiUi.T("未开始","To do")
            };
            string tip = $"{hoveredNode.Title} [{stLabel}] ({(int)Math.Round(GetSafeNodeScale(hoveredNode) * 100f)}%)\n"+WikiUi.T("双击浮窗热编辑 | 选中悬停滚轮调大小 | 右键菜单/拖拽多选 | Delete 删除","Double-click to edit · Scroll to resize · Right-click for actions · Delete to remove");
            if (!string.IsNullOrWhiteSpace(hoveredNode.Note))
                tip += "\n"+WikiUi.T("备注：","Note: ")+hoveredNode.Note;
            WikiHover.Offer(this,hoveredNode.Icon,tip+bagHint,details:bagHint.Length>0);
        }
    }

    private void DrawBoardTabsBar(SpriteBatch sb, Rectangle dims, Texture2D px)
    {
        boardTabZones.Clear();
        sizeTierZones.Clear();
        Rectangle bar = new(dims.X + 2, dims.Y, dims.Width - 4, (int)BoardBarHeight);
        sb.Draw(px, bar, VanillaWikiTheme.HeaderBg * 0.85f);
        sb.Draw(px, new Rectangle(bar.X, bar.Bottom - 1, bar.Width, 1), VanillaWikiTheme.DividerColor);

        if (facade is null)
            return;

        Point mouse = Main.MouseScreen.ToPoint();
        int rightReserve = 266;
        int x = bar.X + 8;
        foreach (var b in facade.Planner.BoardHeaders)
        {
            bool active = b.Id == facade.Planner.ActiveBoardId;
            string display=b.Name=="规划板"?WikiUi.T("规划板","Planner"):b.Name;
            string label = display.Length > 10 ? display[..10] + "…" : display;
            int w = Math.Clamp((int)VanillaWikiTheme.MeasureText(label, 0.72f).X + 20, 66, 136);
            if (x + w > bar.Right - rightReserve)
                break;
            Rectangle tabRect = new(x, bar.Y + 3, w, 25);
            boardTabZones.Add((tabRect, b.Id, display));
            bool hover = tabRect.Contains(mouse);
            Color fill = active ? VanillaWikiTheme.CardSelected : (hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg * 0.85f);
            VanillaWikiTheme.DrawVanillaBox(sb, tabRect, fill, active ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(sb, label, tabRect, active || hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.72f);
            x += w + 4;
        }

        newBoardBtnRect = new Rectangle(Math.Min(x, bar.Right - rightReserve), bar.Y + 3, 52, 25);

        // Card size tier selector [1][2][3]
        int tierStartX = bar.Right - 208;
        VanillaWikiTheme.DrawBorderedText(sb, WikiUi.T("框:","Size"), new Vector2(tierStartX, bar.Y + 7), VanillaWikiTheme.TextMuted, 0.70f);
        for (int t = 1; t <= 3; t++)
        {
            Rectangle tr = new(tierStartX + 22 + (t - 1) * 24, bar.Y + 4, 22, 23);
            sizeTierZones.Add((tr, t));
            bool sel = sizeTier == t;
            bool hov = tr.Contains(mouse);
            VanillaWikiTheme.DrawVanillaBox(sb, tr, sel ? VanillaWikiTheme.CardSelected : (hov ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg), sel || hov ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(sb, t.ToString(), tr, sel || hov ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.68f);
            if (hov)
                WikiHover.Offer(this,null,WikiUi.Format("切换规划板卡片尺寸为 {0} 级（默认 2 级）","Card size {0} (default 2)",t));
        }

        renameBoardBtnRect = new Rectangle(bar.Right - 106, bar.Y + 3, 52, 25);
        deleteBoardBtnRect = new Rectangle(bar.Right - 50, bar.Y + 3, 44, 25);

        DrawMiniBarBtn(sb, newBoardBtnRect, WikiUi.T("+画板","+ Board"), newBoardBtnRect.Contains(mouse));
        DrawMiniBarBtn(sb, renameBoardBtnRect, WikiUi.T("重命名","Rename"), renameBoardBtnRect.Contains(mouse));
        DrawMiniBarBtn(sb, deleteBoardBtnRect, WikiUi.T("删板","Remove"), deleteBoardBtnRect.Contains(mouse));
    }

    private static void DrawMiniBarBtn(SpriteBatch sb, Rectangle rect, string label, bool hover)
    {
        VanillaWikiTheme.DrawVanillaBox(sb, rect, hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg, hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
        VanillaWikiTheme.DrawCenteredButtonText(sb, label, rect, hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.70f);
    }

    protected override void DrawChildren(SpriteBatch spriteBatch)
    {
        base.DrawChildren(spriteBatch);

        if(contextMenuOpen)DrawMenu(spriteBatch);
    }

    private void DrawBlueprintGrid(SpriteBatch sb, Rectangle canvas, Texture2D px)
    {
        float step = Math.Max(14f, 40f * viewZoom);
        Color gridCol = new Color(110, 140, 220) * (0.12f*CanvasAlpha);
        float startX = (viewOffset.X * viewZoom) % step;
        if (startX < 0) startX += step;
        for (float x = canvas.X + startX; x < canvas.Right; x += step)
            sb.Draw(px, new Rectangle((int)x, canvas.Y, 1, canvas.Height), gridCol);

        float startY = (viewOffset.Y * viewZoom) % step;
        if (startY < 0) startY += step;
        for (float y = canvas.Y + startY; y < canvas.Bottom; y += step)
            sb.Draw(px, new Rectangle(canvas.X, (int)y, canvas.Width, 1), gridCol);
    }

    /// <summary>
    /// Draws a razor-sharp line using MagicPixel with explicit 1x1 sourceRectangle (MagicPixel is 1x1000!).
    /// </summary>
    private static void DrawConnection(SpriteBatch sb, Texture2D px, Vector2 start, Vector2 end, Color color, float thickness, bool arrow)
    {
        Vector2 diff = end - start;
        float len = diff.Length();
        if (len < 0.5f)
            return;
        float angle = MathF.Atan2(diff.Y, diff.X);
        sb.Draw(px, start, OnePixel, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);

        if (arrow)
        {
            float headLen = Math.Min(len, Math.Clamp(len * 0.45f, 4f, 11f));
            sb.Draw(px, end, OnePixel, color, angle + 2.65f, new Vector2(0f, 0.5f), new Vector2(headLen, thickness), SpriteEffects.None, 0f);
            sb.Draw(px, end, OnePixel, color, angle - 2.65f, new Vector2(0f, 0.5f), new Vector2(headLen, thickness), SpriteEffects.None, 0f);
        }
    }

    private static string Truncate(string s, float maxW, float scale)
    {
        if (string.IsNullOrEmpty(s) || maxW <= 12f || VanillaWikiTheme.MeasureText(s, scale).X <= maxW)
            return s;
        for (int len = s.Length - 1; len > 1; len--)
        {
            string cand = s[..len] + "…";
            if (VanillaWikiTheme.MeasureText(cand, scale).X <= maxW)
                return cand;
        }
        return s[..1];
    }

    private sealed class ToolbarBtn : UIElement
    {
        public string Label { get; set; }
        public bool Active {get;set;}
        public string Tooltip {get;set;}
        private readonly Action onClick;
        public ToolbarBtn(string label, string tooltip, Action onClick) { Label = label; Tooltip = tooltip; this.onClick = onClick; }
        private bool Blocked(Point pt) => Parent is PlannerCanvasView owner && owner.IsToolbarBlocked(pt);
        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if (Blocked(evt.MousePosition.ToPoint()))
                return;
            onClick();
        }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            bool hover = IsMouseHovering && !Blocked(Main.MouseScreen.ToPoint());
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, Active ? VanillaWikiTheme.CardSelected : hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg, Active ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, Label, rect, hover || Active ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.74f);
            if (hover && !string.IsNullOrEmpty(Tooltip))
                WikiHover.Offer(this,null,Tooltip);
        }
    }

    private sealed class EntityPickerOverlay : UIElement
    {
        private readonly WikiFacade facade;
        private readonly Action<SearchHit> onPickSingle;
        private readonly Action<int> onPickRecipeTree;
        private readonly Action onClose;
        private readonly VanillaSearchInput searchBox;
        private readonly ToolbarBtn closeBtn;
        private IReadOnlyList<SearchHit> results = [];
        private int scrollIndex;
        private bool showingStagePicks;
        private readonly List<(Rectangle SingleRect, Rectangle TreeRect, SearchHit Hit, int? CraftableItemId)> rowHits = [];

        public bool IsInputFocused => searchBox.Focused;

        public EntityPickerOverlay(WikiFacade facade, Action<SearchHit> onPickSingle, Action<int> onPickRecipeTree, Action onClose)
        {
            this.facade = facade;
            this.onPickSingle = onPickSingle;
            this.onPickRecipeTree = onPickRecipeTree;
            this.onClose = onClose;

            searchBox = new VanillaSearchInput { Placeholder = WikiUi.T("输入物品/Boss名称或拼音（留空显示当前时期推荐，支持滚轮）...","Search items or bosses. Leave blank for suggestions...") };
            searchBox.Left.Set(12f, 0f);
            searchBox.Top.Set(38f, 0f);
            searchBox.Width.Set(-24f, 1f);
            searchBox.OnTextChanged += _ => Refresh();
            Append(searchBox);

            closeBtn = new ToolbarBtn("×", WikiUi.T("关闭","Close"), onClose);
            closeBtn.Left.Set(-34f, 1f);
            closeBtn.Top.Set(6f, 0f);
            closeBtn.Width.Set(26f, 0f);
            closeBtn.Height.Set(24f, 0f);
            Append(closeBtn);

            Refresh();
        }

        public void FocusSearch() => searchBox.Focus();
        public void Blur() => searchBox.Blur();

        private void Refresh()
        {
            string q = searchBox.Text.Trim();
            scrollIndex = 0;
            if (string.IsNullOrEmpty(q))
            {
                showingStagePicks = true;
                IReadOnlyList<SearchHit> stagePicks = facade.GetCurrentStageRecommendations(36);
                results = stagePicks.Count > 0 ? stagePicks : facade.Browse("", WikiBrowseCategory.Bosses, null, 36);
            }
            else
            {
                showingStagePicks = false;
                results = facade.Browse(q, WikiBrowseCategory.All, null, 40);
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            Rectangle rect = GetDimensions().ToRectangle();
            if (rect.Contains(Main.MouseScreen.ToPoint()))
            {
                int wheel = PlayerInput.ScrollWheelDeltaForUI;
                if (wheel != 0 && results.Count > 7)
                {
                    int maxScroll = Math.Max(0, results.Count - 7);
                    scrollIndex = Math.Clamp(scrollIndex + (wheel > 0 ? -1 : 1), 0, maxScroll);
                }
            }
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            Point pt = evt.MousePosition.ToPoint();
            foreach (var (singleRect, treeRect, hit, craftId) in rowHits)
            {
                if (craftId.HasValue && treeRect.Contains(pt))
                {
                    onPickRecipeTree(craftId.Value);
                    return;
                }
                if (singleRect.Contains(pt))
                {
                    onPickSingle(hit);
                    return;
                }
            }
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.WindowBg * 0.98f, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);
            string title = showingStagePicks ? WikiUi.T("添加物品 / Boss（★ 优先当前时期推荐 · 滚轮翻页）","Add an item or boss · Scroll for more") : $"搜索结果（共 {results.Count} 项 · 滚轮翻页）";
            VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(rect.X + 12, rect.Y + 9), VanillaWikiTheme.AccentGold, 0.80f);

            rowHits.Clear();
            Point mouse = Main.MouseScreen.ToPoint();
            int y = rect.Y + 80;
            int visible = 7;
            int end = Math.Min(results.Count, scrollIndex + visible);

            for (int i = scrollIndex; i < end; i++)
            {
                SearchHit hit = results[i];
                WikiEntry? entry = facade.Repository.GetById(hit.EntryId);
                int? craftId = entry?.RuntimeData?.Item is ItemRuntimeInfo info && info.CraftedFrom.Count > 0 ? info.ItemId : null;

                Rectangle rowRect = new(rect.X + 12, y, rect.Width - 28, 36);
                Rectangle treeRect = craftId.HasValue ? new Rectangle(rowRect.Right - 72, rowRect.Y + 5, 66, 26) : Rectangle.Empty;
                Rectangle singleRect = new(rowRect.X, rowRect.Y, craftId.HasValue ? rowRect.Width - 78 : rowRect.Width, rowRect.Height);
                rowHits.Add((singleRect, treeRect, hit, craftId));

                bool hoverRow = singleRect.Contains(mouse);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, rowRect, hoverRow ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder);

                float tx = rowRect.X + 10;
                if (hit.PrimaryIcon is not null && hit.PrimaryIcon.Kind != WikiIconKind.None)
                {
                    VanillaWikiTheme.DrawNativeIcon(spriteBatch, hit.PrimaryIcon, new Rectangle(rowRect.X + 5, rowRect.Y + 5, 26, 26), drawSlotFrame: true, goldenSlot: hit.Kind == WikiEntryKind.Boss);
                    tx = rowRect.X + 38;
                }

                VanillaWikiTheme.DrawBorderedText(spriteBatch, hit.Title, new Vector2(tx, rowRect.Y + 5), hoverRow ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.78f);
                string sub = string.IsNullOrEmpty(hit.MatchedReason) ? VanillaWikiTheme.GetKindLabel(hit.Kind) : $"{VanillaWikiTheme.GetKindLabel(hit.Kind)} · {hit.MatchedReason}";
                VanillaWikiTheme.DrawBorderedText(spriteBatch, sub, new Vector2(tx, rowRect.Y + 21), VanillaWikiTheme.TextMuted, 0.64f);

                if (craftId.HasValue)
                {
                    bool hoverTree = treeRect.Contains(mouse);
                    VanillaWikiTheme.DrawVanillaBox(spriteBatch, treeRect, hoverTree ? VanillaWikiTheme.CardSelected : VanillaWikiTheme.ButtonBg, hoverTree ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
                    VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, WikiUi.T("+合成树","+ Tree"), treeRect, hoverTree ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.68f);
                }

                if (hoverRow)
                    WikiHover.Offer(this,hit.PrimaryIcon, WikiUi.Format("点击添加「{0}」单节点","Click to add {0}",hit.Title));

                y += 40;
            }

            // Minimal scroll indicator on right edge
            if (results.Count > visible)
            {
                int trackH = visible * 40 - 4;
                int trackY = rect.Y + 80;
                int thumbH = Math.Max(24, trackH * visible / results.Count);
                int thumbY = trackY + (int)((trackH - thumbH) * ((float)scrollIndex / Math.Max(1, results.Count - visible)));
                spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.Right - 10, trackY, 4, trackH), VanillaWikiTheme.HeaderBg);
                spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.Right - 10, thumbY, 4, thumbH), VanillaWikiTheme.AccentGold * 0.85f);
            }
        }
    }

    private sealed class NodeEditOverlay : UIElement
    {
        private readonly VanillaSearchInput titleInput;
        private readonly VanillaSearchInput noteInput;
        private readonly ToolbarBtn saveBtn;
        private readonly ToolbarBtn cancelBtn;

        public bool IsInputFocused => titleInput.Focused || noteInput.Focused;

        public NodeEditOverlay(PlannerNode node, Action<string, string> onSave, Action onClose)
        {
            titleInput = new VanillaSearchInput { Placeholder = WikiUi.T("节点标题...","Node title...") };
            titleInput.SetText(node.Title, notify: false);
            titleInput.Left.Set(14f, 0f);
            titleInput.Top.Set(42f, 0f);
            titleInput.Width.Set(-28f, 1f);
            Append(titleInput);

            noteInput = new VanillaSearchInput { Placeholder = WikiUi.T("绑定备注便签（留空不显示，有字时可拖动调整位置）...","Note (blank to hide, drag to move)...") };
            noteInput.SetText(node.Note, notify: false);
            noteInput.Left.Set(14f, 0f);
            noteInput.Top.Set(98f, 0f);
            noteInput.Width.Set(-28f, 1f);
            Append(noteInput);

            void Commit() => onSave(string.IsNullOrWhiteSpace(titleInput.Text) ? node.Title : titleInput.Text.Trim(), noteInput.Text.Trim());
            titleInput.OnSubmitted += _ => Commit();
            noteInput.OnSubmitted += _ => Commit();

            saveBtn = new ToolbarBtn(WikiUi.T("保存修改","Save"), WikiUi.T("保存标题和绑定备注","Save title and note"), Commit);
            saveBtn.Left.Set(14f, 0f); saveBtn.Top.Set(148f, 0f); saveBtn.Width.Set(94f, 0f); saveBtn.Height.Set(30f, 0f);
            Append(saveBtn);

            cancelBtn = new ToolbarBtn(WikiUi.T("取消","Cancel"), WikiUi.T("放弃修改","Discard changes"), onClose);
            cancelBtn.Left.Set(118f, 0f); cancelBtn.Top.Set(148f, 0f); cancelBtn.Width.Set(74f, 0f); cancelBtn.Height.Set(30f, 0f);
            Append(cancelBtn);
        }

        public void FocusTitle() => titleInput.Focus();
        public void Blur() { titleInput.Blur(); noteInput.Blur(); }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.WindowBg * 0.98f, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("修改节点标题 / 绑定备注便签","Edit title and note"), new Vector2(rect.X + 14, rect.Y + 10), VanillaWikiTheme.AccentGold, 0.84f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("备注（绑定随节点移动，可单拖调整相对位置）：","Note (follows the node, drag to adjust)"), new Vector2(rect.X + 14, rect.Y + 78), VanillaWikiTheme.TextMuted, 0.70f);
        }
    }

    private sealed class BoardRenameOverlay : UIElement
    {
        private readonly VanillaSearchInput nameInput;
        private readonly ToolbarBtn saveBtn;
        private readonly ToolbarBtn cancelBtn;

        public bool IsInputFocused => nameInput.Focused;

        public BoardRenameOverlay(string currentName, Action<string> onSave, Action onClose)
        {
            nameInput = new VanillaSearchInput { Placeholder = WikiUi.T("输入新画板名称...","New board name...") };
            nameInput.SetText(currentName, notify: false);
            nameInput.Left.Set(14f, 0f);
            nameInput.Top.Set(42f, 0f);
            nameInput.Width.Set(-28f, 1f);
            nameInput.OnSubmitted += _ => onSave(nameInput.Text);
            Append(nameInput);

            saveBtn = new ToolbarBtn(WikiUi.T("确认重命名","Rename"), WikiUi.T("保存新名称","Save name"), () => onSave(nameInput.Text));
            saveBtn.Left.Set(14f, 0f); saveBtn.Top.Set(90f, 0f); saveBtn.Width.Set(96f, 0f); saveBtn.Height.Set(30f, 0f);
            Append(saveBtn);

            cancelBtn = new ToolbarBtn(WikiUi.T("取消","Cancel"), WikiUi.T("放弃修改","Discard changes"), onClose);
            cancelBtn.Left.Set(120f, 0f); cancelBtn.Top.Set(90f, 0f); cancelBtn.Width.Set(70f, 0f); cancelBtn.Height.Set(30f, 0f);
            Append(cancelBtn);
        }

        public void FocusInput() => nameInput.Focus();
        public void Blur() => nameInput.Blur();

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.WindowBg * 0.98f, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("重命名规划板","Rename board"), new Vector2(rect.X + 14, rect.Y + 10), VanillaWikiTheme.AccentGold, 0.86f);
        }
    }
}
