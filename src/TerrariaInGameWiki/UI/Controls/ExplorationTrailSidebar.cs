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

/// <summary>
/// Right-side 2D branching blueprint exploration canvas:
/// - Strict real-relation guard via WikiFacade.Relations (never creates fake grandparent/wrong links)
/// - Free translucent ghost placement without auto-relayouting existing nodes
/// - 3 card size tiers (1 / 2 [default] / 3)
/// - Orthogonal tree-trunk bus arrows (zero arrowhead overlap)
/// - No misclickable X button: delete ONLY via Right-click menu or Delete key
/// - WASD + Arrow keys directional tree navigation with synchronized Wiki jump
/// </summary>
internal sealed class ExplorationTrailSidebar : UIElement
{
    public sealed class TrailNode
    {
        public required string Key { get; init; }
        public required string EntryId { get; init; }
        public required string Title { get; init; }
        public WikiIconRef? Icon { get; init; }
        public int? ItemId { get; init; }
        public int? NpcId { get; init; }
        public string? ParentKey { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Scale { get; set; } = 1f;
    }

    public sealed record ExportSubgraph(
        string DefaultBoardName,
        IReadOnlyList<PlannerImportNode> Nodes,
        IReadOnlyList<PlannerImportEdge> Edges,
        IReadOnlyList<Vector2> RelativeOffsets);

    private sealed record PendingGhost(WikiEntry Entry, string? VerifiedParentKey);
    private sealed record ContextItem(string Label, Action OnClick);

    private WikiFacade? facade;
    private readonly List<TrailNode> nodes = [];
    private string? activeKey;
    private PendingGhost? pendingGhost;
    private bool collapsed = true;
    private int sizeTier = 2;
    private float expandedWidth = 268f;

    // Right-click menu
    private readonly List<ContextItem> contextItems = [];
    private Vector2 contextPos;
    private bool contextOpen;

    // 2D Blueprint viewport
    private Vector2 viewOffset = new(24f, 24f);
    private float viewZoom = 0.85f;
    private string? draggingNodeKey;
    private Vector2 dragNodeOffset;
    private bool panning;
    private Vector2 panStartMouse;
    private Vector2 panStartOffset;
    private bool prevLeftDown;
    private bool prevRightDown;
    private bool prevW, prevA, prevS, prevD, prevDel;

    private readonly Action<WikiLinkTarget> onJumpToEntry;
    private readonly Action<ExportSubgraph> onSaveAsNewBoard;
    private readonly Action<ExportSubgraph> onPasteToPlanner;
    private readonly Action onLayoutChanged;
    private readonly Action<int> onSizeTierChanged;
    private readonly Action<string> onStatusMessage;
    private readonly Func<bool> isAnyInputFocused;

    private readonly List<ClickRegion> uiClickRegions = [];
    private sealed record ClickRegion(Rectangle Rect, Action OnClick, string? HoverTip);

    public const float CollapsedWidth = 28f;
    private const float HeaderH = 30f;
    private const float SubBarH = 26f;
    private const float FooterH = 62f;
    private static readonly Rectangle OnePixel = new(0, 0, 1, 1);
    private static readonly RasterizerState ScissorRasterizer = new() { ScissorTestEnable = true };

    public bool Collapsed
    {
        get => collapsed;
        set => collapsed = value;
    }

    public float ExpandedWidth
    {
        get => expandedWidth;
        set => expandedWidth = Math.Clamp(value, 200f, 640f);
    }

    public int SizeTier
    {
        get => sizeTier;
        set => sizeTier = Math.Clamp(value, 1, 3);
    }

    public bool HasPendingGhost => pendingGhost is not null;
    public float DesiredWidth => collapsed ? CollapsedWidth : expandedWidth;

    private (float W, float H, float StepX, float StepY) GetCardMetrics() => sizeTier switch
    {
        1 => (88f, 38f, 108f, 68f),
        3 => (152f, 64f, 178f, 100f),
        _ => (116f, 50f, 138f, 84f)
    };

    public ExplorationTrailSidebar(
        Action<WikiLinkTarget> onJumpToEntry,
        Action<ExportSubgraph> onSaveAsNewBoard,
        Action<ExportSubgraph> onPasteToPlanner,
        Action onLayoutChanged,
        Action<int> onSizeTierChanged,
        Action<string> onStatusMessage,
        Func<bool> isAnyInputFocused)
    {
        this.onJumpToEntry = onJumpToEntry;
        this.onSaveAsNewBoard = onSaveAsNewBoard;
        this.onPasteToPlanner = onPasteToPlanner;
        this.onLayoutChanged = onLayoutChanged;
        this.onSizeTierChanged = onSizeTierChanged;
        this.onStatusMessage = onStatusMessage;
        this.isAnyInputFocused = isAnyInputFocused;
    }

    public void BindFacade(WikiFacade wikiFacade) => facade = wikiFacade;

    internal AgentTrail CaptureAgentTrail(string epoch)=>new(epoch,activeKey,nodes.Select(n=>
        new AgentTrailNode(n.Key,n.EntryId,n.Title,n.ParentKey,n.X,n.Y,n.Scale)).ToList(),pendingGhost!=null || draggingNodeKey!=null || panning);
    internal void RestoreAgentTrail(AgentTrail value)
    {
        var restored=value.Nodes.Select(n=>{
            var entry=facade?.Repository.GetById(n.EntryId)??throw new InvalidOperationException(WikiUi.T("探索词条已不可用。","This entry is no longer available."));
            return new TrailNode{Key=n.Key,EntryId=n.EntryId,Title=n.Title,Icon=entry.PrimaryIcon,
                ItemId=entry.RuntimeData?.Item?.ItemId,NpcId=entry.RuntimeData?.Npc?.NpcId,
                ParentKey=n.ParentKey,X=n.X,Y=n.Y,Scale=n.Scale};
        }).ToArray();
        nodes.Clear();nodes.AddRange(restored);activeKey=value.ActiveKey;pendingGhost=null;contextOpen=false;draggingNodeKey=null;
    }

