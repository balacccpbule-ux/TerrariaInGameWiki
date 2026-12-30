namespace TerrariaInGameWiki;

// Index the actual board before collapsing or filtering cards. A station, a
// handwritten link and a hidden component must never change a goal's totals.
internal sealed class PlannerForest
{
    internal readonly Dictionary<string,PlannerNode[]> Inputs;
    internal readonly Dictionary<string,PlannerNode> Goals;
    internal readonly Dictionary<string,List<string>> Parents=[];
    private readonly Dictionary<string,string> scopes=[];

    internal PlannerForest(PlannerBoard board)
    {
        var nodes=board.Nodes.ToDictionary(n=>n.Id);
        var inputs=new Dictionary<string,List<PlannerNode>>();
        foreach(var e in board.Edges)
        {
            if(!nodes.TryGetValue(e.FromNodeId,out var child) || !nodes.TryGetValue(e.ToNodeId,out var parent) ||
               PlannerService.IsStationLink(e) || !PlannerService.IsMaterialLink(e,parent,child))continue;
            if(!inputs.TryGetValue(parent.Id,out var group))inputs.Add(parent.Id,group=[]);
            group.Add(child);
            if(!Parents.TryGetValue(child.Id,out var parents))Parents.Add(child.Id,parents=[]);
            parents.Add(parent.Id);
        }
        Inputs=inputs.ToDictionary(p=>p.Key,p=>p.Value.DistinctBy(n=>n.Id).ToArray());
        Goals=board.Nodes.Where(n=>Inputs.ContainsKey(n.Id) && !Parents.ContainsKey(n.Id)).ToDictionary(n=>n.Id);
        var pending=new Queue<string>();
        foreach(var id in Goals.Keys)
        {
            pending.Enqueue(id);
            while(pending.TryDequeue(out var current))
                if(scopes.TryAdd(current,id) && Inputs.TryGetValue(current,out var children))
                    foreach(var child in children)pending.Enqueue(child.Id);
        }
    }

    internal string Scope(PlannerNode n)=>scopes.GetValueOrDefault(n.Id,n.Id);
    internal (int Ready,int Total) Progress(string id,Func<PlannerNode,bool> stocked)
    {
        if(!Goals.ContainsKey(id))return default;
        var parts=Inputs[id];
        return (parts.Count(n=>n.Status==PlannerNodeStatus.Done || stocked(n)),parts.Length);
    }
}
