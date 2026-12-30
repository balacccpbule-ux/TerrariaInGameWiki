namespace TerrariaInGameWiki;

// Automatic disclosure is local to this board. Explicit folds on unfinished
// recipes still belong to the saved board and its undo history.
internal sealed class PlannerFolds
{
    private readonly HashSet<string> expanded=[];
    private readonly HashSet<string> revealed=[];
    private readonly HashSet<string> ready=[];
    private readonly HashSet<string> folded=[];
    private PlannerBoard? source;
    private PlannerBoard? projection;
    private HashSet<string> parents=[];

    internal bool IsReady(string id)=>ready.Contains(id);
    internal bool HasInputs(string id)=>parents.Contains(id);
    internal bool IsFolded(string id)=>folded.Contains(id);
    internal bool IsRevealed(string id)=>revealed.Contains(id);
    internal void RevealPath(PlannerForest forest,string target)
    {
        // Locating an existing component must also work through a manual
        // fold. Expose just the path, leaving the stored fold and undo intact.
        var pending=new Queue<string>();
        pending.Enqueue(target);
        while(pending.TryDequeue(out var id))
            if(forest.Parents.TryGetValue(id,out var parents))
                foreach(var parent in parents)
                    if(revealed.Add(parent))pending.Enqueue(parent);
    }
    internal void Show(string id,bool show)
    {
        if(show)expanded.Add(id);
        else {expanded.Remove(id);revealed.Remove(id);}
    }

    internal PlannerBoard Project(PlannerBoard board,Func<PlannerNode,bool> supplied,bool smart=true)
    {
        if(!ReferenceEquals(source,board))
        {
            if(source!=null && source.Id!=board.Id){expanded.Clear();revealed.Clear();}
            source=board;
            projection=null;
            folded.Clear();
            var nodes=board.Nodes.ToDictionary(n=>n.Id);
            parents=board.Edges.Where(e=>nodes.TryGetValue(e.ToNodeId,out var parent) &&
                nodes.TryGetValue(e.FromNodeId,out var child) && PlannerService.IsMaterialLink(e,parent,child))
                .Select(e=>e.ToNodeId).ToHashSet();
        }
        ready.Clear();
        // Keep route geometry cached across inventory polls with unchanged visibility.
        bool changed=false;
        foreach(var n in board.Nodes)
        {
            if(!parents.Contains(n.Id))continue;
            bool complete=n.Status==PlannerNodeStatus.Done || supplied(n);
            if(complete)ready.Add(n.Id);
            bool hide=!revealed.Contains(n.Id) && (n.RecipeCollapsed || (smart && complete && !expanded.Contains(n.Id)));
            changed|=hide?folded.Add(n.Id):folded.Remove(n.Id);
        }
        expanded.IntersectWith(ready);
        if(changed || projection==null)projection=PlannerService.VisibleBoard(board,folded,revealed);
        return projection;
    }
}