    public void CancelPendingGhost() => pendingGhost = null;

    private string? ResolveVerifiedParent(WikiEntry child, string? preferredKey)
    {
        if (facade is null || nodes.Count == 0)
            return null;
        var existing = new List<(string Key, WikiEntry Entry)>(nodes.Count);
        foreach (TrailNode n in nodes)
        {
            if (facade.Repository.GetById(n.EntryId) is { } e)
                existing.Add((n.Key, e));
        }
        return facade.Relations.ResolveAutoParentKey(child, existing, preferredKey);
    }

    /// <summary>
    /// Called when the user navigates to an entry in the Wiki view.
    /// Does NOT auto-relayout existing nodes! Places new node gently near its verified parent or as a root.
    /// </summary>
    public void RecordVisit(WikiEntry entry, bool isFromLinkOrRecipe)
    {
        TrailNode? existing = nodes.FirstOrDefault(n => string.Equals(n.EntryId, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            activeKey = existing.Key;
            return;
        }

        string? verifiedParent = isFromLinkOrRecipe ? ResolveVerifiedParent(entry, activeKey) : null;
        Vector2 spot = FindNonOverlappingSpotNear(verifiedParent);
        TrailNode added = CreateTrailNode(entry, verifiedParent, spot.X, spot.Y);
        nodes.Add(added);
        activeKey = added.Key;
    }

    /// <summary>
    /// Called when the user left-clicks a recipe ingredient/station/shimmer/drop slot:
    /// Stays on the current Wiki page and starts free translucent ghost placement on the 2D Trail canvas!
    /// If another ghost was already pending, drops the previous one into an open spot without relayouting existing nodes.
    /// </summary>
    public void BeginFreePlaceChild(WikiEntry childEntry, WikiEntry? currentPageEntry)
    {
        // Ensure current page itself exists as a root anchor on the tree if not already present
        string? preferredKey = activeKey;
        if (currentPageEntry is not null)
        {
            TrailNode? pageNode = nodes.FirstOrDefault(n => string.Equals(n.EntryId, currentPageEntry.Id, StringComparison.OrdinalIgnoreCase));
            if (pageNode is null)
            {
                Vector2 rootSpot = FindNonOverlappingSpotNear(null);
                pageNode = CreateTrailNode(currentPageEntry, null, rootSpot.X, rootSpot.Y);
                nodes.Add(pageNode);
            }
            activeKey = pageNode.Key;
            preferredKey = pageNode.Key;
        }

        // If user clicked a second ingredient consecutively without dropping the previous ghost, drop previous cleanly first
        if (pendingGhost is { } prev)
        {
            CommitPendingGhostAt(FindNonOverlappingSpotNear(prev.VerifiedParentKey));
        }

        // If already on tree, highlight it instead of duplicating
        TrailNode? dup = nodes.FirstOrDefault(n => string.Equals(n.EntryId, childEntry.Id, StringComparison.OrdinalIgnoreCase));
        if (dup is not null)
        {
            onStatusMessage($"「{childEntry.Title}」已在探索树中。");
            return;
        }

        string? verifiedParent = ResolveVerifiedParent(childEntry, preferredKey);
        if (collapsed)
        {
            collapsed = false;
            onLayoutChanged();
        }

        pendingGhost = new PendingGhost(childEntry, verifiedParent);
        onStatusMessage(verifiedParent is not null
            ? $"移动鼠标到右侧 2D 探索树左键自由放置「{childEntry.Title}」（继续点下一个材料将自动落位，不打乱已有布局）。"
            : $"「{childEntry.Title}」无直接前置父节点，可自由放置为独立节点（右键取消）。");
    }

    private void CommitPendingGhostAt(Vector2 worldPos)
    {
        if (pendingGhost is not { } ghost)
            return;
        pendingGhost = null;

        if (nodes.Any(n => string.Equals(n.EntryId, ghost.Entry.Id, StringComparison.OrdinalIgnoreCase)))
            return;

        // Place strictly at chosen position WITHOUT triggering auto-relayout!
        TrailNode added = CreateTrailNode(ghost.Entry, ghost.VerifiedParentKey, worldPos.X, worldPos.Y);
        nodes.Add(added);
        // Keep activeKey on the parent so consecutive picks stay anchored to the parent item!
        if (ghost.VerifiedParentKey is null)
            activeKey = added.Key;
    }

    private TrailNode CreateTrailNode(WikiEntry entry, string? parentKey, float x, float y)
    {
        int? itemId = entry.RuntimeData?.Item?.ItemId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Item ? entry.PrimaryIcon.ResolvedId : null);
        int? npcId = entry.RuntimeData?.Npc?.NpcId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Npc ? entry.PrimaryIcon.ResolvedId : null);
        return new TrailNode
        {
            Key = Guid.NewGuid().ToString("N")[..8],
            EntryId = entry.Id,
            Title = entry.Title,
            Icon = entry.PrimaryIcon,
            ItemId = itemId,
            NpcId = npcId,
            ParentKey = parentKey,
            X = x,
            Y = y
        };
    }

    private Vector2 FindNonOverlappingSpotNear(string? parentKey)
    {
        var (cw, ch, stepX, stepY) = GetCardMetrics();
        float startX = 24f;
        float startY = 24f;

        if (parentKey is not null && nodes.FirstOrDefault(n => n.Key == parentKey) is { } parent)
        {
            int siblingCount = nodes.Count(n => n.ParentKey == parentKey);
            int col = siblingCount % 4;
            int row = siblingCount / 4;
            // Spread symmetrically around parent without moving existing nodes
            float offsetIdx = col == 0 ? 0f : (col % 2 == 1 ? (col + 1) / 2f : -col / 2f);
            startX = parent.X + offsetIdx * stepX;
            startY = parent.Y + (row + 1) * stepY;
        }
        else if (nodes.Count > 0)
        {
            startX = nodes.Max(n => n.X) + stepX;
            startY = nodes.Min(n => n.Y);
        }

        // Gentle local collision nudge only for the newly added node (never moves existing nodes!)
        float x = startX;
        float y = startY;
        for (int tries = 0; tries < 40; tries++)
        {
            bool hit = nodes.Any(n => Math.Abs(n.X - x) < cw + 8f && Math.Abs(n.Y - y) < ch + 8f);
            if (!hit)
                break;
            x += stepX;
            if ((tries + 1) % 4 == 0)
            {
                x = startX;
                y += stepY;
            }
        }
        return new Vector2(x, y);
    }

