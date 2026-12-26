namespace TerrariaInGameWiki;

public record Ingredient(int ItemId, int Stack, List<int> Alternatives);
public record WikiRecipe(int Index, int ResultId, int Stack, List<Ingredient> Ingredients,
    List<int> Stations, List<string> Conditions)
{
    internal string Owner {get;init;}="Terraria";
    internal bool ReclaimsBuildingParts {get;init;}
    internal bool IsExchange {get;init;}
    internal bool Recovery => ReclaimsBuildingParts || IsExchange;
    internal string? StableKey { get; init; }
}
internal sealed record RecipeProduct(int ResultId, IReadOnlyList<WikiRecipe> Recipes)
{
    internal static IReadOnlyList<RecipeProduct> Group(IEnumerable<WikiRecipe> recipes) =>
        recipes.GroupBy(recipe => recipe.ResultId).Select(group => new RecipeProduct(group.Key, group.ToArray())).ToArray();
}
public record WikiDrop(int NpcId, int ItemId, int Min, int Max, float Rate, List<string> Conditions);
public record WikiContainerDrop(int ContainerItemId, int ItemId, int Min, int Max, float Rate, List<string> Conditions);
public record WikiShopOffer(int NpcId, int ItemId, int Price, List<string> Conditions);
public record ItemRuntimeInfo(int ItemId, string Mod, int Damage, string DamageType, int Crit,
    int UseTime, float Knockback, int Defense, int Rarity, int Value, List<string> Tooltip,
    List<WikiRecipe> CraftedFrom, List<WikiRecipe> UsedIn, List<int> ShimmerFrom, int? ShimmerTo, List<WikiDrop> DroppedBy)
{
    public bool Accessory {get;init;}
    public bool Armor {get;init;}
    public bool Station {get;init;}
    public WikiItemCategory Category { get; init; } = WikiItemCategory.None;
    public List<WikiContainerDrop> OpenedFrom { get; init; } = [];
    public List<WikiContainerDrop> ContainsLoot { get; init; } = [];
    public List<WikiShopOffer> SoldBy { get; init; } = [];
}
public record NpcRuntimeInfo(int NpcId, string Mod, int LifeMax, int Defense, int Damage,
    float KnockbackResist, bool Boss, bool TownNpc, List<WikiDrop> Drops, List<string> TownHappiness)
{
    public List<WikiShopOffer> Sells { get; init; } = [];
}
public record BuffRuntimeInfo(int BuffId, string Mod, string Name, string Description, bool IsDebuff);
public record TileRuntimeInfo(int TileId, string Mod, List<int> PlacedBy);
public record RuntimeEntitySnapshot(ItemRuntimeInfo? Item = null, NpcRuntimeInfo? Npc = null,
    BuffRuntimeInfo? Buff = null, TileRuntimeInfo? Tile = null);
