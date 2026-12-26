using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace TerrariaInGameWiki;

public sealed record RecipeTreePosition(string Root,string Key,int Count,int Index,string Signature);
public sealed record RecipeRequirement(string ProductEntryId, string RecipeKey, int Slot, int Crafts)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecipeTreePosition? Position {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ProductCount {get;init;}
}

internal static class RecipeRoute
{
    // Preserve registration order among ordinary recipes. A click on a specific
    // recipe still uses its fingerprint, even when it is a recovery recipe.
    internal static WikiRecipe? Default(ItemRuntimeInfo? item,bool automaticBranch=false)
    {
        if(item==null)return null;
        WikiRecipe? fallback=null;
        foreach(var route in item.CraftedFrom)
        {
            if(route.ResultId!=item.ItemId || route.Stack<=0 || route.Ingredients.Count==0)continue;
            if(!route.Recovery)return route;
            fallback??=route;
        }
        return automaticBranch?null:fallback;
    }

    // Infer a modded reverse conversion only when the other direction exists
    // with exactly the same rate. A one-way wall craft is not sufficient evidence.
    internal static bool Reversible(WikiRecipe route,IEnumerable<WikiRecipe> inverse,bool buildingPart,bool rawTarget)
    {
        if(route.Stack<=0 || route.Owner=="Terraria")return false;
        if(route.Ingredients.Count>1)
        {
            // Some mods register paired trades A + fee => B and B + fee => A.
            // Require an identical fee, including the exact accepted item group.
            return route.Stack==1 && inverse.Any(other=>other.Stack==1 && other.Owner==route.Owner &&
                other.ResultId!=route.ResultId && other.Ingredients.Count==route.Ingredients.Count &&
                SameTrade(route,other));
        }
        if(route.Ingredients is not [{Stack:>0,Alternatives.Count:0} input] || input.ItemId==route.ResultId ||
           !(buildingPart && input.Stack>route.Stack || rawTarget && input.Stack==route.Stack))return false;
        return inverse.Any(other=>other.ResultId==input.ItemId && other.Stack>0 &&
            other.Ingredients is [{Stack:>0,Alternatives.Count:0} source] && source.ItemId==route.ResultId &&
            (long)source.Stack*input.Stack==(long)route.Stack*other.Stack);
    }

    private static bool SameTrade(WikiRecipe a,WikiRecipe b)
    {
        static Ingredient? Traded(WikiRecipe recipe,int item)=>recipe.Ingredients.Find(x=>
            x.ItemId==item && x.Stack==1 && x.Alternatives.Count==0);
        if(Traded(a,b.ResultId) is not {} first || Traded(b,a.ResultId) is not {} second)return false;
        var fee=new List<Ingredient>(b.Ingredients);
        fee.Remove(second);
        foreach(var g in a.Ingredients)
        {
            if(ReferenceEquals(g,first))continue;
            int index=fee.FindIndex(x=>x.ItemId==g.ItemId && x.Stack==g.Stack &&
                x.Alternatives.SequenceEqual(g.Alternatives));
            if(index<0)return false;
            fee.RemoveAt(index);
        }
        return fee.Count==0;
    }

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
        WikiEntry product, int count, string? selected, bool automaticBranch=false)
    {
        var recipe=selected==null?Default(product.RuntimeData?.Item,automaticBranch):Require(product,selected);
        if(recipe==null)yield break;
        // An interchangeable ingredient can compete with a fixed slot for
        // the same stock. Keep *all* slots of such recipes in one allocation.
        if(selected==null && !recipe.Ingredients.Any(i=>i.Alternatives.Count>0))
        {
            foreach(var (id,needed) in GoalEntities.Materials(product,count,automaticBranch))
                yield return (id,needed,null,null);
            yield break;
        }
        int crafts=Crafts(count,recipe);
        string key=selected??Key(recipe);
        for (int i = 0; i < recipe.Ingredients.Count; i++)
        {
            var ingredient = recipe.Ingredients[i];
            yield return (ingredient.ItemId, Needed(ingredient, crafts), new(product.Id,key,i,crafts){ProductCount=selected==null?count:0}, ingredient);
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
    internal static int? Credit(IWikiRepository repo,RecipeRequirement requirement,IReadOnlyDictionary<int,int> inventory) =>
        Credit(repo,requirement,inventory,out _);

    internal static int? Credit(IWikiRepository repo,RecipeRequirement requirement,IReadOnlyDictionary<int,int> inventory,
        out int? outstanding)
    {
        outstanding=null;
        if(requirement.Position!=null)return RecipeTree.Progress(repo,requirement,inventory)?.Owned;
        if (string.IsNullOrEmpty(requirement.ProductEntryId) || requirement.Crafts <= 0) return null;
        var recipe = Find(repo.GetById(requirement.ProductEntryId)?.RuntimeData?.Item, requirement.RecipeKey);
        if (recipe is null || (uint)requirement.Slot >= (uint)recipe.Ingredients.Count) return null;
        int crafts=requirement.Crafts;
        if(requirement.ProductCount>0)
        {
            int remaining=Math.Max(0,requirement.ProductCount-inventory.GetValueOrDefault(recipe.ResultId));
            crafts=Crafts(remaining,recipe);
            outstanding=Needed(recipe.Ingredients[requirement.Slot],crafts);
            if(remaining==0)return 0;
        }
        var cache = Credits.GetOrCreateValue(inventory);
        var key = (recipe, crafts);
        lock (cache)
        {
            if (!cache.TryGetValue(key, out var credits))
                cache[key] = credits = RecipeMaterials.Allocate(recipe.Ingredients, inventory, crafts);
            return (int)Math.Min(int.MaxValue, credits[requirement.Slot]);
        }
    }
}