    public void ClearTrail()
    {
        nodes.Clear();
        activeKey = null;
        pendingGhost = null;
        contextOpen = false;
        viewOffset = new Vector2(24f, 24f);
        viewZoom = 0.85f;
    }

    private void RemoveNodeDisconnectChildren(string key)
    {
        int idx = nodes.FindIndex(n => n.Key == key);
        if (idx < 0)
            return;
        string title = nodes[idx].Title;
        nodes.RemoveAt(idx);
        // STRICT RULE: disconnect direct children as independent roots — NEVER reparent grandchildren onto grandparent!
        foreach (TrailNode n in nodes)
        {
            if (n.ParentKey == key)
                n.ParentKey = null;
        }
        if (activeKey == key)
            activeKey = nodes.Count > 0 ? nodes[^1].Key : null;
        onStatusMessage($"已从探索树移除「{title}」（其子节点已安全断开，不会越级错连）。");
    }

    /// <summary>
    /// Explicit manual uniform 2D tree redistribution using Codex's anti-crowding multi-row leaf layout!
    /// </summary>
    public void RelayoutTreeUniform(bool fitViewport)
    {
        if (nodes.Count == 0)
            return;

        var (cw, ch, stepX, stepY) = GetCardMetrics();
        var keys = nodes.Select(n => n.Key).ToList();
        var keySet = new HashSet<string>(keys);
        var edges = new List<(string FromKey, string ToKey)>();
        foreach (TrailNode n in nodes)
        {
            if (n.ParentKey is string pk && pk != n.Key && keySet.Contains(pk))
                edges.Add((n.Key, pk));
        }

        IReadOnlyDictionary<string, (float X, float Y)> layout = facade is not null
            ? facade.Planner.ComputeUniformTreeLayout(keys, edges, cw, ch, stepX, stepY, topDown: true)
            : PlannerLayout.ComputeUniformTreeLayout(keys, edges, cw, ch, stepX, stepY, topDown: true);

        foreach (TrailNode n in nodes)
        {
            if (layout.TryGetValue(n.Key, out var pos))
            {
                n.X = pos.X;
                n.Y = pos.Y;
            }
        }

        if (fitViewport)
            FitViewportToTree();
    }

    private void FitViewportToTree()
    {
        if (nodes.Count == 0)
            return;
        Rectangle canvas = GetCanvasRect();
        if (canvas.Width <= 40 || canvas.Height <= 40)
            return;

        var (cw, ch, _, _) = GetCardMetrics();
        float minX = nodes.Min(n => n.X);
        float minY = nodes.Min(n => n.Y);
        float maxX = nodes.Max(n => n.X + cw);
        float maxY = nodes.Max(n => n.Y + ch);

        float contentW = Math.Max(cw + 30f, maxX - minX + 40f);
        float contentH = Math.Max(ch + 30f, maxY - minY + 40f);
        viewZoom = Math.Clamp(Math.Min(canvas.Width / contentW, canvas.Height / contentH), 0.25f, 1.0f);

        float cx = (minX + maxX) * 0.5f;
        float cy = (minY + maxY) * 0.5f;
        viewOffset = new Vector2(canvas.Width * 0.5f / viewZoom - cx, canvas.Height * 0.5f / viewZoom - cy);
    }

    private ExportSubgraph BuildExportSubgraph()
    {
        var (_, _, stepX, stepY) = GetCardMetrics();
        var importNodes = new List<PlannerImportNode>(nodes.Count);
        var importEdges = new List<PlannerImportEdge>();
        var offsets = new List<Vector2>(nodes.Count);
        var validKeys = new HashSet<string>(nodes.Select(n => n.Key));

        float minX = nodes.Count > 0 ? nodes.Min(n => n.X) : 0f;
        float minY = nodes.Count > 0 ? nodes.Min(n => n.Y) : 0f;
        float scaleX = 230f / stepX;
        float scaleY = 114f / stepY;

        foreach (TrailNode n in nodes)
        {
            float ox = (n.X - minX) * scaleX;
            float oy = (n.Y - minY) * scaleY;
            importNodes.Add(new PlannerImportNode(
                LocalKey: n.Key,
                Title: n.Title,
                Icon: n.Icon,
                LinkTarget: new WikiLinkTarget(EntryId: n.EntryId, Title: n.Title),
                ItemId: n.ItemId,
                NpcId: n.NpcId)
            {
                OffsetX = ox,
                OffsetY = oy
            });

            offsets.Add(new Vector2(ox, oy));

            if (n.ParentKey is string pKey && validKeys.Contains(pKey) && pKey != n.Key)
                importEdges.Add(new PlannerImportEdge(n.Key, pKey, PlannerEdgeStyle.Arrow));
        }

        TrailNode? root = nodes.FirstOrDefault(n => n.ParentKey is null) ?? nodes.FirstOrDefault();
        string name = root is not null ? $"{root.Title} 路线" : WikiUi.T("探索路线","Exploration trail");
        return new ExportSubgraph(name, importNodes, importEdges, offsets);
    }

    private Rectangle GetCanvasRect()
    {
        Rectangle rect = GetDimensions().ToRectangle();
        float top = HeaderH + SubBarH + 2f;
        return new Rectangle(rect.X + 4, rect.Y + (int)top, Math.Max(40, rect.Width - 8), Math.Max(40, rect.Height - (int)top - (int)FooterH - 4));
    }

