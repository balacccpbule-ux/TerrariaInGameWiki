namespace TerrariaInGameWiki;

internal static class LocalizedLabels
{
    private static readonly Dictionary<string,string> Stations=new(StringComparer.Ordinal) {
        ["Anvils"]="铁砧 / 铅砧",["WorkBenches"]="工作台",["Furnaces"]="熔炉",
        ["MythrilAnvil"]="秘银砧 / 山铜砧",["DemonAltar"]="恶魔祭坛 / 猩红祭坛",
        ["AdamantiteForge"]="精金熔炉 / 钛金熔炉",["TinkerersWorkbench"]="工匠作坊",["Bottles"]="放置的瓶子",
        ["HeavyWorkBench"]="重型工作台",["Sawmill"]="锯木机",["Loom"]="织布机",["Kegs"]="酒桶",["Keg"]="酒桶",
        ["Solidifier"]="固化机",["Blendomatic"]="搅拌机",["BlendOMatic"]="搅拌机",["ImbuingStation"]="灌注站",
        ["DyeVat"]="染缸",["CrystalBall"]="水晶球",["Autohammer"]="自动锤炼机",["LunarCraftingStation"]="远古操纵机",
        ["Hellforge"]="地狱熔炉",["AlchemyTable"]="炼药桌",["Sinks"]="水槽",["CookingPots"]="烹饪锅 / 大锅",
        ["Bookcases"]="书架",["Tables"]="桌子",["Chairs"]="椅子",["Campfire"]="篝火",["Extractinator"]="提炼机",
        ["GlassKiln"]="玻璃窑",["BoneWelder"]="骨头焊机",["IceMachine"]="冰雪机",["SkyMill"]="天磨",
        ["HoneyDispenser"]="蜂蜜分配机",["LivingLoom"]="生命木织机",["LihzahrdFurnace"]="丛林蜥蜴熔炉",
        ["SteampunkBoiler"]="蒸汽朋克锅炉",["MeatGrinder"]="绞肉机",["DecayChamber"]="腐变室",
        ["FleshCloningVat"]="血肉克隆台",["PureWaterFountain"]="纯净喷泉"
    };
    public static bool HasHan(string? s)=>s?.Any(c=>c is >= '\u3400' and <= '\u9fff')==true;
    public static string Tile(string key,bool vanilla,bool station,int id,string? mod,bool chinese,
        string? map,IEnumerable<string> placedBy)
    {
        // One map cell or placing item cannot describe both interchangeable workstation styles.
        if(chinese && vanilla && key is ("Anvils" or "MythrilAnvil" or "DemonAltar" or "AdamantiteForge" or
            "CookingPots" or "WorkBenches" or "Furnaces" or "Bottles" or "TinkerersWorkbench"))return Stations[key];
        foreach(var name in placedBy.Prepend(map))
            if(!string.IsNullOrWhiteSpace(name) && (HasHan(name) || !chinese && name!=key && !LooksLikeKey(name)))return name;
        if(vanilla && Stations.TryGetValue(key,out var known))return chinese?known:key;
        return (vanilla?"":mod+" · ")+(chinese?(station?"制作站":"物块"):(station?"Station":"Tile"))+" #"+id;
    }
    public static bool LooksLikeKey(string s)=>s.StartsWith("Mods.",StringComparison.Ordinal) ||
        s.StartsWith("Conditions.",StringComparison.Ordinal) || s.StartsWith("MapObject.",StringComparison.Ordinal) ||
        s.StartsWith("ItemName.",StringComparison.Ordinal) || s.StartsWith("NPCName.",StringComparison.Ordinal) ||
        s.StartsWith("BuffName.",StringComparison.Ordinal) || s.Contains("{$",StringComparison.Ordinal);
    public static string Entity(string? title,string internalName,string fallback,bool vanilla,bool chinese)
    {
        if(string.IsNullOrWhiteSpace(title) || LooksLikeKey(title))return fallback;
        if(!chinese || HasHan(title))return title;
        return title==internalName && (vanilla || title.Skip(1).Any(char.IsUpper) || title.Contains('_'))?fallback:title;
    }
    public static string Condition(string? value,string? key,bool chinese,string fallback)
    {
        if(!string.IsNullOrWhiteSpace(value) && !LooksLikeKey(value) && (!chinese || HasHan(value)))return value;
        var name=key?.Split('.').Last();
        return name switch {
            "NearWater" or "Water"=>chinese?"靠近水":"Near Water", "NearLava" or "Lava"=>chinese?"靠近熔岩":"Near Lava",
            "NearHoney" or "Honey"=>chinese?"靠近蜂蜜":"Near Honey","NearShimmer" or "Shimmer"=>chinese?"靠近微光":"Near Shimmer",
            "InGraveyard" or "InGraveyardBiome" or "Graveyard"=>chinese?"位于墓地":"In Graveyard",
            "IsHardmode"=>chinese?"困难模式":"Hardmode","IsPreHardmode"=>chinese?"困难模式之前":"Pre-Hardmode",
            "NotFromStatue"=>chinese?"非雕像生成":"Not from Statue",
            "IsCrimson"=>chinese?"猩红世界":"Crimson World","IsCorruption"=>chinese?"腐化世界":"Corruption World",
            "IsExpert"=>chinese?"专家或大师模式":"Expert or Master Mode","IsMasterMode"=>chinese?"大师模式":"Master Mode",
            "NotExpert"=>chinese?"非专家及大师模式":"Not Expert/Master","NotMasterMode"=>chinese?"非大师模式":"Not Master Mode",
            "IsPumpkinMoon"=>chinese?"南瓜月期间":"During Pumpkin Moon",
            "DownedAllMechBosses"=>chinese?"已击败全部机械首领":"Defeated All Mech Bosses",
            "DownedPlantera"=>chinese?"已击败世纪之花":"Defeated Plantera",
            "BeatAnyMechBoss"=>chinese?"已击败至少一个机械首领":"Defeated Any Mech Boss",
            "IsChristmas"=>chinese?"圣诞节期间":"During Christmas",
            "PlayerNeedsHealing"=>chinese?"玩家生命值未满":"Player Needs Healing",
            "IsBloodMoonAndNotFromStatue"=>chinese?"血月期间，敌怪非雕像生成":"Blood Moon (Not from Statue)",
            _=>fallback
        };
    }
    public static string Affection(string level)=>level switch {
        "Love"=>WikiL10n.T("最喜欢","Loves"),
        "Like"=>WikiL10n.T("喜欢","Likes"),
        "Dislike"=>WikiL10n.T("不喜欢","Dislikes"),
        "Hate"=>WikiL10n.T("讨厌","Hates"),
        _=>WikiL10n.T("偏好","Preference")};
}
