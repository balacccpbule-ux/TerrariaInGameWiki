using System.Threading;
using System.Threading.Tasks;
namespace TerrariaInGameWiki;

// A trail is a set of visited entities. Use registered ingredients, never similar names,
// and keep the actual recipe row, including alternatives and workstations.
internal readonly record struct TrailRecipe(int Number,int Count,int Yield,bool Station,bool Choice,bool Multiple)
{
    // Visited recipes use the planner's batch rounding. A smart expansion
    // may already have deducted stock or combined slots: never charge it twice.
    internal (int Count,RecipeRequirement? Requirement) PlanSlot(WikiEntry? product,int units,int itemId,int allocated)
    {
        int fallback=Math.Max(1,allocated>0?allocated:Count);
        if(Station || Number<1 || product?.RuntimeData?.Item is not {} item || Number>item.CraftedFrom.Count)
            return (fallback,null);
        var recipe=item.CraftedFrom[Number-1];
        if(recipe.ResultId!=item.ItemId || recipe.Stack<=0)return (fallback,null);
        int slot=recipe.Ingredients.FindIndex(g=>g.Stack>0 && g.ItemId==itemId);
        if(slot<0)slot=recipe.Ingredients.FindIndex(g=>g.Stack>0 && g.Alternatives.Contains(itemId));
        if(slot<0)return (fallback,null);
        int crafts=RecipeRoute.Crafts(units,recipe);
        int need=RecipeRoute.Needed(recipe.Ingredients[slot],crafts);
        if(allocated>0 && allocated!=need)return (allocated,null);
        return (need,new RecipeRequirement(product.Id,RecipeRoute.Key(recipe),slot,crafts));
    }

    internal static TrailRecipe Match(ItemRuntimeInfo? product,RuntimeEntitySnapshot? input,int? picked,
        EntityRelationKind kind)
    {
        if(product==null || input==null)return default;
        bool station=kind==EntityRelationKind.CraftingStation;
        if(!station && kind!=EntityRelationKind.DirectIngredient)return default;
        var result=default(TrailRecipe);
        for(int i=0;i<product.CraftedFrom.Count;i++)
        {
            var r=product.CraftedFrom[i];
            if(r.ResultId!=product.ItemId || r.Stack<=0)continue;
            var ing=input.Item is {} item?r.Ingredients.Find(g=>g.Stack>0 &&
                (g.ItemId==item.ItemId || g.Alternatives.Contains(item.ItemId))):null;
            if(station ? input.Tile is {} tile ? !r.Stations.Contains(tile.TileId) :
                r.Index!=picked || r.Stations.Count==0 : ing==null)continue;
            var branch=new TrailRecipe(i+1,station?0:ing!.Stack,r.Stack,station,
                !station && ing!.Alternatives.Count!=0,product.CraftedFrom.Count>1);
            if(r.Index==picked)return branch;
            if(result.Number==0)result=branch;
        }
        return station && result.Number==0 ? new(0,0,0,true,false,false) : result;
    }
}

internal static class TrailExpansion
{
    internal sealed record Step(WikiEntry Entry,int Parent,WikiRecipe? Route,int Needed,int Covered);
    internal static List<Step> Read(IWikiRepository repo, WikiEntry root, WikiRecipe chosen,
        IReadOnlyDictionary<int,int> stock,CancellationToken stop)
    {
        // Same material allocation, alternatives, surplus and cycle checks as a regular plan.
        var tree=new RecipeTree(repo,root,chosen,1,stop);
        stop.ThrowIfCancellationRequested();
        var state=tree.Allocate(stock);
        var rows=new List<Step>(tree.Nodes.Count);
        int[] index=new int[state.Length];
        for(int i=0;i<state.Length;i++)
        {
            stop.ThrowIfCancellationRequested();
            var node=tree.Nodes[i];var quantity=state[i];
            if(i!=0 && quantity.Needed==0)continue;
            index[i]=rows.Count;
            rows.Add(new(node.Item,i==0?-1:index[node.Parent],node.Recipe,quantity.Needed,
                quantity.Owned+quantity.FromPlanned));
        }
        return rows;
    }
}
