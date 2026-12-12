namespace TerrariaInGameWiki;

public sealed class EntityRelationService : IEntityRelationService
{
    private static readonly EntityRelationResult None=new(EntityRelationKind.None,"当前运行时数据未记录直接关系。");
    private readonly IWikiRepository repo;
    private readonly Dictionary<int,HashSet<int>> placedTiles=[];

    public EntityRelationService(IWikiRepository repository)
    {
        repo=repository;
        foreach(var entry in repo.GetAllSummaries())
        {
            if(entry.RuntimeData?.Tile is not {} tile) continue;
            foreach(var itemId in tile.PlacedBy)
            {
                if(!placedTiles.TryGetValue(itemId,out var tiles)) placedTiles[itemId]=tiles=[];
                tiles.Add(tile.TileId);
            }
        }
    }

    public EntityRelationResult EvaluateDirectDependency(WikiEntry parent,WikiEntry child)
    {
        if(string.Equals(parent.Id,child.Id,StringComparison.OrdinalIgnoreCase)) return None;
        // Resolve by stable identity so cached page copies use the loaded game data.
        // Display textures on group pages are never evidence of an entity or an edge.
        var p=repo.GetById(parent.Id)?.RuntimeData;
        var c=repo.GetById(child.Id)?.RuntimeData;
        if(p is null || c is null) return None;
        if(p.Item is {} product)
        {
            var recipes=product.CraftedFrom.Where(r=>r.ResultId==product.ItemId && r.Stack>0);
            if(c.Item is {} input)
            {
                if(input.ItemId==product.ItemId) return None;
                foreach(var r in recipes)
                {
                    var ingredient=r.Ingredients.Find(i=>i.Stack>0 && (i.ItemId==input.ItemId || i.Alternatives.Contains(input.ItemId)));
                    if(ingredient is not null)
                        return new(EntityRelationKind.DirectIngredient,$"配方 {r.Index} 的直接材料（每次 {ingredient.Stack}）。");
                }
            }
            var stations=recipes.SelectMany(r=>r.Stations);
            if(c.Tile is {} tile && stations.Contains(tile.TileId) ||
               c.Item is {} placeable && placedTiles.TryGetValue(placeable.ItemId,out var tiles) && tiles.Overlaps(stations))
                return new(EntityRelationKind.CraftingStation,"配方明确需要此制作站图格。");
            if(c.Item is {} source && product.ShimmerFrom.Contains(source.ItemId))
                return new(EntityRelationKind.ShimmerInput,"当前微光转化表列出的直接输入。");
            if(c.Npc is {} npc)
                return Drop(product.DroppedBy,npc.NpcId,product.ItemId,EntityRelationKind.DroppedBy);
        }
        if(p.Npc is {} boss && c.Item is {} loot)
            return Drop(boss.Drops,boss.NpcId,loot.ItemId,EntityRelationKind.NpcDrop);
        return None;
    }

    private static EntityRelationResult Drop(List<WikiDrop> drops,int npc,int item,EntityRelationKind kind)
    {
        var drop=drops.Find(d=>d.NpcId==npc && d.ItemId==item && d.Rate>0 && d.Max>0);
        if(drop is null) return None;
        string reason=drop.Conditions.Count==0?"NPC 直接掉落表。":"NPC 直接掉落条件："+string.Join("、",drop.Conditions);
        return new(kind,reason);
    }

    public string? ResolveAutoParentKey(WikiEntry child,IReadOnlyList<(string Key,WikiEntry Entry)> existingNodes,string? preferredParentKey)
    {
        if(!string.IsNullOrEmpty(preferredParentKey))
            foreach(var (key,entry) in existingNodes)
                if(key==preferredParentKey && EvaluateDirectDependency(entry,child).Kind!=EntityRelationKind.None) return key;
        for(int i=existingNodes.Count-1;i>=0;i--)
        {
            var (key,entry)=existingNodes[i];
            if(!string.IsNullOrEmpty(key) && key!=preferredParentKey && EvaluateDirectDependency(entry,child).Kind!=EntityRelationKind.None) return key;
        }
        return null;
    }
}
