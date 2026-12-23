namespace TerrariaInGameWiki;

internal sealed record GearChoice(WikiEntry Entry,int Personal,int Stored,bool Equipped,WikiRecipe? Recipe,
    long? Missing,bool StationFound,int? DropNpc,bool Partial)
{
    internal IReadOnlyList<Ingredient> Shortages { get; init; }=[];
    internal bool IngredientsReady=>Missing==0;
}
internal static class LoadoutAdvisor
{
    internal static GearChoice[] Suggest(IEnumerable<WikiEntry> pool,bool inferred,PlayerClassRole role,
        WorldProgressSnapshot progress,IReadOnlySet<int> equipped,WorkstationStorage storage,bool easy,bool curated=false)
    {
        var stock=new Dictionary<int,int>(storage.PersonalAtCapture??new Dictionary<int,int>());
        foreach(var (id,item) in storage.Items)stock[id]=(int)Math.Min(int.MaxValue,(long)stock.GetValueOrDefault(id)+item.Count);
        var stations=storage.Stations.SelectMany(s=>s.CraftsAt).ToHashSet();
        var picks=new List<GearChoice>();
        foreach(var entry in pool.DistinctBy(e=>e.Id))
        {
            if(entry.RuntimeData?.Item is not {} item)continue;
            // Curated slots have already passed the game's item/slot checks. A Thorium
            // healing tool need not have damage or the wiki's Weapon category.
            if(!curated && ((entry.SourceMod!="Terraria")!=inferred ||
                item.Category is not (WikiItemCategory.Weapon or WikiItemCategory.Equipment)))continue;
            if(inferred && !MatchesRole(item,role))continue;
            int id=item.ItemId, personal=storage.PersonalAtCapture?.GetValueOrDefault(id)??0;
            int stored=storage.Items.GetValueOrDefault(id)?.Count??0;
            bool worn=equipped.Contains(id);
            WikiRecipe? best=null;long? missing=null;bool station=false;
            long[] reserved=[];
            foreach(var recipe in item.CraftedFrom)
            {
                if(recipe.Ingredients.Count==0 || recipe.Ingredients.Any(i=>i.Stack<=0))continue;
                if(inferred && recipe.Ingredients.Any(i=>RecipeMaterials.CountAvailable(i.ItemId,i.Alternatives,stock)<i.Stack))continue;
                var allocated=RecipeMaterials.Allocate(recipe.Ingredients,stock,1);
                long needed=recipe.Ingredients.Sum(i=>(long)i.Stack)-allocated.Sum();
                bool nearby=recipe.Stations.All(stations.Contains);
                if(best==null || needed<missing || (needed==missing && (nearby && !station ||
                    nearby==station && recipe.Conditions.Count<best.Conditions.Count)))
                    (best,missing,station,reserved)=(recipe,needed,nearby,allocated);
            }
            int? drop=item.DroppedBy.FirstOrDefault(d=>d.Rate>0 && progress.Defeated(d.NpcId))?.NpcId;
            if(inferred && !worn && personal==0 && stored==0 && missing!=0 && !drop.HasValue)continue;
            picks.Add(new(entry,personal,stored,worn,best,missing,station,drop,storage.Scope!=ChestCoverage.Complete){
                Shortages=best?.Ingredients.Select((i,k)=>i with { Stack=i.Stack-(int)reserved[k] })
                    .Where(i=>i.Stack>0).ToArray()??[]
            });
        }
        static int Cost(GearChoice c)=>c.Personal>0?0:c.Stored>0?1:
            c.IngredientsReady?(c.StationFound && c.Recipe!.Conditions.Count==0?2:3):c.DropNpc.HasValue?4:5;
        var ordered=picks.OrderBy(c=>c.Equipped);
        return easy?ordered.ThenBy(Cost).ThenBy(c=>c.Missing??long.MaxValue).ToArray():ordered.ToArray();
    }

    private static bool MatchesRole(ItemRuntimeInfo item,PlayerClassRole role)
    {
        if(role==PlayerClassRole.Mixed || item.Category==WikiItemCategory.Equipment)return true;
        string name=item.DamageType;
        string[] words=role switch {
            PlayerClassRole.Melee=>["melee","近战"],PlayerClassRole.Ranged=>["ranged","远程"],
            PlayerClassRole.Magic=>["magic","魔法"],_=>["summon","召唤"]};
        return words.Any(w=>name.Contains(w,StringComparison.OrdinalIgnoreCase));
    }
}
