using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace TerrariaInGameWiki;

public sealed record RecipeTreePosition(string Root,string Key,int Count,int Index,string Signature);
public sealed record RecipeRequirement(string ProductEntryId, string RecipeKey, int Slot, int Crafts)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecipeTreePosition? Position {get;init;}
}

internal static class RecipeRoute
{
    internal static string Key(WikiRecipe recipe) => recipe.StableKey ?? Fingerprint(recipe, "Terraria",
        id => id.ToString(System.Globalization.CultureInfo.InvariantCulture),
        id => id.ToString(System.Globalization.CultureInfo.InvariantCulture), recipe.Conditions);

    internal static string Fingerprint(WikiRecipe recipe, string owner, Func<int,string> item,
        Func<int,string> tile, IEnumerable<string> conditionKeys)
    {
        var identity = new {
            owner, result = item(recipe.ResultId), recipe.Stack,
            ingredients = recipe.Ingredients.Select(i => new { item = item(i.ItemId), i.Stack,
                alternatives = i.Alternatives.Select(item).Order(StringComparer.Ordinal) }),
            stations = recipe.Stations.Select(tile).Order(StringComparer.Ordinal),
            conditions = conditionKeys.Order(StringComparer.Ordinal)
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity)));
    }

    internal static WikiRecipe? Find(ItemRuntimeInfo? item, string key) =>
        item?.CraftedFrom.Find(r => r.ResultId == item.ItemId && r.Stack > 0 && Key(r) == key);

    internal static WikiRecipe Require(WikiEntry item, string key) => Find(item.RuntimeData?.Item, key)
        ?? throw new InvalidOperationException("所选配方已不可用，请从当前词条重新选择。");

    internal static int Crafts(int count, WikiRecipe recipe) => (int)(((long)count + recipe.Stack - 1) / recipe.Stack);
    internal static int Needed(Ingredient ingredient, int crafts) => (int)Math.Min(int.MaxValue, (long)ingredient.Stack * crafts);

    internal static IEnumerable<(int Id, int Count, RecipeRequirement? Source, Ingredient? Ingredient)> Materials(
        WikiEntry product, int count, string? selected)
    {
        if (selected == null)
        {
            foreach (var (id, needed) in GoalEntities.Materials(product, count))
                yield return (id, needed, null, null);
            yield break;
        }
        var recipe = Require(product, selected);
        int crafts = Crafts(count, recipe);
        for (int i = 0; i < recipe.Ingredients.Count; i++)
        {
            var ingredient = recipe.Ingredients[i];
            yield return (ingredient.ItemId, Needed(ingredient, crafts), new(product.Id, selected, i, crafts), ingredient);
        }
    }

    internal static string MaterialNote(IWikiRepository repo, Ingredient? ingredient)
    {
        if (ingredient is not { Alternatives.Count: > 0 }) return "";
        var names = ingredient.Alternatives.Take(4).Select(id => repo.ResolveLink(new(ItemId:id))?.Title ?? $"#{id}");
        return WikiUi.T("可替代：","Alternatives: ") + string.Join(WikiUi.Chinese?"、":", ", names) +
            (ingredient.Alternatives.Count > 4 ? WikiUi.Format(" 等 {0} 种"," ({0} total)",ingredient.Alternatives.Count) : "");
    }

    internal static string Describe(IWikiRepository repo, WikiRecipe recipe)
    {
        var materials = recipe.Ingredients.Select(i => $"{repo.ResolveLink(new(ItemId:i.ItemId))?.Title ?? $"#{i.ItemId}"}×{i.Stack}");
        var stations = recipe.Stations.Select(id => repo.ResolveLink(new(TileId:id))?.Title ?? WikiUi.Format("制作站 #{0}","Station #{0}",id));
        string separator=WikiUi.Chinese?"、":", ";
        return WikiUi.Format("所选配方（产出 {0}）：{1}","Recipe (makes {0}): {1}",recipe.Stack,string.Join(separator,materials))
            + (recipe.Stations.Count == 0 ? "" : " · " + string.Join(separator,stations))
            + (recipe.Conditions.Count == 0 ? "" : " · " + string.Join(separator,recipe.Conditions));
    }

    private static readonly ConditionalWeakTable<IReadOnlyDictionary<int,int>, Dictionary<(WikiRecipe,int),long[]>> Credits = new();
    internal static int? Credit(IWikiRepository repo, RecipeRequirement requirement, IReadOnlyDictionary<int,int> inventory)
    {
        if(requirement.Position!=null)return RecipeTree.Progress(repo,requirement,inventory)?.Owned;
        if (string.IsNullOrEmpty(requirement.ProductEntryId) || requirement.Crafts <= 0) return null;
        var recipe = Find(repo.GetById(requirement.ProductEntryId)?.RuntimeData?.Item, requirement.RecipeKey);
        if (recipe is null || (uint)requirement.Slot >= (uint)recipe.Ingredients.Count) return null;
        var cache = Credits.GetOrCreateValue(inventory);
        var key = (recipe, requirement.Crafts);
        lock (cache)
        {
            if (!cache.TryGetValue(key, out var credits))
                cache[key] = credits = RecipeMaterials.Allocate(recipe.Ingredients, inventory, requirement.Crafts);
            return (int)Math.Min(int.MaxValue, credits[requirement.Slot]);
        }
    }
}
