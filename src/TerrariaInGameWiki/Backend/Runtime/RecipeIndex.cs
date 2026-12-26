using Terraria;
using Terraria.ID;

namespace TerrariaInGameWiki;

internal sealed class RecipeIndex
{
    internal readonly Dictionary<int,List<WikiRecipe>> Made = [], Uses = [];
    internal readonly Dictionary<int,List<int>> ShimmerFrom = [], PlacedBy = [];
    internal readonly Dictionary<int,int> ShimmerTo = [];
    internal readonly Dictionary<(int Tile,int Style),int> TileItems = [];
    internal readonly Dictionary<int,int> WallItems = [];
    internal readonly Dictionary<int,string> TileNames=[];
    internal readonly HashSet<int> StationIds=[];

    internal static void Add<T>(Dictionary<int,List<T>> map,int id,T value)
    {
        if(!map.TryGetValue(id,out var values)) map[id]=values=[];
        values.Add(value);
    }
    public RecipeIndex()
    {

        var ordered=new List<WikiRecipe>(Recipe.numRecipes);
        for(int i=0;i<Recipe.numRecipes;i++)
        {
            var r=Main.recipe[i];
            if(r.Disabled || r.createItem.IsAir) continue;
            var groups=r.acceptedGroups.Where(RecipeGroup.recipeGroups.ContainsKey)
                .Select(g=>RecipeGroup.recipeGroups[g]).ToArray();
            var ingredients=r.requiredItem.Where(it=>!it.IsAir).Select(it=>new Ingredient(it.type,it.stack,
                groups.Where(g=>g.ValidItems.Contains(it.type)).SelectMany(g=>g.ValidItems)
                    .Where(id=>id!=it.type).Distinct().Order().ToList())).ToList();
            var recipe=new WikiRecipe(i,r.createItem.type,r.createItem.stack,ingredients,
                r.requiredTile.Where(t=>t>=0).ToList(),r.Conditions.Select(c=>RuntimeNames.RecipeCondition(c.Description)).ToList());
            // Vanilla walls and platforms can be converted back into their source
            // blocks. These are valid manual choices, not default gathering steps.
            bool recycle=r.Mod==null && ingredients is [{Stack:>1}] && recipe.Stack==1 &&
                r.requiredItem.First(it=>!it.IsAir) is {} part &&
                (part.createWall>0 || (part.createTile>=TileID.Dirt && part.createTile<TileID.Sets.Platforms.Length &&
                    TileID.Sets.Platforms[part.createTile]));
            recipe = recipe with {ReclaimsBuildingParts=recycle,Owner=r.Mod?.Name??"Terraria", StableKey = RecipeRoute.Fingerprint(recipe, r.Mod?.Name ?? "Terraria",
                id => Terraria.ModLoader.ItemLoader.GetItem(id)?.FullName ?? $"Terraria/{id}",
                id => Terraria.ModLoader.TileLoader.GetTile(id)?.FullName ?? $"Terraria/{id}",
                r.Conditions.Select(c => c.Description.Key)) };
            StationIds.UnionWith(recipe.Stations);
            Add(Made,recipe.ResultId,recipe);
            ordered.Add(recipe);
        }
        // All directions must be present before examining modded exchanges.
        // Keep the reverse index in the original order and preserve stable keys.
        RecipeGroup.recipeGroups.TryGetValue(RecipeGroupID.Wood,out var timber);
        var marked=new Dictionary<int,WikiRecipe>();
        foreach(var (id,recipes) in Made)
        {
            bool raw=id<ItemID.Count || timber?.ValidItems.Contains(id)==true;
            for(int k=0;k<recipes.Count;k++)
            {
                var r=recipes[k];
                if(r.Owner=="Terraria")continue;
                foreach(var input in r.Ingredients)
                {
                    if(input.Alternatives.Count!=0 || r.Ingredients.Count>1 && (r.Stack!=1 || input.Stack!=1) ||
                       !Made.TryGetValue(input.ItemId,out var inverse) ||
                       !ContentSamples.ItemsByType.TryGetValue(input.ItemId,out var part))continue;
                    bool buildingPart=part.createWall>0 || (part.createTile>=TileID.Dirt &&
                        part.createTile<TileID.Sets.Platforms.Length && TileID.Sets.Platforms[part.createTile]);
                    if(!RecipeRoute.Reversible(r,inverse,buildingPart,raw))continue;
                    marked[r.Index]=recipes[k]=r with {IsExchange=true};
                    break;
                }
            }
            if(recipes.Count>1 && recipes[0].Recovery && recipes.Any(r=>!r.Recovery))
            {
                var normalFirst=recipes.OrderBy(r=>r.Recovery).ToArray();
                recipes.Clear();
                recipes.AddRange(normalFirst);
            }
        }
        foreach(var row in ordered)
        {
            var recipe=marked.GetValueOrDefault(row.Index,row);
            foreach(int input in recipe.Ingredients.SelectMany(ing=>ing.Alternatives.Prepend(ing.ItemId)).Distinct())
                Add(Uses,input,recipe);
        }
        foreach(var (id,item) in ContentSamples.ItemsByType)
        {
            if(id<=0 || item.IsAir) continue;
            int equivalent=ItemID.Sets.ShimmerCountsAsItem[id];
            int target=ItemID.Sets.ShimmerTransformToItem[equivalent>0 ? equivalent : id];
            if(target>0) { ShimmerTo[id]=target; Add(ShimmerFrom,target,id); }
            if(item.createTile!=-1)
            {
                Add(PlacedBy,item.createTile,id);
                TileItems.TryAdd((item.createTile,item.placeStyle),id);
            }
            if(item.createWall>0) WallItems.TryAdd(item.createWall,id);
        }
        for(int id=0;id<Terraria.ModLoader.TileLoader.TileCount;id++)
            TileNames[id]=RuntimeNames.Tile(id,PlacedBy.GetValueOrDefault(id)??[],StationIds.Contains(id));
    }
}
