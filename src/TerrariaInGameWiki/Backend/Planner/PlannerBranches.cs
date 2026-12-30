namespace TerrariaInGameWiki;

// A view over the current (already folded) board. Nothing here edits a saved node.
internal sealed class PlannerBranches
{
    internal string Center { get; }
    internal HashSet<string> Materials { get; } = [];
    internal HashSet<string> Products { get; } = [];
    internal HashSet<string> Edges { get; } = [];
    internal bool Contains(string id) => id == Center || Materials.Contains(id) || Products.Contains(id);

    internal PlannerBranches(PlannerBoard board, string center)
    {
        Center = center;
        var arrows = board.Edges.Where(e => e.Style == PlannerEdgeStyle.Arrow).ToList();
        Walk(arrows.ToLookup(e => e.ToNodeId), Materials, e => e.FromNodeId);
        Walk(arrows.ToLookup(e => e.FromNodeId), Products, e => e.ToNodeId);

        // Never change direction halfway through a walk. Other ingredients
        // of a downstream product are siblings, not dependencies of the focus.
        void Walk(ILookup<string, PlannerEdge> links, HashSet<string> reached, Func<PlannerEdge,string> next)
        {
            var queue = new Queue<string>();
            queue.Enqueue(center);
            while (queue.TryDequeue(out var current))
                foreach (var edge in links[current])
                {
                    Edges.Add(edge.Id);
                    var id = next(edge);
                    if (id != center && reached.Add(id)) queue.Enqueue(id);
                }
        }
    }

    internal static PlannerBoard Missing(PlannerBoard board, Func<PlannerNode,bool> satisfied)
    {
        var items = board.Nodes.Where(n => n.ItemId > 0 || n.ModItemFullName is {Length:>0} ||
            n.MaterialRequirement != null || n.LinkTarget?.ItemId > 0).ToDictionary(n => n.Id);
        var arrows = board.Edges.Where(e => e.Style == PlannerEdgeStyle.Arrow &&
            items.ContainsKey(e.FromNodeId) && items.ContainsKey(e.ToNodeId)).ToList();
        var targets = arrows.Select(e => e.FromNodeId).ToHashSet();
        var inputs = arrows.ToLookup(e => e.ToNodeId);
        var ready = new Dictionary<string,bool>();
        // Credit each card once and only when its parent is still needed.
        // A hidden subassembly must not reserve materials from a sibling.
        bool Supplied(string id)
        {
            if (ready.TryGetValue(id,out bool result)) return result;
            var node=items[id];
            return ready[id]=node.Status==PlannerNodeStatus.Done || satisfied(node);
        }

        // Start at goals, stopping at a supplied component. A shared ingredient
        // remains visible if any other unfinished goal still requires it.
        var visible = board.Nodes.Where(n => !targets.Contains(n.Id)).Select(n => n.Id).ToHashSet();
        var pending = new Queue<string>(visible);
        var cut = new HashSet<string>();
        while (pending.TryDequeue(out var id))
            foreach (var e in inputs[id])
            {
                if (Supplied(id) || Supplied(e.FromNodeId)) { cut.Add(e.Id); continue; }
                if (visible.Add(e.FromNodeId)) pending.Enqueue(e.FromNodeId);
            }
        if (cut.Count==0) return board;
        // Retain disconnected user-drawn cycles (no goal to walk from).
        var reached = new HashSet<string>(visible);
        pending = new Queue<string>(visible);
        while (pending.TryDequeue(out var id))
            foreach (var e in inputs[id])
                if (reached.Add(e.FromNodeId)) pending.Enqueue(e.FromNodeId);
        visible.UnionWith(items.Keys.Where(id => !reached.Contains(id)));
        // A non-consumable station doesn't contribute to stock. Keep it on
        // screen only while at least one attached product is still visible.
        foreach(var group in board.Edges.Where(e=>!items.ContainsKey(e.FromNodeId)).GroupBy(e=>e.FromNodeId))
            if(group.All(e=>PlannerService.IsStationLink(e) && !visible.Contains(e.ToNodeId)))
                visible.Remove(group.Key);
        return board with {
            Nodes = board.Nodes.Where(n => visible.Contains(n.Id)).ToList(),
            Edges = board.Edges.Where(e => visible.Contains(e.FromNodeId) && visible.Contains(e.ToNodeId) && !cut.Contains(e.Id)).ToList(),
            Texts = board.Texts.Where(t => t.BoundNodeId == null || visible.Contains(t.BoundNodeId)).ToList()
        };
    }
}

// Simple, auto-generated item trees have no RecipeRequirement. The selected
// recipe path already accounts for shared stock and substitution groups.
internal sealed class PlannerReservations(PlannerForest? forest=null)
{
    private readonly Dictionary<(int,string?,string?),int> remaining=[];

    internal int Credit(PlannerNode node,int available)
    {
        if (available<=0 || node.MaterialRequirement!=null || node.SelectedRecipe!=null) return available;
        var key=(node.ModItemFullName==null ? node.ItemId??0 : 0,node.ModItemFullName,forest?.Scope(node));
        if(key.Item1<=0 && key.Item2==null)return available;
        int left=remaining.GetValueOrDefault(key,available);
        remaining[key]=Math.Max(0,left-Math.Max(1,node.Count));
        return left;
    }
}
