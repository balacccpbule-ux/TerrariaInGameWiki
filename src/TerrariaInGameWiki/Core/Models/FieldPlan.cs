namespace TerrariaInGameWiki;

internal enum RoutePriority { Balanced, MissingKinds, Quantity, ReadyHere }
internal enum BoardCraft { Ready, Unknown, Station, Condition, TakeOut }
internal sealed record RouteCheck(WikiRecipe Recipe,int Crafts,long[] Owned,long[] Offered,int[] Away,string[] Blocked,
    string[] Unknown,bool Listed)
{
    internal int Kinds=>Recipe.Ingredients.Where((i,n)=>Owned[n]<(long)i.Stack*Crafts).Count();
    internal long Shortage=>Recipe.Ingredients.Select((i,n)=>(long)i.Stack*Crafts-Owned[n]).Sum();
    internal long TakeOut=>Owned.Select((n,i)=>Math.Max(0,n-Offered[i])).Sum();
    internal bool Direct=>Offered.Select((v,i)=>v>=(long)Recipe.Ingredients[i].Stack*Crafts).All(x=>x);
    internal BoardCraft BoardState=>!Direct ? BoardCraft.TakeOut : Listed ? BoardCraft.Ready :
        Away.Length>0 ? BoardCraft.Station : Blocked.Length>0 ? BoardCraft.Condition : BoardCraft.Unknown;
    internal static RouteCheck Evaluate(WikiRecipe recipe,int count,IReadOnlyDictionary<int,int> inventory,
        IReadOnlyDictionary<int,int> available,Func<int,bool> adjacent,Func<int,bool?> condition,bool listed)
    {
        int crafts=RecipeRoute.Crafts(count,recipe);
        var blocked=new List<string>();var unknown=new List<string>();
        for(int i=0;i<recipe.Conditions.Count;i++){
            bool? passed=condition(i);
            if(passed==null)unknown.Add(recipe.Conditions[i]);else if(!passed.Value)blocked.Add(recipe.Conditions[i]);
        }
        return new(recipe,crafts,RecipeMaterials.Allocate(recipe.Ingredients,inventory,crafts),
            RecipeMaterials.Allocate(recipe.Ingredients,available,crafts),
            recipe.Stations.Where(s=>!adjacent(s)).ToArray(),blocked.ToArray(),unknown.ToArray(),listed);
    }
    internal static RouteCheck[] Order(IEnumerable<RouteCheck> choices,RoutePriority priority)
    {
        (int,long,long,long,long) Score(RouteCheck c)=>priority switch{
            RoutePriority.MissingKinds=>(c.Kinds,c.Shortage,c.Blocked.Length,c.Away.Length,c.TakeOut),
            RoutePriority.Quantity=>(0,c.Shortage,c.Kinds,c.TakeOut,c.Away.Length),
            RoutePriority.ReadyHere=>(c.Listed?0:1,c.Blocked.Length,c.Away.Length,c.Unknown.Length,c.Shortage+c.TakeOut),
            _=>(c.Listed?0:1,c.Blocked.Length,c.Kinds,c.Away.Length+c.Unknown.Length,c.Shortage+c.TakeOut)
        };
        return choices.OrderBy(c=>c.Recipe.Recovery).ThenBy(Score).ThenBy(c=>c.Recipe.Index).ToArray();
    }
}

internal sealed record ShoppingLine(int ItemId,int[] Alternatives,long Count);
internal sealed record RouteBill(WikiRecipe Recipe,ShoppingLine[] Lines,int Compared);
internal static class ShoppingList
{
    // Each alternative gets its own allocation, so comparing routes never
    // spends the same bag twice. The chosen recipe key is reused by the board.
    internal static RouteBill Compare(IWikiRepository repo,WikiEntry target,IReadOnlyList<RouteCheck> candidates,
        int count,IReadOnlyDictionary<int,int> stock,RoutePriority priority,System.Threading.CancellationToken token)
    {
        RouteBill? best=null;
        (int,int,long,long) score=default;
        int total=0;
        foreach(var c in candidates){
            token.ThrowIfCancellationRequested();
            if(c.Recipe.Recovery)continue;
            var tree=new RecipeTree(repo,target,c.Recipe,count,token);
            token.ThrowIfCancellationRequested();
            var lines=Build(tree,stock);
            long units=lines.Sum(s=>s.Count);
            var value=priority switch {
                RoutePriority.Quantity=>(0,0,units,(long)lines.Length),
                RoutePriority.ReadyHere=>(c.Listed?0:1,c.Blocked.Length+c.Away.Length,(long)lines.Length,units),
                RoutePriority.MissingKinds=>(0,0,(long)lines.Length,units),
                _=>(c.Listed?0:1,c.Blocked.Length,(long)lines.Length,units)
            };
            total++;
            if(best==null || value.CompareTo(score)<0){best=new(c.Recipe,lines,0);score=value;}
        }
        return best==null?throw new InvalidOperationException():best with {Compared=total};
    }
    // Keep ingredient groups separate from single-item obligations. An ingot
    // which satisfies two slots must not be reserved twice.
    internal static ShoppingLine[] Build(RecipeTree tree,IReadOnlyDictionary<int,int> stock)
    {
        var states=tree.Allocate(stock);
        var lines=new Dictionary<string,ShoppingLine>();
        for(int i=1;i<tree.Nodes.Count;i++)
        {
            var node=tree.Nodes[i];var state=states[i];
            int need=state.Needed-state.Owned-state.FromPlanned;
            if(need<=0 || node.Recipe!=null || node.Ingredient is not {} mat)continue;
            var ids=mat.Alternatives.Append(mat.ItemId).Distinct().Order().ToArray();
            string k=string.Join(",",ids);
            if(lines.TryGetValue(k,out var old))lines[k]=old with { Count=old.Count+need };
            else lines[k]=new(mat.ItemId,ids.Where(id=>id!=mat.ItemId).ToArray(),need);
        }
        return lines.Values.OrderByDescending(l=>l.Count).ThenBy(l=>l.ItemId).ToArray();
    }
}

internal sealed record StockPlace(FurnitureBounds Bounds,string? Source,int Count);
internal sealed partial record WorkstationStorage
{
    internal Dictionary<int,List<StockPlace>> Locations {get;init;}=[];
    internal IEnumerable<StockPlace> Locate(int id) =>
        Locations.TryGetValue(id,out var p)?p:Array.Empty<StockPlace>();
}
