namespace TerrariaInGameWiki;

// Input order defines sibling order and the tie-breaker for shared subtrees.
internal sealed record TodoForest(List<(string Id,string? Parent,int Depth)> Nodes,bool SingleRoot)
{
    internal static TodoForest Build(IReadOnlyList<string> ordered,IEnumerable<(string Child,string Parent)> edges)
    {
        var positions=ordered.Select((id,i)=>(id,i)).ToDictionary(p=>p.id,p=>p.i);
        var children=ordered.ToDictionary(id=>id,_=>new List<string>());
        var hasParent=new HashSet<string>();
        foreach(var (child,parent) in edges.Distinct())
        {
            if(!positions.ContainsKey(child) || !positions.ContainsKey(parent)) continue;
            children[parent].Add(child);
            hasParent.Add(child);
        }
        var roots=ordered.Where(id=>!hasParent.Contains(id)).ToArray();
        var visited=new HashSet<string>();
        var active=new HashSet<string>();
        var result=new List<(string,string?,int)>();
        bool cyclic=false;
        // A component without a natural root contains a cycle. Pick starts in reverse
        // finish order so its dangling leaves are not detached as independent roots.
        IEnumerable<string> RemainingStarts()
        {
            var seen=new HashSet<string>(visited);
            var finished=new Stack<string>();
            foreach(var id in ordered)
            {
                if(seen.Contains(id))continue;
                var stack=new Stack<(string Id,bool Leaving)>();
                stack.Push((id,false));
                while(stack.TryPop(out var node))
                {
                    if(node.Leaving){finished.Push(node.Id);continue;}
                    if(!seen.Add(node.Id))continue;
                    stack.Push((node.Id,true));
                    foreach(var child in children[node.Id])stack.Push((child,false));
                }
            }
            return finished;
        }
        // Defer the second search until all natural roots have been traversed.
        IEnumerable<string> Starts()
        {
            foreach(var root in roots)yield return root;
            if(visited.Count<ordered.Count)
                foreach(var candidate in RemainingStarts())yield return candidate;
        }
        foreach(var start in Starts())
        {
            if(visited.Contains(start)) continue;
            var pending=new Stack<(string Id,string? Parent,int Depth,bool Leaving)>();
            pending.Push((start,null,1,false));
            while(pending.TryPop(out var step))
            {
                if(step.Leaving) {active.Remove(step.Id);continue;}
                if(active.Contains(step.Id)) {cyclic=true;continue;}
                if(!visited.Add(step.Id)) continue;
                active.Add(step.Id);
                result.Add((step.Id,step.Parent,step.Depth));
                pending.Push((step.Id,null,0,true));
                foreach(var child in children[step.Id].OrderByDescending(id=>positions[id]))
                    pending.Push((child,step.Id,step.Depth+1,false));
            }
        }
        return new(result,roots.Length==1 && !cyclic);
    }
}