    private Vector2 WorldToScreen(Vector2 world, Rectangle canvas) =>
        new(canvas.X + (world.X + viewOffset.X) * viewZoom, canvas.Y + (world.Y + viewOffset.Y) * viewZoom);

    private Vector2 ScreenToWorld(Vector2 screen, Rectangle canvas) =>
        new((screen.X - canvas.X) / viewZoom - viewOffset.X, (screen.Y - canvas.Y) / viewZoom - viewOffset.Y);

    private Rectangle GetNodeScreenRect(TrailNode node, Rectangle canvas)
    {
        var (cw, ch, _, _) = GetCardMetrics();
        float s = Math.Clamp(node.Scale <= 0.01f ? 1f : node.Scale, 0.65f, 1.80f);
        Vector2 sc = WorldToScreen(new Vector2(node.X, node.Y), canvas);
        return new Rectangle(
            (int)Math.Round(sc.X),
            (int)Math.Round(sc.Y),
            Math.Max(20, (int)Math.Round(cw * s * viewZoom)),
            Math.Max(16, (int)Math.Round(ch * s * viewZoom)));
    }

    private Rectangle GetContextRect()
    {
        int w = 166;
        int h = contextItems.Count * 26 + 8;
        int x = (int)Math.Clamp(contextPos.X, 8, Math.Max(8, Main.screenWidth - w - 8));
        int y = (int)Math.Clamp(contextPos.Y, 8, Math.Max(8, Main.screenHeight - h - 8));
        return new Rectangle(x, y, w, h);
    }

