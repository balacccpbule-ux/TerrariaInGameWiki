using Terraria;
using Terraria.ModLoader;
namespace TerrariaInGameWiki;

internal sealed class FieldWorkshop(string directory,Action<string> warn)
{
    internal readonly WorldDocument<FieldBook> Book=new(directory,"fieldbook",()=>new(),warn);
    internal readonly List<int> Recent=[];
    private readonly HashSet<int> discovered=[];
    internal int? CompareTo;
    internal void Load(string? world){
        Recent.Clear();discovered.Clear();CompareTo=null;Book.SelectWorld(world);
    }
    internal void Discover(int id){
        if(id<=0||!discovered.Add(id))return;
        Recent.Insert(0,id);
        if(Recent.Count>24)Recent.RemoveAt(24);
    }
    internal static RouteCheck[] Check(ItemRuntimeInfo item,WikiFacade facade,int count,RoutePriority priority)
    {
        var owned=facade.PlanningMaterials();
        var bag=(owned as KnownMaterialCounts)?.Breakdown?.Carried;
        var feed=new Dictionary<int,int>();
        if(bag!=null){
            foreach(var id in bag.Totals.Keys)feed[id]=bag.Available(id)??bag.InventoryOnly(id);
        }else foreach(var it in Main.LocalPlayer.inventory.Take(58))
            if(!it.IsAir)feed[it.type]=feed.GetValueOrDefault(it.type)+it.stack;
        var listed=Main.availableRecipe.Take(Main.numAvailableRecipes).ToHashSet();
        var adj=Main.LocalPlayer.adjTile;
        RouteCheck Inspect(WikiRecipe recipe){
            var raw=(uint)recipe.Index<Recipe.numRecipes?Main.recipe[recipe.Index]:null;
            bool matches=raw!=null && !raw.Disabled && raw.createItem.type==recipe.ResultId && raw.createItem.stack==recipe.Stack;
            bool? Test(int index){
                if(!matches || index>=raw!.Conditions.Count)return null;
                try{return raw.Conditions[index].IsMet();}catch(Exception){return null;}
            }
            return RouteCheck.Evaluate(recipe,count,owned,feed,s=>s>=0 && s<adj.Length && adj[s],Test,
                matches && Main.playerInventory && listed.Contains(recipe.Index));
        }
        return RouteCheck.Order(item.CraftedFrom.Where(r=>r.ResultId==item.ItemId && r.Stack>0 && r.Ingredients.Count>0).Select(Inspect),priority);
    }
    internal WikiRecipe? Best(ItemRuntimeInfo? item,WikiFacade api)
    {
        if(item==null || item.CraftedFrom.Count<2)return RecipeRoute.Default(item);
        return Check(item,api,1,Book.Value.Priority).FirstOrDefault()?.Recipe;
    }
}

internal sealed class FieldDiscovery:GlobalItem
{
    public override bool OnPickup(Item item,Player player){
        if(!Main.dedServ && player.whoAmI==Main.myPlayer)WikiFacade.Instance?.Field.Discover(item.type);
        return true;
    }
    public override void OnCreated(Item item,Terraria.DataStructures.ItemCreationContext context){
        if(!Main.dedServ && context is Terraria.DataStructures.RecipeItemCreationContext)
            WikiFacade.Instance?.Field.Discover(item.type);
    }
}
