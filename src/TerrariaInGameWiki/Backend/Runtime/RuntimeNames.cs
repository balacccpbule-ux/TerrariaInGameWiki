using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.Map;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static class RuntimeNames
{
    internal static bool Chinese=>Language.ActiveCulture.Name.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
    internal static string Tile(int id,IReadOnlyList<int> items,bool station)
    {
        var mod=TileLoader.GetTile(id);
        TileID.Search.TryGetName(id,out string? key);
        int lookup=!Main.dedServ && MapHelper.tileLookup is {} table && id>=0 && id<table.Length ? MapHelper.TileToLookup(id,0):0;
        var map=lookup>0?Lang.GetMapObjectName(lookup):null;
        return LocalizedLabels.Tile(key??"",id<TileID.Count,station,id,mod?.Mod.DisplayName,Chinese,map,items.Select(Lang.GetItemNameValue));
    }
    internal static string RecipeCondition(LocalizedText text)
    {
        string value=text.Value;
        if(value==text.Key && text.Key.StartsWith("Mods.",StringComparison.Ordinal))
        {
            var parts=text.Key.Split('.');
            if(parts.Length==3)
            {
                var grouped=$"Mods.{parts[1]}.RecipeConditions.{parts[2]}";
                if(Language.Exists(grouped))value=Language.GetTextValue(grouped);
            }
        }
        return LocalizedLabels.Condition(value,text.Key,Chinese,Chinese?"特殊配方条件":"Special Condition");
    }
    internal static string Biome(string key)
    {
        foreach(string candidate in new[]{key,"TownNPCMoodBiomes."+key})
            if(Language.Exists(candidate))return Language.GetTextValue(candidate);
        if(!Chinese)return string.IsNullOrWhiteSpace(key)?"Special Biome":key;
        return key switch {"Forest"=>"森林","Snow"=>"雪原","Desert"=>"沙漠","Hallow"=>"神圣之地","Jungle"=>"丛林",
            "Ocean"=>"海洋","Underground" or "Caverns"=>"地下洞穴","Mushroom"=>"发光蘑菇地",_=>"特殊生物群落"};
    }
}