    private void NavigateByDirection(int dx, int dy)
    {
        if (nodes.Count == 0)
            return;

        TrailNode? current = nodes.FirstOrDefault(n => n.Key == activeKey) ?? nodes[0];
        TrailNode? target = null;

        if (dy < 0 && current.ParentKey is string pk)
            target = nodes.FirstOrDefault(n => n.Key == pk);
        else if (dy > 0)
            target = nodes.Where(n => n.ParentKey == current.Key).OrderBy(n => n.X).FirstOrDefault();
        else if (dx != 0)
        {
            var siblings = nodes.Where(n => n.ParentKey == current.ParentKey).OrderBy(n => n.X).ToList();
            int idx = siblings.FindIndex(n => n.Key == current.Key);
            if (idx >= 0 && idx + dx >= 0 && idx + dx < siblings.Count)
                target = siblings[idx + dx];
        }

        // Spatial fallback if topological neighbor doesn't exist
        if (target is null)
        {
            Vector2 dir = Vector2.Normalize(new Vector2(dx, dy));
            float bestScore = float.MaxValue;
            foreach (TrailNode cand in nodes)
            {
                if (cand.Key == current.Key) continue;
                Vector2 diff = new(cand.X - current.X, cand.Y - current.Y);
                float proj = Vector2.Dot(diff, dir);
                if (proj <= 10f) continue;
                float perp = Math.Abs(diff.X * (-dir.Y) + diff.Y * dir.X);
                float score = proj + perp * 2.2f;
                if (score < bestScore)
                {
                    bestScore = score;
                    target = cand;
                }
            }
        }

        if (target is not null)
        {
            activeKey = target.Key;
            SoundEngine.PlaySound(SoundID.MenuTick);
            onJumpToEntry(new WikiLinkTarget(EntryId: target.EntryId, Title: target.Title));
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (collapsed)
        {
            prevLeftDown = Main.mouseLeft;
            prevRightDown = Main.mouseRight;
            return;
        }

        // Keyboard navigation (WASD + Arrows) & Delete key when no text input is focused
        if (!isAnyInputFocused() && nodes.Count > 0)
        {
            KeyboardState kb = Keyboard.GetState();
            bool w = kb.IsKeyDown(Keys.W) || kb.IsKeyDown(Keys.Up);
            bool s = kb.IsKeyDown(Keys.S) || kb.IsKeyDown(Keys.Down);
            bool a = kb.IsKeyDown(Keys.A) || kb.IsKeyDown(Keys.Left);
            bool d = kb.IsKeyDown(Keys.D) || kb.IsKeyDown(Keys.Right);
            bool del = kb.IsKeyDown(Keys.Delete);

            if (w && !prevW) NavigateByDirection(0, -1);
            else if (s && !prevS) NavigateByDirection(0, 1);
            else if (a && !prevA) NavigateByDirection(-1, 0);
            else if (d && !prevD) NavigateByDirection(1, 0);
            else if (del && !prevDel && activeKey is string delKey)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                RemoveNodeDisconnectChildren(delKey);
            }

            prevW = w; prevS = s; prevA = a; prevD = d; prevDel = del;
        }

        Rectangle canvas = GetCanvasRect();
        Point mouse = Main.MouseScreen.ToPoint();
        bool inCanvas = canvas.Contains(mouse);

        if (inCanvas)
        {
            int wheel = PlayerInput.ScrollWheelDeltaForUI;
            if (wheel != 0)
            {
                TrailNode? activeNode = activeKey is not null ? nodes.FirstOrDefault(n => n.Key == activeKey) : null;
                if (activeNode is not null && GetNodeScreenRect(activeNode, canvas).Contains(mouse))
                {
                    float cur = activeNode.Scale <= 0.01f ? 1f : activeNode.Scale;
                    activeNode.Scale = Math.Clamp(cur + (wheel > 0 ? 0.10f : -0.10f), 0.65f, 1.80f);
                    onStatusMessage($"已调整「{activeNode.Title}」卡片大小：{(int)Math.Round(activeNode.Scale * 100f)}%");
                }
                else
                {
                    float step = viewZoom < 0.5f ? 0.06f : 0.10f;
                    float nextZoom = Math.Clamp(viewZoom + (wheel > 0 ? step : -step), 0.20f, 1.80f);
                    Vector2 before = ScreenToWorld(Main.MouseScreen, canvas);
                    viewZoom = nextZoom;
                    Vector2 after = ScreenToWorld(Main.MouseScreen, canvas);
                    viewOffset += (after - before);
                }
            }
        }

        bool leftDown = Main.mouseLeft;
        bool rightDown = Main.mouseRight;
        bool leftPressed = leftDown && !prevLeftDown;
        bool leftReleased = !leftDown && prevLeftDown;
        bool rightPressed = rightDown && !prevRightDown;

        // Context menu clicks
        if (contextOpen)
        {
            Rectangle mr = GetContextRect();
            if (leftPressed)
            {
                if (mr.Contains(mouse))
                {
                    int idx = (mouse.Y - mr.Y - 4) / 26;
                    if (idx >= 0 && idx < contextItems.Count)
                    {
                        Action act = contextItems[idx].OnClick;
                        contextOpen = false;
                        contextItems.Clear();
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        act();
                    }
                }
                else
                {
                    contextOpen = false;
                    contextItems.Clear();
                }
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if (rightPressed && !mr.Contains(mouse))
            {
                contextOpen = false;
                contextItems.Clear();
            }
        }

        // Pending ghost free placement on canvas!
        if (pendingGhost is not null)
        {
            if (rightPressed && inCanvas)
            {
                pendingGhost = null;
                onStatusMessage(WikiUi.T("已取消自由放置。","Placement cancelled."));
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
            if (leftPressed && inCanvas)
            {
                var (cw, ch, _, _) = GetCardMetrics();
                Vector2 worldPos = ScreenToWorld(Main.MouseScreen, canvas) - new Vector2(cw * 0.5f, ch * 0.5f);
                string placedTitle = pendingGhost.Entry.Title;
                CommitPendingGhostAt(worldPos);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage($"已自由放置「{placedTitle}」（现有布局未被打乱）。");
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
        }

        // Right-click on node opens context menu (ONLY mouse delete path — zero misclickable X!)
        if (rightPressed && inCanvas)
        {
            TrailNode? hitNode = FindHitNode(canvas, mouse);
            if (hitNode is not null)
            {
                activeKey = hitNode.Key;
                contextItems.Clear();
                string capturedKey = hitNode.Key;
                string capturedEntryId = hitNode.EntryId;
                string capturedTitle = hitNode.Title;
                contextItems.Add(new ContextItem(WikiUi.T("📖 跳转查看词条","📖 Open entry"), () => onJumpToEntry(new WikiLinkTarget(EntryId: capturedEntryId, Title: capturedTitle))));
                contextItems.Add(new ContextItem(WikiUi.T("🗑 删除该节点 (Del)","🗑 Remove node (Del)"), () => RemoveNodeDisconnectChildren(capturedKey)));
                contextPos = Main.MouseScreen;
                contextOpen = true;
                SoundEngine.PlaySound(SoundID.MenuTick);
                prevLeftDown = leftDown; prevRightDown = rightDown; return;
            }
        }

        if (leftPressed && inCanvas)
        {
            TrailNode? hitNode = FindHitNode(canvas, mouse);
            if (hitNode is not null)
            {
                activeKey = hitNode.Key;
                draggingNodeKey = hitNode.Key;
                Vector2 wm = ScreenToWorld(Main.MouseScreen, canvas);
                dragNodeOffset = wm - new Vector2(hitNode.X, hitNode.Y);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onJumpToEntry(new WikiLinkTarget(EntryId: hitNode.EntryId, Title: hitNode.Title));
            }
            else
            {
                panning = true;
                panStartMouse = Main.MouseScreen;
                panStartOffset = viewOffset;
            }
        }
        else if (draggingNodeKey is not null && leftDown)
        {
            TrailNode? node = nodes.FirstOrDefault(n => n.Key == draggingNodeKey);
            if (node is not null)
            {
                Vector2 wm = ScreenToWorld(Main.MouseScreen, canvas);
                node.X = wm.X - dragNodeOffset.X;
                node.Y = wm.Y - dragNodeOffset.Y;
            }
        }
        else if (draggingNodeKey is not null && leftReleased)
        {
            draggingNodeKey = null;
        }
        else if (panning && leftDown)
        {
            viewOffset = panStartOffset + (Main.MouseScreen - panStartMouse) / viewZoom;
        }
        else if (panning && leftReleased)
        {
            panning = false;
        }

        prevLeftDown = leftDown;
        prevRightDown = rightDown;
    }

    private TrailNode? FindHitNode(Rectangle canvas, Point mouse)
    {
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            if (GetNodeScreenRect(nodes[i], canvas).Contains(mouse))
                return nodes[i];
        }
        return null;
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        Point pt = evt.MousePosition.ToPoint();
        for (int i = uiClickRegions.Count - 1; i >= 0; i--)
        {
            if (uiClickRegions[i].Rect.Contains(pt))
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                uiClickRegions[i].OnClick();
                return;
            }
        }
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        uiClickRegions.Clear();
        Rectangle rect = GetDimensions().ToRectangle();
        Texture2D px = TextureAssets.MagicPixel.Value;
        Point mouse = Main.MouseScreen.ToPoint();

        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.SidebarBg, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

        if (collapsed)
        {
            Rectangle expandBtn = new(rect.X + 3, rect.Y + 6, Math.Max(18, rect.Width - 6), 26);
            DrawSmallBtn(spriteBatch, expandBtn, "◂", expandBtn.Contains(mouse));
            uiClickRegions.Add(new ClickRegion(expandBtn, () => { collapsed = false; onLayoutChanged(); FitViewportToTree(); }, WikiUi.T("展开右侧 2D 探索树","Show the exploration tree")));

            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("树","Tree"), new Vector2(rect.X + 6, rect.Y + 44), VanillaWikiTheme.AccentGold, 0.74f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"({nodes.Count})", new Vector2(rect.X + 3, rect.Y + 66), VanillaWikiTheme.TextMuted, 0.66f);
            HandleUiTooltips(rect, mouse);
            return;
        }

        // Row 1 Header
        Rectangle header = new(rect.X + 2, rect.Y + 2, rect.Width - 4, (int)HeaderH);
        spriteBatch.Draw(px, header, VanillaWikiTheme.HeaderBg * VanillaWikiTheme.SurfaceAlpha);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.Format("2D 探索树 ({0})","Tree ({0})",nodes.Count), new Vector2(rect.X + 8, rect.Y + 8), VanillaWikiTheme.AccentGold, 0.74f);

