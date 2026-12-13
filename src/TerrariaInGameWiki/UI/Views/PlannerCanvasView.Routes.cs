using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    private PlannerBoard? routedBoard;
    private int routedTier, previewTier;
    private string? routedDrag;
    private Vector2 routedPosition;
    private List<PlannerRoutes.Stroke> routes = [];
    private int firstSecondary;
    private List<PlannerRoutes.Stroke>? previewRoutes;
    private readonly HashSet<string> incompleteProducts = [];

    private void UpdateRoutes(PlannerBoard board)
    {
        if (ReferenceEquals(routedBoard, board) && routedTier == sizeTier && routedDrag == draggingNodeId &&
            (draggingNodeId == null || dragPreviewPos == routedPosition)) return;
        var (cw, ch, _, _) = GetCardMetrics();
        var cards = new Dictionary<string, PlannerRoutes.Card>(board.Nodes.Count);
        var pending = new HashSet<string>();
        foreach (var node in board.Nodes)
        {
            var pos = GetNodeEffectiveWorldPos(node);
            float scale = GetSafeNodeScale(node);
            cards[node.Id] = new(pos.X, pos.Y, cw * scale, ch * scale, !string.IsNullOrWhiteSpace(node.Note));
            if (node.Status != PlannerNodeStatus.Done) pending.Add(node.Id);
        }
        incompleteProducts.Clear();
        foreach (var e in board.Edges)
            if (e.Style == PlannerEdgeStyle.Arrow && pending.Contains(e.FromNodeId))
                incompleteProducts.Add(e.ToNodeId);
        routes = PlannerRoutes.Build(cards, board.Edges);
        firstSecondary = routes.FindIndex(s => s.Secondary);
        routedBoard = board;
        routedDrag = draggingNodeId;
        routedPosition = dragPreviewPos;
        routedTier = sizeTier;
    }

    private PlannerEdge? FindHitEdge(PlannerBoard board, Rectangle canvas, Point mouse)
    {
        UpdateRoutes(board);
        var world = ScreenToWorld(new(mouse.X, mouse.Y), canvas);
        return PlannerRoutes.Hit(routes, new(world.X, world.Y), 9f / viewZoom);
    }

    private void DrawBoardRoutes(SpriteBatch batch, Texture2D px, PlannerBoard board,
        Dictionary<string, PlannerNode> nodes, Rectangle canvas, Point mouse, bool allowHover, HashSet<string>? chain)
    {
        UpdateRoutes(board);
        var hover = allowHover && canvas.Contains(mouse) ? FindHitEdge(board, canvas, mouse) : null;
        for (int i = 0; i < routes.Count; i++)
        {
            // A dark outline keeps a crossing distinct from a T-junction. Paint
            // all outlines first so shared links don't cut one another in half.
            if (i == firstSecondary)
                for (int j = i; j < routes.Count; j++)
                {
                    var reference = routes[j];
                    if (!reference.Secondary) continue;
                    DrawConnection(batch, px, WorldToScreen(new(reference.A.X, reference.A.Y), canvas),
                        WorldToScreen(new(reference.B.X, reference.B.Y), canvas), new Color(22, 30, 58),
                        Math.Clamp(7f * viewZoom, 4.5f, 9f), false);
                }
            var s = routes[i];
            var edge = s.Edge;
            var product = nodes[edge.ToNodeId];
            bool hot = s.Trunk ? hover?.ToNodeId == product.Id : hover == edge;
            bool done = s.Trunk ? !incompleteProducts.Contains(product.Id) : nodes[edge.FromNodeId].Status == PlannerNodeStatus.Done;
            Color color = hot ? VanillaWikiTheme.AccentGold :
                done ? new Color(112, 232, 152) :
                product.Status == PlannerNodeStatus.InProgress ? VanillaWikiTheme.AccentGold :
                s.Secondary ? new Color(196, 166, 255) : VanillaWikiTheme.LinkColor * 0.92f;
            if (!hot && chain != null && (!chain.Contains(product.Id) || (!s.Trunk && !chain.Contains(edge.FromNodeId))))
                color *= 0.32f;
            float thickness = Math.Clamp((hot ? 3.5f : 2.4f) * Math.Max(0.75f, viewZoom), 1.6f, 4.2f);
            DrawConnection(batch, px, WorldToScreen(new(s.A.X, s.A.Y), canvas),
                WorldToScreen(new(s.B.X, s.B.Y), canvas), color, thickness, s.Arrow);
        }
    }

    private void DrawPasteRoutes(SpriteBatch batch, Texture2D px, Rectangle canvas, float x, float y)
    {
        if (pasteEdges == null || pasteNodes == null) return;
        if (previewRoutes == null || previewTier != sizeTier)
        {
            var (cw, ch, _, _) = GetCardMetrics();
            var cards = new Dictionary<string, PlannerRoutes.Card>(pasteNodes.Count);
            for (int i = 0; i < pasteNodes.Count; i++)
            {
                var n = pasteNodes[i];
                var p = pasteOffsets != null && i < pasteOffsets.Count ? pasteOffsets[i] : new Vector2(0, i * 110f);
                cards[n.LocalKey] = new(p.X, p.Y, cw, ch, !string.IsNullOrWhiteSpace(n.Note));
            }
            var edges = pasteEdges.Select((e,i) => new PlannerEdge(i.ToString(), e.FromKey, e.ToKey) { Style = e.Style }).ToList();
            previewRoutes = PlannerRoutes.Build(cards, edges);
            previewTier = sizeTier;
        }
        foreach (var s in previewRoutes)
            DrawConnection(batch, px, WorldToScreen(new(x + s.A.X, y + s.A.Y), canvas),
                WorldToScreen(new(x + s.B.X, y + s.B.Y), canvas), VanillaWikiTheme.AccentGold * 0.85f, 2.2f, s.Arrow);
    }
}
