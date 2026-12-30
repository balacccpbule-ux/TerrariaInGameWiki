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
internal sealed partial class ExplorationTrailSidebar : UIElement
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
        public bool IsProduct { get; set; }
        internal int? RouteIndex;
        internal string? GeneratedBy;
        internal TrailRecipe Branch;
        internal EntityRelationKind Kind;
        internal int Needed,Covered;
        internal int PlanCount=1;
        internal RecipeRequirement? Requirement;
        internal HashSet<string>? OtherProducts;
        public bool Manual { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Scale { get; set; } = 1f;
    }

    public sealed record ExportSubgraph(
        string DefaultBoardName,
        IReadOnlyList<PlannerImportNode> Nodes,
        IReadOnlyList<PlannerImportEdge> Edges,
        IReadOnlyList<Vector2>? RelativeOffsets=null)
    {
        // No narrow-column coordinates are persisted. Use the same left-to-right
        // forest as a recipe created directly on the planner.
        internal PlannerBoard SaveTo(IPlannerService planner) =>
            planner.CreateBoardFromSubgraph(DefaultBoardName,Nodes,Edges,verticalLayout:false);
    }

    private sealed record PendingGhost(WikiEntry Entry, string? VerifiedParentKey, bool IsProduct);
    private sealed record ContextItem(string Label, Action OnClick);

    private WikiFacade? facade;
    private readonly List<TrailNode> nodes = [];
    private string? activeKey;
    private TrailPreview? preview;
    internal WikiEntry? PreviewEntry => preview is {} card ? facade?.Repository.GetById(card.Entry.Id) : null;
    private int PreviewHeight => collapsed || preview == null ? 0 :
        Math.Clamp((int)(GetDimensions().Height * .39f), 180, 288);

    internal bool ClosePreview()
    {
        if (preview == null) return false;
        preview.Remove();
        preview = null;
        return true;
    }

    private void Preview(WikiEntry entry)
    {
        ClosePreview();
        var selected = nodes.FirstOrDefault(n=>n.EntryId==entry.Id);
        var peers = nodes.Where(n => n.ParentKey == selected?.ParentKey && n.IsProduct == selected?.IsProduct && (n.IsProduct || n.Branch.Number==selected?.Branch.Number)).ToList();
        preview = new TrailPreview(TrailPreview.DisplayEntry(entry,facade), () =>
        {
            PlaceAndFocus(entry, null, false);
            onJumpToEntry(new WikiLinkTarget(EntryId:entry.Id));
        }, () => ClosePreview(),
            peers, (id,full) =>
            {
                if (facade?.Repository.GetById(id) is not { } next) return;
                PlaceAndFocus(next,null,!full);
                if (full) onJumpToEntry(new WikiLinkTarget(EntryId:id));
            });
        Append(preview);
        LayoutPreview();
    }

    private void LayoutPreview()
    {
        if (preview == null) return;
        int height = PreviewHeight;
        if (height == 0) { preview.Remove(); return; }
        if (preview.Parent == null) Append(preview);
        if (preview.Height.Pixels != height - 5)
        {
            preview.Left.Set(4,0);
            preview.Width.Set(-8,1);
            preview.Height.Set(height-5,0);
            preview.Top.Set(-FooterH-height+1,1);
        }
        preview.Recalculate();
    }

    public override void Recalculate()
    {
        base.Recalculate();
        LayoutPreview();
    }

    private PendingGhost? pendingGhost;
    private bool collapsed;
    private int sizeTier = 2;
    private float expandedWidth = 324f;

    // Right-click menu
    private readonly List<ContextItem> contextItems = [];
    private Vector2 contextPos;
    private bool contextOpen;

    // 2D Blueprint viewport
    private Vector2 viewOffset = new(24f, 24f);
    private float viewZoom = 0.85f;
    private string? draggingNodeKey;
    private Vector2 dragNodeOffset,dragStart;
    private bool panning;
    private Vector2 panStartMouse;
    private bool panMoved;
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

    internal float? ManualWidth { get; set; }
    public float ExpandedWidth => expandedWidth;
    internal void LayoutWidth(float panel) => expandedWidth = TrailColumnLayout.Width(panel,ManualWidth);

    public int SizeTier
    {
        get => sizeTier;
        set => sizeTier = Math.Clamp(value, 1, 3);
    }

    public bool HasPendingGhost => pendingGhost is not null;
    public float DesiredWidth => collapsed ? CollapsedWidth : expandedWidth;

    private (float W, float H) GetCardMetrics()
    {
        float w = Math.Clamp((expandedWidth-90)*.65f,124f,236f);
        return sizeTier switch
        {
            1 => (w*.80f,38f),
            3 => (w*1.2f,64f),
            _ => (w,50f)
        };
    }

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

    // Tabs hand off their nodes without re-resolving online-only entries from the local index.
    // Each snapshot is consumed once, on activation. The agent still uses its validated DTO.
    internal sealed record BoardView(TrailNode[] Nodes, string? Active, Vector2 Offset, float Zoom, bool Collapsed,
        int SizeTier, float? Width, string? PreviewId, int FirstLine);

    internal BoardView CaptureBoard() => new(nodes.ToArray(), activeKey, viewOffset, viewZoom, collapsed,
        sizeTier, ManualWidth, preview?.Entry.Id, preview?.FirstLine ?? 0);

    internal void RestoreBoard(BoardView board)
    {
        CancelExpansion();
        ResetInteraction();
        ClosePreview();
        pendingGhost = null;
        InvalidateRoutes();nodes.Clear();
        nodes.AddRange(board.Nodes);
        activeKey = board.Active;
        viewOffset = board.Offset;
        viewZoom = board.Zoom;
        collapsed = board.Collapsed;
        sizeTier = board.SizeTier;
        ManualWidth = board.Width;
        if (board.PreviewId is { } id && facade?.Repository.GetById(id) is { } entry)
        {
            Preview(entry);
            preview!.FirstLine = board.FirstLine;
        }
    }

    internal AgentTrail CaptureAgentTrail(string epoch)=>new(epoch,activeKey,nodes.Select(n=>
        new AgentTrailNode(n.Key,n.EntryId,n.Title,n.ParentKey,n.X,n.Y,n.Scale){IsProduct=n.IsProduct}).ToList(),pendingGhost!=null || draggingNodeKey!=null || panning);
    internal void RestoreAgentTrail(AgentTrail value)
    {
        // The agent's navigation snapshot stores positions, not recipe slots.
        // Selecting another entry must not erase a player's quantities or routes.
        var previous=nodes.ToDictionary(n=>n.Key);
        var restored=value.Nodes.Select(n=>{
            var entry=facade?.Repository.GetById(n.EntryId)??throw new InvalidOperationException(WikiUi.T("探索词条已不可用。","This entry is no longer available."));
            var old=previous.GetValueOrDefault(n.Key);
            if(old?.EntryId!=n.EntryId)old=null;
            return new TrailNode{Key=n.Key,EntryId=n.EntryId,Title=n.Title,Icon=entry.PrimaryIcon,
                ItemId=entry.RuntimeData?.Item?.ItemId,NpcId=entry.RuntimeData?.Npc?.NpcId,
                ParentKey=n.ParentKey,Manual=old?.Manual??false,IsProduct=n.IsProduct,X=n.X,Y=n.Y,Scale=n.Scale,
                RouteIndex=old?.RouteIndex,GeneratedBy=old?.GeneratedBy,Needed=old?.Needed??0,Covered=old?.Covered??0,
                OtherProducts=old?.OtherProducts==null?null:new(old.OtherProducts)};
        }).ToArray();
        var byKey=restored.ToDictionary(n=>n.Key);
        // Keep exact positions for agent undo. Only rebuild derived recipe data.
        var tree=PlannerLayout.Hierarchy(restored.Select(n=>n.Key).ToArray(),
            restored.Where(n=>n.ParentKey!=null).Select(n=>(n.Key,n.ParentKey!)));
        foreach(int i in tree.Order)
        {
            var n=restored[i];
            n.OtherProducts?.RemoveWhere(k=>!byKey.ContainsKey(k));
            if(n.ParentKey is {} pk && byKey.TryGetValue(pk,out var parent) && facade!=null)
            {
                var product=n.IsProduct?n:parent;
                var input=n.IsProduct?parent:n;
                if(facade.Repository.GetById(product.EntryId) is {} result && facade.Repository.GetById(input.EntryId) is {} material)
                {
                    n.Kind=facade.Relations.EvaluateDirectDependency(result,material).Kind;
                    n.Branch=TrailRecipe.Match(result.RuntimeData?.Item,material.RuntimeData,product.RouteIndex,n.Kind);
                }
            }
            UpdatePlanCount(n,byKey);
        }
        CancelExpansion();InvalidateRoutes();ClosePreview();nodes.Clear();nodes.AddRange(restored);activeKey=value.ActiveKey;pendingGhost=null;contextOpen=false;draggingNodeKey=null;
    }

    public void CancelPendingGhost() => pendingGhost = null;

    // ParentKey describes the browsing tree. An item opened from Used In consumes
    // its parent, so its recipe arrow points in the opposite direction.
    private (string? Parent,bool Product) ResolveLinkDirection(WikiEntry child, string? preferredKey)
    {
        if (facade is null || nodes.Count == 0) return (null,false);
        if (preferredKey != null && nodes.FirstOrDefault(n=>n.Key==preferredKey) is {} source &&
            facade.Repository.GetById(source.EntryId) is {} parent)
        {
            if (facade.Relations.EvaluateDirectDependency(parent,child).Kind != EntityRelationKind.None)
                return (preferredKey,false);
            if (facade.Relations.EvaluateDirectDependency(child,parent).Kind
                is EntityRelationKind.DirectIngredient or EntityRelationKind.ShimmerInput or EntityRelationKind.CraftingStation)
                return (preferredKey,true);
        }
        var existing = new List<(string Key, WikiEntry Entry)>(nodes.Count);
        foreach (TrailNode n in nodes)
        {
            if (facade.Repository.GetById(n.EntryId) is { } e)
                existing.Add((n.Key, e));
        }
        return (facade.Relations.ResolveAutoParentKey(child, existing, preferredKey),false);
    }

    /// <summary>
    /// Called when the user navigates to an entry in the Wiki view.
    /// Automatic cards form an outline. Dragged cards keep their coordinates.
    /// </summary>
    public void RecordVisit(WikiEntry entry, bool isFromLinkOrRecipe)
    {
        ClosePreview();
        TrailNode? existing = nodes.FirstOrDefault(n => string.Equals(n.EntryId, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            if(isFromLinkOrRecipe && existing.Key!=activeKey)
                Connect(existing,activeKey);
            existing.GeneratedBy=null;
            activeKey=existing.Key;
            if(isFromLinkOrRecipe)ArrangeColumn();
            RevealIfNeeded(existing);
            return;
        }
        var added=CreateTrailNode(entry,null,0,0);
        nodes.Add(added);
        Connect(added,isFromLinkOrRecipe?activeKey:null);
        activeKey = added.Key;
        ArrangeColumn();
        RevealIfNeeded(added);
    }

    private void RevealIfNeeded(TrailNode node)
    {
        if (collapsed) return;
        var canvas = GetCanvasRect();
        var r = GetNodeScreenRect(node,canvas);
        if (nodes.Count == 1 || r.Left < canvas.Left || r.Right > canvas.Right)
            viewOffset.X += (canvas.Center.X - r.Center.X) / viewZoom;
        if (r.Bottom > canvas.Bottom || r.Top < canvas.Top)
            viewOffset.Y += (canvas.Center.Y - r.Center.Y) / viewZoom;
    }

    internal void ResetInteraction()
    {
        contextOpen = panning = false;
        draggingNodeKey = null;
        prevLeftDown = Main.mouseLeft;
        prevRightDown = Main.mouseRight;
    }

    // Anchor every pick to the open article, even when comparing several siblings.
    public void PlaceAndFocus(WikiEntry child, WikiEntry? page, bool showPreview = true)
    {
        ResetInteraction();
        if (pendingGhost is { } old)
            CommitPendingGhostAt(null);
        if (page != null) RecordVisit(page, false);
        RecordVisit(child, page != null);
        if (showPreview) Preview(child);
        TrailNode node = nodes.First(n => n.Key == activeKey);
        var (w, h) = GetCardMetrics();
        float scale = Math.Clamp(node.Scale <= .01f ? 1f : node.Scale, .65f, 1.8f);
        var canvas = GetCanvasRect();
        float fit = Math.Min((canvas.Width - 18f) / (w * scale), (canvas.Height - 18f) / (h * scale));
        viewZoom = Math.Clamp(Math.Min(Math.Max(1.20f, viewZoom), fit), PlannerCanvasView.MinZoom, PlannerCanvasView.MaxZoom);
        viewOffset = new Vector2(canvas.Width * .5f / viewZoom - node.X - w * scale * .5f,
                                 canvas.Height * .5f / viewZoom - node.Y - h * scale * .5f);
        onStatusMessage(WikiUi.Format("已定位「{0}」 · 点击节点查看词条，拖动可调整位置。",
            "Focused {0}. Click a node to open its entry or drag to move it.", child.Title));
    }

    /// <summary>
    /// Shift-click retains manual positioning for players arranging their own tree.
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
                pageNode = CreateTrailNode(currentPageEntry, null, 0, 0);
                nodes.Add(pageNode);
                Connect(pageNode,null);
                ArrangeColumn();
            }
            activeKey = pageNode.Key;
            preferredKey = pageNode.Key;
        }

        // If user clicked a second ingredient consecutively without dropping the previous ghost, drop previous cleanly first
        if (pendingGhost is { } prev)
        {
            CommitPendingGhostAt(null);
        }

        // If already on tree, highlight it instead of duplicating
        TrailNode? dup = nodes.FirstOrDefault(n => string.Equals(n.EntryId, childEntry.Id, StringComparison.OrdinalIgnoreCase));
        if (dup is not null)
        {
            PlaceAndFocus(childEntry, currentPageEntry);
            return;
        }

        var (verifiedParent,product) = ResolveLinkDirection(childEntry, preferredKey);
        if (collapsed)
        {
            collapsed = false;
            onLayoutChanged();
        }

        pendingGhost = new PendingGhost(childEntry, verifiedParent,product);
        onStatusMessage(verifiedParent is not null
            ? $"移动鼠标到右侧 2D 探索树左键自由放置「{childEntry.Title}」（继续点下一个材料将自动落位，不打乱已有布局）。"
            : $"「{childEntry.Title}」无直接前置父节点，可自由放置为独立节点（右键取消）。");
    }

    private void CommitPendingGhostAt(Vector2? worldPos)
    {
        if (pendingGhost is not { } ghost)
            return;
        pendingGhost = null;

        if (nodes.Any(n => string.Equals(n.EntryId, ghost.Entry.Id, StringComparison.OrdinalIgnoreCase)))
            return;

        // Place strictly at chosen position WITHOUT triggering auto-relayout!
        TrailNode added = CreateTrailNode(ghost.Entry, ghost.VerifiedParentKey, worldPos?.X ?? 0, worldPos?.Y ?? 0);
        added.Manual = worldPos.HasValue;
        added.IsProduct = ghost.IsProduct;
        nodes.Add(added);
        Connect(added, ghost.VerifiedParentKey);
        if(added.Manual)ReserveRow(added);
        ArrangeColumn();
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

    private void ArrangeColumn()
    {
        InvalidateRoutes();
        OrientChains();
        var height = GetCardMetrics().H;
        var last=new Dictionary<string,int>();
        var cards=new List<TrailColumnLayout.Card>(nodes.Count);
        var parents=nodes.Where(n=>n.ParentKey!=null).Select(n=>n.ParentKey!).ToHashSet();
        // Show the direct ingredients together before descending into subrecipes.
        foreach(var node in nodes.OrderBy(n=>n.ParentKey==null?0:1).ThenBy(n=>n.IsProduct?int.MaxValue:n.Branch.Number)
            .ThenBy(n=>n.Branch.Station).ThenBy(n=>parents.Contains(n.Key)))
        {
            float gap=0;
            if(node.ParentKey is {} p && node.Branch.Multiple && !node.IsProduct)
            {
                if(last.TryGetValue(p,out int prev) && prev!=node.Branch.Number)gap=14;
                last[p]=node.Branch.Number;
            }
            cards.Add(new(node.Key,node.ParentKey,height*node.Scale,node.Manual?node.Y:null,gap));
        }
        var positions = TrailColumnLayout.Arrange(cards,out var productFirst);
        var byKey=nodes.ToDictionary(n=>n.Key);
        foreach(int index in productFirst)
        {
            var node=byKey[cards[index].Key];
            if (positions.TryGetValue(node.Key,out var pos)) (node.X,node.Y) = (pos.X,pos.Y);
            UpdatePlanCount(node,byKey);
        }
    }

    private void UpdatePlanCount(TrailNode node,IReadOnlyDictionary<string,TrailNode> byKey)
    {
        node.PlanCount=Math.Max(1,node.Needed>0?node.Needed:node.IsProduct?node.Branch.Yield:node.Branch.Count);
        node.Requirement=null;
        if(!node.IsProduct && node.Kind==EntityRelationKind.DirectIngredient && node.ItemId is int id &&
            node.ParentKey is {} pk && byKey.TryGetValue(pk,out var product) && node.OtherProducts is not {Count:>0})
            (node.PlanCount,node.Requirement)=node.Branch.PlanSlot(
                facade?.Repository.GetById(product.EntryId),product.PlanCount,id,node.Needed);
    }

    public void ClearTrail()
    {
        CancelExpansion();
        InvalidateRoutes();
        ClosePreview();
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
        ClosePreview();
        string title = nodes[idx].Title;
        CancelExpansion();
        nodes.RemoveAt(idx);
        // STRICT RULE: disconnect direct children as independent roots — NEVER reparent grandchildren onto grandparent!
        foreach (TrailNode n in nodes)
        {
            n.OtherProducts?.Remove(key);
            if (n.ParentKey == key) { n.ParentKey = null; n.IsProduct = false; n.Branch=default; n.Kind=default; }
        }
        if (activeKey == key)
            activeKey = nodes.Count > 0 ? nodes[^1].Key : null;
        ArrangeColumn();
        onStatusMessage($"已从探索树移除「{title}」（其子节点已安全断开，不会越级错连）。");
    }

    // An explicit rearrange also opts previously dragged cards back into the column.
    public void RelayoutTreeUniform(bool fitViewport)
    {
        if (nodes.Count == 0) return;
        foreach (var node in nodes) node.Manual = false;
        ArrangeColumn();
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

        var (cw, ch) = GetCardMetrics();
        float minX = nodes.Min(n => n.X)-20;
        float minY = nodes.Min(n => n.Y);
        float maxX = nodes.Max(n => n.X + cw*n.Scale);
        float maxY = nodes.Max(n => n.Y + ch*n.Scale);

        float contentW = Math.Max(cw + 30f, maxX - minX + 40f);
        float contentH = Math.Max(ch + 30f, maxY - minY + 40f);
        viewZoom = Math.Clamp(Math.Min(canvas.Width / contentW, canvas.Height / contentH), PlannerCanvasView.MinZoom, 1.0f);

        float cx = (minX + maxX) * 0.5f;
        float cy = (minY + maxY) * 0.5f;
        viewOffset = new Vector2(canvas.Width * 0.5f / viewZoom - cx, canvas.Height * 0.5f / viewZoom - cy);
    }

    internal ExportSubgraph BuildExportSubgraph() => ExportNodes(nodes);
    internal ExportSubgraph ExportSnapshot(BoardView? board) => ExportNodes(board?.Nodes??[]);

    // Give rendering, preview, paste and both save actions a single directed
    // edge list. Primary links win over duplicate shared-material references.
    private static IEnumerable<TrailWires.Link> Connections(IReadOnlyList<TrailNode> source)
    {
        var keys=source.Select(n=>n.Key).ToHashSet();
        var seen=new HashSet<(string,string)>();
        foreach(var n in source)
        {
            if(n.ParentKey is not {} parent || !keys.Contains(parent) || n.Key==parent)continue;
            var link=new TrailWires.Link(parent,n.Key,!n.IsProduct && n.Branch.Multiple?n.Branch.Number:0,n.IsProduct,Kind:n.Kind);
            if(seen.Add((link.Input,link.Result)))yield return link;
        }
        foreach(var n in source)
            if(n.OtherProducts!=null)
                foreach(var product in n.OtherProducts)
                    if(n.Key!=product && keys.Contains(product) && seen.Add((n.Key,product)))
                        yield return new(product,n.Key,0,false,true,EntityRelationKind.DirectIngredient);
    }

    private ExportSubgraph ExportNodes(IReadOnlyList<TrailNode> source)
    {
        var importNodes = new List<PlannerImportNode>(source.Count);
        var importEdges = Connections(source).Select(l=>l.ToPlannerEdge()).ToArray();
        foreach (TrailNode n in source)
        {
            var runtime=facade?.Repository.GetById(n.EntryId)?.RuntimeData;
            importNodes.Add(new PlannerImportNode(
                LocalKey: n.Key,
                Title: n.Title,
                Icon: n.Icon,
                LinkTarget: new WikiLinkTarget(EntryId:n.EntryId,Title:n.Title,TileId:n.Branch.Station?runtime?.Tile?.TileId:null),
                ItemId: n.ItemId,
                NpcId: n.NpcId,
                Count:n.PlanCount)
            {
                MaterialRequirement=n.Requirement,
                SelectedRecipe = n.RouteIndex is {} route && runtime?.Item?.CraftedFrom.Find(r=>r.Index==route) is {} chosen ? RecipeRoute.Key(chosen) : null
            });
        }

        TrailNode? root = source.FirstOrDefault(n => n.ParentKey is null) ?? source.FirstOrDefault();
        string name = root is not null ? WikiUi.Format("{0} 路线","{0} route",root.Title) : WikiUi.T("探索路线","Exploration trail");
        return new ExportSubgraph(name, importNodes, importEdges);
    }

    private Rectangle GetCanvasRect()
    {
        Rectangle rect = GetDimensions().ToRectangle();
        float top = HeaderH + SubBarH + 2f;
        return new Rectangle(rect.X + 4, rect.Y + (int)top, Math.Max(40, rect.Width - 8), Math.Max(40, rect.Height - (int)top - (int)FooterH - PreviewHeight - 4));
    }

    private Vector2 WorldToScreen(Vector2 world, Rectangle canvas) =>
        new(canvas.X + (world.X + viewOffset.X) * viewZoom, canvas.Y + (world.Y + viewOffset.Y) * viewZoom);

    private Vector2 ScreenToWorld(Vector2 screen, Rectangle canvas) =>
        new((screen.X - canvas.X) / viewZoom - viewOffset.X, (screen.Y - canvas.Y) / viewZoom - viewOffset.Y);

    private Rectangle GetNodeScreenRect(TrailNode node, Rectangle canvas)
    {
        var (cw, ch) = GetCardMetrics();
        float s = Math.Clamp(node.Scale <= 0.01f ? 1f : node.Scale, 0.65f, 1.80f);
        Vector2 sc = WorldToScreen(new Vector2(node.X, node.Y), canvas);
        return new Rectangle(
            (int)Math.Round(sc.X),
            (int)Math.Round(sc.Y),
            Math.Max(1, (int)Math.Round(cw * s * viewZoom)),
            Math.Max(1, (int)Math.Round(ch * s * viewZoom)));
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

        if (dy != 0)
        {
            var column = nodes.OrderBy(n=>n.Y).ThenBy(n=>n.X).ToList();
            int index = column.IndexOf(current) + dy;
            if (index >= 0 && index < column.Count) target = column[index];
        }
        else if (dx < 0 && current.ParentKey != null)
            target = nodes.FirstOrDefault(n=>n.Key == current.ParentKey);
        else if (dx > 0)
            target = nodes.Where(n=>n.ParentKey == current.Key).OrderBy(n=>n.Y).FirstOrDefault();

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
            RevealIfNeeded(target);
            SoundEngine.PlaySound(SoundID.MenuTick);
            onJumpToEntry(new WikiLinkTarget(EntryId: target.EntryId, Title: target.Title));
        }
    }

    private void Wheel(int wheel, Vector2 cursor)
    {
        var canvas=GetCanvasRect();
        float step=viewZoom<.22f?Math.Min(.06f,viewZoom*.38f):viewZoom<.5f?.06f:.12f;
        Vector2 before=ScreenToWorld(cursor,canvas);
        viewZoom=Math.Clamp(viewZoom+Math.Sign(wheel)*step,PlannerCanvasView.MinZoom,PlannerCanvasView.MaxZoom);
        viewOffset+=ScreenToWorld(cursor,canvas)-before;
    }

    private void ClearSelection()
    {
        activeKey = null;
        ClosePreview();
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        FinishExpansion();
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

        if (inCanvas && !contextOpen && PlayerInput.ScrollWheelDeltaForUI is int wheel && wheel!=0)
            Wheel(wheel,Main.MouseScreen);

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
                    if (inCanvas && FindHitNode(canvas,mouse) == null) ClearSelection();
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
                var (cw, ch) = GetCardMetrics();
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
                if(facade?.Repository.GetById(hitNode.EntryId)?.RuntimeData?.Item?.CraftedFrom.Count>0)
                    contextItems.Add(new ContextItem(WikiUi.T("智能列树","Smart tree"),ExpandActive));
                contextItems.Add(new ContextItem(WikiUi.T("删除节点 (Del)","Delete node (Del)"), () => RemoveNodeDisconnectChildren(capturedKey)));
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
                hitNode.GeneratedBy=null;
                Vector2 wm = ScreenToWorld(Main.MouseScreen, canvas);
                dragStart=Main.MouseScreen;
                dragNodeOffset = wm - new Vector2(hitNode.X, hitNode.Y);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onJumpToEntry(new WikiLinkTarget(EntryId: hitNode.EntryId, Title: hitNode.Title));
            }
            else
            {
                panning = true;
                panMoved = false;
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
                if (Vector2.DistanceSquared(Main.MouseScreen,dragStart)<16f)return;
                node.Manual = true;
                node.X = wm.X - dragNodeOffset.X;
                node.Y = wm.Y - dragNodeOffset.Y;
            }
        }
        else if (draggingNodeKey is not null && leftReleased)
        {
            if(nodes.Find(n=>n.Key==draggingNodeKey) is {Manual:true} moved)
            {
                ReserveRow(moved);
                ArrangeColumn();
            }
            draggingNodeKey = null;
        }
        else if (panning && (leftDown || leftReleased))
        {
            Vector2 delta = Main.MouseScreen - panStartMouse;
            panMoved |= delta.LengthSquared() >= 16f;
            if (panMoved) viewOffset = panStartOffset + delta / viewZoom;
            if (leftReleased)
            {
                panning = false;
                if (!panMoved && inCanvas && FindHitNode(canvas,mouse) == null) ClearSelection();
            }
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
            uiClickRegions.Add(new ClickRegion(expandBtn, () => { collapsed = false; onLayoutChanged(); FitViewportToTree(); }, WikiUi.T("展开临时规划板，快速切换词条","Show the temporary board to compare items")));

            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("树","Tree"), new Vector2(rect.X + 6, rect.Y + 44), VanillaWikiTheme.AccentGold, 0.74f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"({nodes.Count})", new Vector2(rect.X + 3, rect.Y + 66), VanillaWikiTheme.TextMuted, 0.66f);
            HandleUiTooltips(rect, mouse);
            return;
        }

        // Row 1 Header
        Rectangle header = new(rect.X + 2, rect.Y + 2, rect.Width - 4, (int)HeaderH);
        spriteBatch.Draw(px, header, VanillaWikiTheme.HeaderBg * VanillaWikiTheme.SurfaceAlpha);
        string boardTitle = WikiUi.Format("临时规划板 ({0})","Temp. board ({0})",nodes.Count);
        if (VanillaWikiTheme.MeasureText(boardTitle,.74f).X > rect.Width-104)
            boardTitle = WikiUi.Format("临时板 ({0})","Board ({0})",nodes.Count);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, boardTitle, new Vector2(rect.X + 8, rect.Y + 8), VanillaWikiTheme.AccentGold, 0.74f);

        Rectangle relayoutBtn = new(rect.Right - 94, rect.Y + 5, 64, 22);
        DrawSmallBtn(spriteBatch, relayoutBtn, WikiUi.T("纵向重排","Stack"), relayoutBtn.Contains(mouse), enabled: nodes.Count > 0);
        if (nodes.Count > 0)
            uiClickRegions.Add(new ClickRegion(relayoutBtn, () => RelayoutTreeUniform(fitViewport: true), WikiUi.T("按分支从上到下重排，重置手动位置","Stack by branch and reset manual positions")));

        Rectangle foldBtn = new(rect.Right - 26, rect.Y + 5, 22, 22);
        DrawSmallBtn(spriteBatch, foldBtn, "▸", foldBtn.Contains(mouse));
        uiClickRegions.Add(new ClickRegion(foldBtn, () => { collapsed = true; onLayoutChanged(); }, WikiUi.T("折叠右侧 2D 探索树","Hide the exploration tree")));

        // Row 2 Size tier bar (框: 1 | 2 | 3) + Fit button
        Rectangle subBar = new(rect.X + 2, rect.Y + (int)HeaderH + 2, rect.Width - 4, (int)SubBarH);
        spriteBatch.Draw(px, subBar, VanillaWikiTheme.HeaderBg * 0.78f * VanillaWikiTheme.SurfaceAlpha);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("框大小:","Size"), new Vector2(subBar.X + 8, subBar.Y + 5), VanillaWikiTheme.TextMuted, 0.68f);
        int room=subBar.Width-200;
        if(room>=61)
        {
            Rectangle smart=new(subBar.Right-56-Math.Min(room,76),subBar.Y+2,Math.Min(room,76),21);
            bool enabled=activeKey!=null || expanding!=null;
            DrawSmallBtn(spriteBatch,smart,expanding==null?WikiUi.T("智能列树","Smart"):WikiUi.T("取消","Cancel"),smart.Contains(mouse),enabled);
            if(enabled)uiClickRegions.Add(new(smart,ExpandActive,expanding!=null ? WikiUi.T("取消列树","Cancel expansion") : WikiUi.T("按所选配方展开，备齐的分支自动收起","Expand the selected recipe. Fold stocked branches.")));
        }
        if (subBar.Width >= 362)
        {
            string hint = WikiUi.T("滚轮缩放","Zoom: wheel");
            VanillaWikiTheme.DrawBorderedText(spriteBatch,hint,new(subBar.X+143,subBar.Y+5),VanillaWikiTheme.TextSecondary,.65f);
        }
        for (int tier = 1; tier <= 3; tier++)
        {
            int captured = tier;
            Rectangle tRect = new(subBar.X + 60 + (tier - 1) * 26, subBar.Y + 2, 23, 21);
            bool active = sizeTier == tier;
            DrawSmallBtn(spriteBatch, tRect, tier.ToString(), tRect.Contains(mouse), enabled: true, highlighted: active);
            uiClickRegions.Add(new ClickRegion(tRect, () =>
            {
                sizeTier = captured;
                ArrangeColumn();
                FitViewportToTree();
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

            DrawOrthogonalParentBuses(spriteBatch,px,canvas);

            bool dense = viewZoom < 0.42f;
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
                if(nr.Height<8 || nr.Width<8)
                {
                    spriteBatch.Draw(px,nr,isActive ? VanillaWikiTheme.AccentGold : border);
                    continue;
                }
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, nr, fill, border, VanillaWikiTheme.WindowInnerBorder);

                bool hasIcon = n.Icon is not null && n.Icon.Kind != WikiIconKind.None;
                if (dense || nr.Height<25)
                {
                    int sz = Math.Max(1, Math.Min(nr.Width - 6, nr.Height - 4));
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
                    if (sizeTier == 1 || nr.Height<34)
                    {
                        string amount=n.PlanCount>1 ? " ×"+n.PlanCount : "";
                        float nameWidth=availW-VanillaWikiTheme.MeasureText(amount,ts).X;
                        string label=nameWidth>=18 ? Truncate(n.Title,nameWidth,ts)+amount : Truncate(n.Title,availW,ts);
                        VanillaWikiTheme.DrawBorderedText(spriteBatch,label,new Vector2(tx,nr.Y+(nr.Height-VanillaWikiTheme.MeasureText(label,ts).Y)*.5f+1f),isActive?VanillaWikiTheme.AccentGold:VanillaWikiTheme.TextPrimary,ts);
                    }
                    else
                    {
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(n.Title, availW, ts), new Vector2(tx, nr.Y + 6 * viewZoom), isActive ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, ts);
                        string role = Role(n);
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(role,availW,ts*.84f), new Vector2(tx, nr.Y + 25 * viewZoom), n.ParentKey is null ? VanillaWikiTheme.AccentGold * 0.85f : n.Branch.Multiple ? BranchTint(n.Branch.Number) : VanillaWikiTheme.TextMuted, ts * 0.84f);
                    }
                }
            }

            // Free translucent ghost preview following mouse when placing a picked child item!
            if (pendingGhost is { } ghost && canvas.Contains(mouse))
            {
                var (cw, ch) = GetCardMetrics();
                int gw = Math.Max(20, (int)Math.Round(cw * viewZoom));
                int gh = Math.Max(16, (int)Math.Round(ch * viewZoom));
                Rectangle gr = new(mouse.X - gw / 2, mouse.Y - gh / 2, gw, gh);

                if (ghost.VerifiedParentKey is string pk && nodeRects.TryGetValue(pk, out Rectangle pr))
                {
                    var start = new Vector2(gr.Center.X,gr.Top);
                    var end = new Vector2(pr.Center.X,pr.Bottom);
                    if (ghost.IsProduct) (start,end) = (end,start);
                    DrawSimpleArrow(spriteBatch,px,start,end,VanillaWikiTheme.AccentGold*.85f,2f);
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
                    WikiUi.T("左键加入，右键加入并查看。","Click to add. Right-click to add and open."),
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
            uiClickRegions.Add(new ClickRegion(newBoardBtn, () => onSaveAsNewBoard(BuildExportSubgraph()), WikiUi.T("新建规划板，按合成层级自动排版","Create a board arranged by crafting steps")));
            uiClickRegions.Add(new ClickRegion(pasteBtn, () => onPasteToPlanner(BuildExportSubgraph()), WikiUi.T("在规划板上预览并放置这棵树","Preview and place this tree on the planner")));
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
            WikiHover.Offer(this,hoveredNode.Icon, hoveredNode.Title+"\n"+WikiUi.T("左键查看或拖动 · 右键打开菜单 · 方向键切换","Click to open or drag to move · Right-click for options · Arrows to switch"));
        }
        else
        {
            HandleUiTooltips(rect, mouse);
        }
    }

    private readonly Dictionary<string,Rectangle> nodeRects=[];
    private Dictionary<string,TrailWires.Box> routedBoxes=[];
    private TrailWires.Path[]? routes;
    private void InvalidateRoutes(){routes=null;nodeRects.Clear();routedBoxes.Clear();}

    private TrailWires.Path[] RouteCards(int inset)
    {
        routedBoxes=nodeRects.ToDictionary(k=>k.Key,k=>new TrailWires.Box(k.Value.Left,k.Value.Top,k.Value.Right,k.Value.Bottom));
        return TrailWires.Route(routedBoxes,Connections(nodes),inset).ToArray();
    }

    private void DrawOrthogonalParentBuses(SpriteBatch sb,Texture2D px,Rectangle canvas)
    {
        foreach(var node in nodes)
        {
            var r=GetNodeScreenRect(node,canvas);
            if(!nodeRects.TryGetValue(node.Key,out var last) || r!=last)
            {
                nodeRects[node.Key]=r;
                routes=null;
            }
        }
        int width=viewZoom>=1.25f?3:viewZoom>=.6f?2:1;
        var wires=routes??=RouteCards(Math.Max(3,(int)(12*viewZoom)));
        var boxes=routedBoxes;
        foreach(var wire in wires)
        {
            if(wire.Bottom<canvas.Top || wire.Top>canvas.Bottom)continue;
            Color color=wire.Secondary?new Color(180,156,242):BranchTint(wire.Branch);
            if(wire.Links.Any(l=>l.Child==activeKey || l.Parent==activeKey))color=Color.Lerp(color,Color.White,.22f);
            int x=wire.X;
            sb.Draw(px,new Rectangle(x-width/2,wire.Top,width,wire.Bottom-wire.Top+1),color);
            void Tap(string id,bool arrow,bool parent=false)
            {
                var box=boxes[id];
                int side=wire.Right?box.Right:box.Left;
                int y=parent?wire.Port:TrailWires.ChildPort(box);
                if(arrow)DrawSimpleArrow(sb,px,new(x,y),new(side,y),color,width);
                else sb.Draw(px,new Rectangle(Math.Min(x,side),y-width/2,Math.Abs(x-side)+1,width),color);
            }
            Tap(wire.Links[0].Parent,!wire.Links[0].Product,true);
            foreach(var line in wire.Links)Tap(line.Child,line.Product);
        }
    }

    private static Color BranchTint(int index)=>(index%4) switch
    {
        2=>new(195,164,255),3=>new(125,233,178),0 when index>0=>new(255,188,123),
        _=>VanillaWikiTheme.LinkColor
    };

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