        Rectangle relayoutBtn = new(rect.Right - 94, rect.Y + 5, 64, 22);
        DrawSmallBtn(spriteBatch, relayoutBtn, WikiUi.T("均匀重排","Arrange"), relayoutBtn.Contains(mouse), enabled: nodes.Count > 0);
        if (nodes.Count > 0)
            uiClickRegions.Add(new ClickRegion(relayoutBtn, () => RelayoutTreeUniform(fitViewport: true), WikiUi.T("按防拥挤 2D 网格算法均匀重排当前树","Space nodes evenly on the grid")));

        Rectangle foldBtn = new(rect.Right - 26, rect.Y + 5, 22, 22);
        DrawSmallBtn(spriteBatch, foldBtn, "▸", foldBtn.Contains(mouse));
        uiClickRegions.Add(new ClickRegion(foldBtn, () => { collapsed = true; onLayoutChanged(); }, WikiUi.T("折叠右侧 2D 探索树","Hide the exploration tree")));

        // Row 2 Size tier bar (框: 1 | 2 | 3) + Fit button
        Rectangle subBar = new(rect.X + 2, rect.Y + (int)HeaderH + 2, rect.Width - 4, (int)SubBarH);
        spriteBatch.Draw(px, subBar, VanillaWikiTheme.HeaderBg * 0.78f * VanillaWikiTheme.SurfaceAlpha);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("框大小:","Size"), new Vector2(subBar.X + 8, subBar.Y + 5), VanillaWikiTheme.TextMuted, 0.68f);
        for (int tier = 1; tier <= 3; tier++)
        {
            int captured = tier;
            Rectangle tRect = new(subBar.X + 60 + (tier - 1) * 26, subBar.Y + 2, 23, 21);
            bool active = sizeTier == tier;
            DrawSmallBtn(spriteBatch, tRect, tier.ToString(), tRect.Contains(mouse), enabled: true, highlighted: active);
            uiClickRegions.Add(new ClickRegion(tRect, () =>
            {
                sizeTier = captured;
                onSizeTierChanged(captured);
            }, WikiUi.Format("切换探索树节点大小：第 {0} 级","Node size {0}",tier)));
        }

        Rectangle fitBtn = new(subBar.Right - 52, subBar.Y + 2, 46, 21);
        DrawSmallBtn(spriteBatch, fitBtn, WikiUi.T("居中","Center"), fitBtn.Contains(mouse), enabled: nodes.Count > 0);
        if (nodes.Count > 0)
            uiClickRegions.Add(new ClickRegion(fitBtn, FitViewportToTree, WikiUi.T("居中显示整棵探索树","Fit the whole tree")));

        // 2D Blueprint Canvas
        Rectangle canvas = GetCanvasRect();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, canvas, new Color(22, 30, 58) * 0.96f, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

        TrailNode? hoveredNode = null;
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

        bool begun=false;
        try
        {
            spriteBatch.GraphicsDevice.ScissorRectangle = scaledScissor;
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer, null, Main.UIScaleMatrix);
            begun=true;
            DrawBlueprintGrid(spriteBatch, canvas, px);

            var byKey = nodes.ToDictionary(n => n.Key);
            var nodeRects = nodes.ToDictionary(n => n.Key, n => GetNodeScreenRect(n, canvas));

            // Orthogonal tree-trunk bus routing (zero overlapping yellow arrowheads!)
            DrawOrthogonalParentBuses(spriteBatch, px, byKey, nodeRects);

            bool lod = viewZoom < 0.42f;
            foreach (TrailNode n in nodes)
            {
                Rectangle nr = nodeRects[n.Key];
                if (!nr.Intersects(canvas))
                    continue;

                bool isActive = n.Key == activeKey;
                bool isHover = !contextOpen && canvas.Contains(mouse) && nr.Contains(mouse);
                if (isHover) hoveredNode = n;

                Color fill = isActive ? VanillaWikiTheme.CardSelected : (isHover ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardBg);
                Color border = isActive ? VanillaWikiTheme.AccentGold : (n.ParentKey is null ? new Color(118, 224, 255) : VanillaWikiTheme.WindowBorder);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, nr, fill, border, VanillaWikiTheme.WindowInnerBorder);

                bool hasIcon = n.Icon is not null && n.Icon.Kind != WikiIconKind.None;
                if (lod)
                {
                    int sz = Math.Max(14, Math.Min(nr.Width - 6, nr.Height - 4));
                    Rectangle ic = new(nr.X + (nr.Width - sz) / 2, nr.Y + (nr.Height - sz) / 2, sz, sz);
                    if (hasIcon)
                        VanillaWikiTheme.DrawNativeIcon(spriteBatch, n.Icon, ic, drawSlotFrame: false);
                }
                else
                {
                    int icSz = Math.Max(16, (int)(Math.Min(nr.Height - 10, 34 * viewZoom)));
                    Rectangle ic = new(nr.X + 5, nr.Y + (nr.Height - icSz) / 2, icSz, icSz);
                    if (hasIcon)
                        VanillaWikiTheme.DrawNativeIcon(spriteBatch, n.Icon, ic, drawSlotFrame: true, goldenSlot: n.ParentKey is null);

                    float ts = Math.Clamp(0.72f * viewZoom, 0.50f, 0.88f);
                    float tx = hasIcon ? ic.Right + 5 : nr.X + 6;
                    float availW = Math.Max(10f, nr.Right - tx - 5);
                    if (sizeTier == 1)
                    {
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(n.Title, availW, ts), new Vector2(tx, nr.Y + (nr.Height - VanillaWikiTheme.MeasureText(n.Title, ts).Y) * 0.5f + 1f), isActive ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, ts);
                    }
                    else
                    {
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(n.Title, availW, ts), new Vector2(tx, nr.Y + 6 * viewZoom), isActive ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, ts);
                        string role = n.ParentKey is null ? WikiUi.T("根节点","Root") : WikiUi.T("材料","Material");
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, role, new Vector2(tx, nr.Y + 25 * viewZoom), n.ParentKey is null ? VanillaWikiTheme.AccentGold * 0.85f : VanillaWikiTheme.TextMuted, ts * 0.84f);
                    }
                }
            }

            // Free translucent ghost preview following mouse when placing a picked child item!
            if (pendingGhost is { } ghost && canvas.Contains(mouse))
            {
                var (cw, ch, _, _) = GetCardMetrics();
                int gw = Math.Max(20, (int)Math.Round(cw * viewZoom));
                int gh = Math.Max(16, (int)Math.Round(ch * viewZoom));
                Rectangle gr = new(mouse.X - gw / 2, mouse.Y - gh / 2, gw, gh);

                if (ghost.VerifiedParentKey is string pk && nodeRects.TryGetValue(pk, out Rectangle pr))
                {
                    DrawSimpleArrow(spriteBatch, px, new Vector2(gr.Center.X, gr.Top), new Vector2(pr.Center.X, pr.Bottom), VanillaWikiTheme.AccentGold * 0.85f, 2.0f);
                }

                VanillaWikiTheme.DrawVanillaBox(spriteBatch, gr, VanillaWikiTheme.CardSelected * 0.55f, VanillaWikiTheme.AccentGold * 0.92f);
                if (ghost.Entry.PrimaryIcon is not null && ghost.Entry.PrimaryIcon.Kind != WikiIconKind.None)
                {
                    int isz = Math.Max(16, gh - 10);
                    VanillaWikiTheme.DrawNativeIcon(spriteBatch, ghost.Entry.PrimaryIcon, new Rectangle(gr.X + 5, gr.Y + (gh - isz) / 2, isz, isz), drawSlotFrame: false);
                }
                VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(ghost.Entry.Title, gw - 36, 0.70f), new Vector2(gr.X + Math.Min(34, gh), gr.Y + 8), VanillaWikiTheme.AccentGold, 0.70f);
            }

            if (nodes.Count == 0 && pendingGhost is null)
            {
                string[] hintParagraphs =
                [
                    WikiUi.T("左键点配方材料：留在当前页，半透明自由放到这里（不重排）。","Click a recipe ingredient to place it here without leaving the page or moving other nodes."),
                    WikiUi.T("WASD / 方向键移动选中并跳转，右键或 Delete 删除节点。","WASD or arrows to navigate. Right-click or Delete to remove.")
                ];
                float hy = canvas.Y + 14;
                float hw = Math.Max(100f, canvas.Width - 22f);
                foreach (string para in hintParagraphs)
                {
                    foreach (string line in AdventureLayout.Wrap(para, hw, 0.68f))
                    {
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, line, new Vector2(canvas.X + 10, hy), VanillaWikiTheme.TextMuted, 0.68f);
                        hy += 18f;
                    }
                    hy += 4f;
                }
            }
        }
        finally
        {
            if(begun)spriteBatch.End();
            spriteBatch.GraphicsDevice.ScissorRectangle = prevScissor;
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, prevRaster, null, Main.UIScaleMatrix);
        }

        // Bottom export toolbar
        int fy = rect.Bottom - (int)FooterH;
        spriteBatch.Draw(px, new Rectangle(rect.X + 2, fy, rect.Width - 4, 1), VanillaWikiTheme.DividerColor);

        bool hasNodes = nodes.Count > 0;
        Rectangle newBoardBtn = new(rect.X + 6, fy + 6, rect.Width - 12, 23);
        Rectangle pasteBtn = new(rect.X + 6, fy + 33, rect.Width - 62, 23);
        Rectangle clearBtn = new(pasteBtn.Right + 4, fy + 33, 46, 23);

        DrawSmallBtn(spriteBatch, newBoardBtn, WikiUi.T("+单开为新规划板","+ New board"), hasNodes && newBoardBtn.Contains(mouse), enabled: hasNodes);
        DrawSmallBtn(spriteBatch, pasteBtn, WikiUi.T("选位粘贴到规划板","Place on board"), hasNodes && pasteBtn.Contains(mouse), enabled: hasNodes);
        DrawSmallBtn(spriteBatch, clearBtn, WikiUi.T("清空","Clear"), hasNodes && clearBtn.Contains(mouse), enabled: hasNodes);

        if (hasNodes)
        {
            uiClickRegions.Add(new ClickRegion(newBoardBtn, () => onSaveAsNewBoard(BuildExportSubgraph()), WikiUi.T("保留完整 2D 布局单开一个新规划板","Create a board with this layout")));
            uiClickRegions.Add(new ClickRegion(pasteBtn, () => onPasteToPlanner(BuildExportSubgraph()), WikiUi.T("切换到规划板并选位粘贴整棵 2D 树","Switch to the planner and place the entire tree")));
            uiClickRegions.Add(new ClickRegion(clearBtn, ClearTrail, WikiUi.T("清空当前探索树","Clear this tree")));
        }

        // Context menu on top
        if (contextOpen && contextItems.Count > 0)
        {
            Rectangle mr = GetContextRect();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, mr, VanillaWikiTheme.HeaderBg * 0.98f, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);
            for (int i = 0; i < contextItems.Count; i++)
            {
                Rectangle ir = new(mr.X + 4, mr.Y + 4 + i * 26, mr.Width - 8, 24);
                bool hover = ir.Contains(mouse);
                if (hover) spriteBatch.Draw(px, ir, VanillaWikiTheme.CardSelected);
                VanillaWikiTheme.DrawBorderedText(spriteBatch, contextItems[i].Label, new Vector2(ir.X + 8, ir.Y + 5), hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.72f);
            }
        }
        else if (hoveredNode is not null && draggingNodeKey is null && !panning && pendingGhost is null)
        {
            WikiHover.Offer(this,hoveredNode.Icon, $"{hoveredNode.Title}\n左键选中跳转/拖拽 | 右键或 Delete 删除 | WASD 方向键切换");
        }
        else
        {
            HandleUiTooltips(rect, mouse);
        }
    }

    private void DrawOrthogonalParentBuses(SpriteBatch sb, Texture2D px, Dictionary<string, TrailNode> byKey, Dictionary<string, Rectangle> rects)
    {
        float thick = Math.Clamp(2.2f * Math.Max(0.75f, viewZoom), 1.5f, 3.0f);
        var groups = nodes
            .Where(n => n.ParentKey is string pk && byKey.ContainsKey(pk))
            .GroupBy(n => n.ParentKey!);

        foreach (var group in groups)
        {
            Rectangle parentR = rects[group.Key];
            var kids = group.ToList();
            bool allBelow = kids.All(k => rects[k.Key].Top >= parentR.Bottom + 6);

            if (allBelow)
            {
                int minTop = kids.Min(k => rects[k.Key].Top);
                int busY = parentR.Bottom + Math.Max(10, Math.Min(18, (minTop - parentR.Bottom) / 2));

                // Single clean upward stem into parent bottom center with ONE crisp golden arrowhead!
                DrawSimpleArrow(sb, px, new Vector2(parentR.Center.X, busY), new Vector2(parentR.Center.X, parentR.Bottom), VanillaWikiTheme.LinkColor, thick);

                int minX = Math.Min(parentR.Center.X, kids.Min(k => rects[k.Key].Center.X));
                int maxX = Math.Max(parentR.Center.X, kids.Max(k => rects[k.Key].Center.X));
                if (maxX > minX)
                    sb.Draw(px, new Rectangle(minX, busY - (int)(thick * 0.5f), maxX - minX + 1, Math.Max(1, (int)Math.Round(thick))), VanillaWikiTheme.LinkColor);

                foreach (TrailNode k in kids)
                {
                    Rectangle kr = rects[k.Key];
                    int cx = kr.Center.X;
                    int h = Math.Max(1, kr.Top - busY);
                    sb.Draw(px, new Rectangle(cx - (int)(thick * 0.5f), busY, Math.Max(1, (int)Math.Round(thick)), h), VanillaWikiTheme.LinkColor);
                }
            }
            else
            {
                // Fallback for manually dragged cards above/beside parent: distributed anchors along parent edge
                for (int i = 0; i < kids.Count; i++)
                {
                    Rectangle kr = rects[kids[i].Key];
                    float frac = kids.Count == 1 ? 0.5f : 0.2f + 0.6f * i / (kids.Count - 1);
                    Vector2 target = new(parentR.X + parentR.Width * frac, kr.Center.Y >= parentR.Center.Y ? parentR.Bottom : parentR.Top);
                    Vector2 start = new(kr.Center.X, kr.Center.Y >= parentR.Center.Y ? kr.Top : kr.Bottom);
                    DrawSimpleArrow(sb, px, start, target, VanillaWikiTheme.LinkColor, thick);
                }
            }
        }
    }

    private void DrawBlueprintGrid(SpriteBatch sb, Rectangle canvas, Texture2D px)
    {
        float step = Math.Max(14f, 34f * viewZoom);
        Color gridCol = new Color(110, 140, 220) * 0.12f;
        float startX = (viewOffset.X * viewZoom) % step;
        if (startX < 0) startX += step;
        for (float x = canvas.X + startX; x < canvas.Right; x += step)
            sb.Draw(px, new Rectangle((int)x, canvas.Y, 1, canvas.Height), gridCol);

        float startY = (viewOffset.Y * viewZoom) % step;
        if (startY < 0) startY += step;
        for (float y = canvas.Y + startY; y < canvas.Bottom; y += step)
            sb.Draw(px, new Rectangle(canvas.X, (int)y, canvas.Width, 1), gridCol);
    }

    private static void DrawSimpleArrow(SpriteBatch sb, Texture2D px, Vector2 start, Vector2 end, Color color, float thickness)
    {
        Vector2 diff = end - start;
        float len = diff.Length();
        if (len < 2f)
            return;
        float angle = MathF.Atan2(diff.Y, diff.X);
        sb.Draw(px, start, OnePixel, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        float headLen = Math.Min(9f, Math.Max(4f, len * 0.45f));
        sb.Draw(px, end, OnePixel, VanillaWikiTheme.AccentGold, angle + 2.65f, new Vector2(0f, 0.5f), new Vector2(headLen, thickness), SpriteEffects.None, 0f);
        sb.Draw(px, end, OnePixel, VanillaWikiTheme.AccentGold, angle - 2.65f, new Vector2(0f, 0.5f), new Vector2(headLen, thickness), SpriteEffects.None, 0f);
    }

    private void HandleUiTooltips(Rectangle bounds, Point mouse)
    {
        if (!bounds.Contains(mouse))
            return;
        for (int i = uiClickRegions.Count - 1; i >= 0; i--)
        {
            if (uiClickRegions[i].Rect.Contains(mouse) && !string.IsNullOrEmpty(uiClickRegions[i].HoverTip))
            {
                WikiHover.Offer(this,null,uiClickRegions[i].HoverTip);
                return;
            }
        }
    }

    private static void DrawSmallBtn(SpriteBatch sb, Rectangle rect, string label, bool hover, bool enabled = true, bool highlighted = false)
    {
        Color fill = !enabled ? VanillaWikiTheme.ButtonDisabled : (highlighted ? VanillaWikiTheme.CardSelected : (hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg));
        Color col = !enabled ? VanillaWikiTheme.TextMuted * 0.55f : (highlighted || hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary);
        VanillaWikiTheme.DrawVanillaBox(sb, rect, fill, (highlighted || hover) && enabled ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
        VanillaWikiTheme.DrawCenteredButtonText(sb, label, rect, col, 0.68f);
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
