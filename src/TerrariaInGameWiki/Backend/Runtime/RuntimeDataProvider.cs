using System.Reflection;
using Terraria;
using Terraria.GameContent.Personalities;
using Terraria.ID;
using Terraria.ModLoader;
using ReLogic.Reflection;

namespace TerrariaInGameWiki;

internal sealed class RuntimeDataProvider(RecipeIndex recipes,Action<string> warn) : IRuntimeDataProvider
{
    private static string NameOf(IdDictionary names,int id,string prefix) =>
        names.TryGetName(id,out var name) ? name : $"{prefix} {id}";
    internal static WikiItemCategory Classify(Item item)
    {
        bool hook=item.shoot>ProjectileID.None && item.shoot<Main.projHook.Length && Main.projHook[item.shoot];
        if(item.headSlot>=0 || item.bodySlot>=0 || item.legSlot>=0 || item.accessory ||
           item.wingSlot>0 || item.mountType>MountID.None || hook) return WikiItemCategory.Equipment;
        if(item.pick>0 || item.axe>0 || item.hammer>0 || item.fishingPole>0 || item.tileWand>=0) return WikiItemCategory.Tool;
        if(item.damage>0 && item.ammo==0) return WikiItemCategory.Weapon;
        if(item.consumable && (item.potion || item.buffType>0 || item.healLife>0 || item.healMana>0 || item.ammo>0))
            return WikiItemCategory.Consumable;
        if(item.material) return WikiItemCategory.Material;
        return item.consumable ? WikiItemCategory.Consumable : WikiItemCategory.Other;
    }
    private static WikiEntry Entity(WikiIconKind iconKind,int id,ModType? modType,string title,
        string internalName,WikiEntryKind kind,RuntimeEntitySnapshot data)
    {
        string mod=modType?.Mod.Name ?? "Terraria";
        string key=modType?.FullName ?? id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new WikiEntry {
            Id=$"{iconKind.ToString().ToLowerInvariant()}:{key}",Title=LocalizedLabels.Entity(title,internalName,$"{(modType==null?"":modType.Mod.DisplayName+" · ")}{kind switch {WikiEntryKind.Item=>"物品",WikiEntryKind.Buff=>"增益",WikiEntryKind.Tile=>"物块",_=>"角色"}} #{id}",modType==null,RuntimeNames.Chinese),Kind=kind,SourceMod=mod,
            Aliases=[internalName],PrimaryIcon=new(iconKind,modType is null ? id : null,modType?.FullName,id),
            Source=new(WikiOrigin.RuntimeOnly),RuntimeData=data
        };
    }
    private static List<string> Happiness(PersonalityDatabase? database,int id)
    {
        var result=new List<string>();
        if(database is null || !database.TryGetProfileByNPCID(id,out var profile)) return result;
        foreach(var trait in profile.ShopModifiers)
        {
            if(trait is NPCPreferenceTrait neighbor) result.Add($"{LocalizedLabels.Affection(neighbor.Level.ToString())} · {Lang.GetNPCNameValue(neighbor.NpcId)}");
            if(trait is BiomePreferenceListTrait biomes)
                foreach(var pref in biomes) result.Add($"{LocalizedLabels.Affection(pref.Affection.ToString())} · {RuntimeNames.Biome(pref.Biome.NameKey)}");
        }
        return result;
    }
    public IEnumerable<WikiEntry> Collect()
    {
        var drops=new DropIndex(warn);
        var soldBy=new Dictionary<int,List<WikiShopOffer>>();
        var sells=new Dictionary<int,List<WikiShopOffer>>();
        var seenOffers=new HashSet<(int NpcId,int ItemId)>();
        try
        {
            foreach(var abstractShop in NPCShopDatabase.AllShops)
            {
                if(abstractShop is not NPCShop npcShop || npcShop.NpcType<=0) continue;
                int npcId=npcShop.NpcType;
                foreach(var entry in npcShop.Entries)
                {
                    if(entry.Disabled || entry.Item is not {type:>0} sold) continue;
                    if(!seenOffers.Add((npcId,sold.type))) continue;
                    int price=sold.shopCustomPrice ?? (ContentSamples.ItemsByType.TryGetValue(sold.type,out var sample) ? sample.value : sold.value);
                    var conds=entry.Conditions.Select(c=>RuntimeNames.RecipeCondition(c.Description))
                        .Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().ToList();
                    var offer=new WikiShopOffer(npcId,sold.type,price,conds);
                    RecipeIndex.Add(soldBy,sold.type,offer);
                    RecipeIndex.Add(sells,npcId,offer);
                }
            }
        }
        catch(Exception ex) { warn($"Skipped NPC shop indexing: {ex.Message}"); }

        var shop=Main.ShopHelper;
        var profiles=shop?.GetType().GetField("_database",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(shop) as PersonalityDatabase;
        foreach(var (id,item) in ContentSamples.ItemsByType.Where(pair=>pair.Key>0))
        {
            var mod=item.ModItem;
            var tip=item.ToolTip;
            List<string> lines=tip is null ? [] : Enumerable.Range(0,tip.Lines).Select(tip.GetLine).ToList();
            var data=new ItemRuntimeInfo(id,mod?.Mod.Name ?? "Terraria",item.damage,item.DamageType.DisplayName.Value,
                item.crit,item.useTime,item.knockBack,item.defense,item.rare,item.value,lines,
                recipes.Made.GetValueOrDefault(id) ?? [],recipes.Uses.GetValueOrDefault(id) ?? [],
                recipes.ShimmerFrom.GetValueOrDefault(id) ?? [],recipes.ShimmerTo.TryGetValue(id,out var target)?target:null,
                drops.ByItem.GetValueOrDefault(id) ?? [])
            {
                Category=Classify(item),Accessory=item.accessory,Armor=item.headSlot>=0||item.bodySlot>=0||item.legSlot>=0,
                Station=item.createTile>=TileID.Dirt && recipes.StationIds.Contains(item.createTile),
                OpenedFrom=drops.OpenedFrom.GetValueOrDefault(id) ?? [],
                ContainsLoot=drops.ContainsLoot.GetValueOrDefault(id) ?? [],
                SoldBy=soldBy.GetValueOrDefault(id) ?? []
            };
            yield return Entity(WikiIconKind.Item,id,mod,item.Name,NameOf(ItemID.Search,id,"Item"),WikiEntryKind.Item,new(Item:data));
        }
        foreach(var (id,npc) in ContentSamples.NpcsByNetId.Where(pair=>pair.Key>0))
        {
            var mod=npc.ModNPC;
            var data=new NpcRuntimeInfo(id,mod?.Mod.Name ?? "Terraria",npc.lifeMax,npc.defense,npc.damage,
                npc.knockBackResist,npc.boss,npc.townNPC,drops.ByNpc.GetValueOrDefault(id) ?? [],
                npc.townNPC ? Happiness(profiles,id) : [])
            {
                Sells=sells.GetValueOrDefault(id) ?? []
            };
            yield return Entity(WikiIconKind.Npc,id,mod,Lang.GetNPCNameValue(id),NameOf(NPCID.Search,id,"NPC"),
                npc.boss ? WikiEntryKind.Boss : WikiEntryKind.Npc,new(Npc:data));
        }
        for(int id=1;id<BuffLoader.BuffCount;id++)
        {
            var mod=BuffLoader.GetBuff(id);
            var name=Lang.GetBuffName(id);
            var data=new BuffRuntimeInfo(id,mod?.Mod.Name ?? "Terraria",name,Lang.GetBuffDescription(id),Main.debuff[id]);
            yield return Entity(WikiIconKind.Buff,id,mod,name,NameOf(BuffID.Search,id,"Buff"),WikiEntryKind.Buff,new(Buff:data));
        }
        for(int id=0;id<TileLoader.TileCount;id++)
        {
            var mod=TileLoader.GetTile(id);
            var items=recipes.PlacedBy.GetValueOrDefault(id) ?? [];
            string internalName=NameOf(TileID.Search,id,"Tile");
            string name=recipes.TileNames[id];
            yield return Entity(WikiIconKind.Tile,id,mod,name,internalName,WikiEntryKind.Tile,
                new(Tile:new(id,mod?.Mod.Name ?? "Terraria",items)));
        }
    }
}
