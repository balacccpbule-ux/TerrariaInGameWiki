namespace TerrariaInGameWiki;

public sealed partial class PlannerService
{
    // A mod's numeric item id may change between launches. Never match by title.
    private static (string Item,string? Route,int Count) TreeKey(PlannerNode card) =>
        (card.ModItemFullName is {Length:>0} mod ? mod : card.LinkTarget?.EntryId ?? "item:"+card.ItemId,
            card.SelectedRecipe,card.Count);

    private PlannerNode? ExistingRecipe(PlannerNode requested,PlannerForest forest)
    {
        var key=TreeKey(requested);
        PlannerNode? branch=null;
        foreach(var node in Board.Nodes)
        {
            if(TreeKey(node)!=key || !forest.Inputs.ContainsKey(node.Id))continue;
            if(forest.Goals.ContainsKey(node.Id))return node;
            branch??=node;
        }
        return branch;
    }

    // Adopt only independent goals, never splice together similar leaves of
    // unrelated trees. Validate all existing slots before changing any of them.
    // The new bill supplies the outer route/position for stock allocation while
    // the existing cards keep their identities, locations, notes and folds.
    private static Dictionary<string,PlannerNode> MatchBranches(PlannerForest forest,List<PlannerNode> fresh,
        List<PlannerEdge> edges,string? anchor)
    {
        var matched=new Dictionary<string,PlannerNode>();
        if(forest.Goals.Count==0 || fresh.Count<2)return matched;
        var roots=forest.Goals.Values.Where(n=>n.Id!=anchor).ToLookup(TreeKey);
        var nodes=fresh.ToDictionary(n=>n.Id);
        var inputs=edges.ToLookup(e=>e.ToNodeId,e=>nodes[e.FromNodeId]);
        var used=new HashSet<string>();
        foreach(var part in fresh.Skip(1))
        {
            if(matched.ContainsKey(part.Id) || !inputs.Contains(part.Id))continue;
            foreach(var old in roots[TreeKey(part)])
            {
                if(used.Contains(old.Id) || forest.Scope(fresh[0])==old.Id)continue;
                var pairs=new List<(PlannerNode Next,PlannerNode Old)>{(part,old)};
                var seen=new HashSet<string>{old.Id};
                bool valid=true;
                for(int i=0;valid && i<pairs.Count;i++)
                {
                    var (next,prior)=pairs[i];
                    if(!forest.Inputs.TryGetValue(prior.Id,out var children))continue;
                    // The bounded AI/API generator groups identical materials
                    // and may have no slot metadata, unlike selected recipes.
                    var slots=inputs[next.Id].ToList();
                    foreach(var child in children)
                    {
                        int index=slots.FindIndex(n=>n.MaterialRequirement?.Slot==child.MaterialRequirement?.Slot &&
                            n.MaterialRequirement?.RecipeKey==child.MaterialRequirement?.RecipeKey && TreeKey(n)==TreeKey(child));
                        if(child.Id==anchor || !seen.Add(child.Id) || used.Contains(child.Id) ||
                           forest.Parents[child.Id].Count!=1 || index<0)
                        {valid=false;break;}
                        pairs.Add((slots[index],child));
                        slots.RemoveAt(index);
                    }
                }
                if(!valid)continue;
                foreach(var (next,prior) in pairs)
                {
                    used.Add(prior.Id);
                    matched.Add(next.Id,prior with {MaterialRequirement=next.MaterialRequirement});
                }
                break;
            }
        }
        return matched;
    }

    private IReadOnlyList<PlannerNode> MergeRecipeTree(PlannerForest forest,List<PlannerNode> placed,
        List<PlannerEdge> edges,float originX,float originY,(float X,float Y)? position,
        PlannerNode? anchor=null,bool topDown=false)
    {
        var board=Board;
        var matches=MatchBranches(forest,placed,edges,anchor?.Id);
        if(anchor!=null)matches[anchor.Id]=placed[0] with {RecipeCollapsed=false};
        var offsets=PlannerLayout.Forest(placed,edges,topDown,CardTier,LayoutAspect);
        var indices=Enumerable.Range(0,placed.Count).Where(i=>!matches.ContainsKey(placed[i].Id)).ToArray();
        if(anchor!=null)
        {
            var points=PlannerLayout.ExpandAt(anchor,offsets,board.Nodes,topDown,CardTier);
            foreach(int i in indices)placed[i]=placed[i] with {X=points[i].X,Y=points[i].Y};
        }
        else
        {
            // Attach the new product next to the original subassembly. Only
            // fresh cards may move to clear an occupied part of the canvas.
            if(matches.Count>0 && !position.HasValue)
            {
                int k=placed.FindIndex(n=>matches.ContainsKey(n.Id));
                var fixedCard=matches[placed[k].Id];
                originX=fixedCard.X-(float)offsets[k].X;
                originY=fixedCard.Y-(float)offsets[k].Y;
            }
            var points=PlannerLayout.Place(indices.Select(i=>offsets[i]).ToArray(),board.Nodes,false,originX,originY,
                automatic:true,tier:CardTier,hasNotes:placed.Any(n=>!string.IsNullOrWhiteSpace(n.Note)));
            float dx=position.HasValue?Finite(position.Value.X)-points[0].X:0;
            float dy=position.HasValue?Finite(position.Value.Y)-points[0].Y:0;
            for(int k=0;k<indices.Length;k++)
            {
                int i=indices[k];
                placed[i]=placed[i] with {X=points[k].X+dx,Y=points[k].Y+dy};
            }
        }
        var updated=matches.Values.ToDictionary(n=>n.Id);
        for(int i=0;i<placed.Count;i++)
            if(matches.TryGetValue(placed[i].Id,out var original))placed[i]=original;
        var links=board.Edges.Select(e=>(e.FromNodeId,e.ToNodeId)).ToHashSet();
        var combined=new List<PlannerEdge>(board.Edges);
        foreach(var edge in edges)
        {
            string from=matches.GetValueOrDefault(edge.FromNodeId)?.Id??edge.FromNodeId;
            string to=matches.GetValueOrDefault(edge.ToNodeId)?.Id??edge.ToNodeId;
            if(links.Add((from,to)))combined.Add(edge with {FromNodeId=from,ToNodeId=to});
        }
        Save(board with {Nodes=[..board.Nodes.Select(n=>updated.GetValueOrDefault(n.Id,n)),..indices.Select(i=>placed[i])],Edges=combined});
        return placed;
    }
}
