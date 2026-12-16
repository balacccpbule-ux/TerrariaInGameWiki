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
    private Dictionary<string,PlannerRoutes.Card> routeCards=[];
    private List<PlannerRoutes.Stroke> trace=[];
    private PlannerBranches? focus;
    private static readonly Color MaterialColor=new(84,235,255);
    private static readonly Color ProductColor=new(255,187,76);

    private PlannerBranches? FocusAt(PlannerBoard board,PlannerNode? node)
    {
        if(node==null || board.Edges.Count==0)return null;
        UpdateRoutes(board);
        if(focus?.Center!=node.Id)
        {
            focus=new PlannerBranches(board,node.Id);
            trace=PlannerRoutes.Trace(routeCards,board.Edges,routes,focus.Edges);
        }
        return focus.Edges.Count==0?null:focus;
    }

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
        routeCards=cards;
        focus=null;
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
        Dictionary<string, PlannerNode> nodes, Rectangle canvas, Point mouse, bool allowHover, PlannerBranches? chain)
    {
        UpdateRoutes(board);
        var hover = chain==null && allowHover && canvas.Contains(mouse) ? FindHitEdge(board, canvas, mouse) : null;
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
            if(chain!=null)color*=0.21f;
            float thickness = Math.Clamp((hot ? 3.5f : 2.4f) * Math.Max(0.75f, viewZoom), 1.6f, 4.2f);
            DrawConnection(batch, px, WorldToScreen(new(s.A.X, s.A.Y), canvas),
                WorldToScreen(new(s.B.X, s.B.Y), canvas), color, thickness, s.Arrow);
        }
        if(chain==null)return;
        // Draw the precise path last so dimmed wires never obscure it at crossings.
        float width=Math.Clamp(4f*viewZoom,2.8f,5.5f);
        for(int pass=0;pass<2;pass++)
            foreach(var line in trace)
            {
                bool upstream=line.Edge.ToNodeId==chain.Center || chain.Materials.Contains(line.Edge.ToNodeId);
                Color tint=upstream?MaterialColor:ProductColor;
                DrawConnection(batch,px,WorldToScreen(new(line.A.X,line.A.Y),canvas),
                    WorldToScreen(new(line.B.X,line.B.Y),canvas),pass==0?tint*0.19f:tint,
                    pass==0?width+4:width,line.Arrow && pass==1);
            }
    }

    private void DrawBranchLegend(SpriteBatch sb,PlannerBranches? chain)
    {
        if(chain==null && !missingOnly)return;
        var start=aiPlanBtn.Parent==null?missingBtn:aiPlanBtn;
        Rectangle left=start.GetDimensions().ToRectangle(),right=zoomOutBtn.GetDimensions().ToRectangle();
        int x=left.Right+14;
        if(chain==null)
        {
            if(right.X-x<155)return;
            int hidden=foldedBoard!.Nodes.Count-cachedBoard!.Nodes.Count;
            VanillaWikiTheme.DrawBorderedText(sb,WikiL10n.T($"已隐藏 {hidden} 个节点",$"{hidden} nodes hidden"),new Vector2(x,left.Y+6),VanillaWikiTheme.TextSecondary,0.75f);
            return;
        }
        if(right.X-x<235)return;
        string a=WikiL10n.T($"原料 {chain.Materials.Count}",$"Inputs {chain.Materials.Count}");
        string b=WikiL10n.T($"产物 {chain.Products.Count}",$"Products {chain.Products.Count}");
        VanillaWikiTheme.DrawBorderedText(sb,a,new Vector2(x,left.Y+6),MaterialColor,0.75f);
        VanillaWikiTheme.DrawBorderedText(sb,b,new Vector2(x+106,left.Y+6),ProductColor,0.75f);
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
