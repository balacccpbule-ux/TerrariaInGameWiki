using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

/// <summary>
/// Zero-dependency universal storage mod scanner for tModLoader.
/// Automatically discovers items stored in:
/// 1) ModTileEntity containers (e.g. MagicStorage TEStorageHeart, StorageDrawers, modded vaults/chests)
/// 2) ModPlayer portable bags/banks (e.g. ImproveGame BigBag, PortableStorage, VacuumBags)
/// Uses per-Type cached reflection and ReferenceEqualityComparer item deduplication
/// so items are never double-counted and frame overhead stays negligible.
/// </summary>
internal static class UniversalModStorageScanner
{
    private sealed class TypeAccessor
    {
        public MethodInfo? GetItemsMethod;
        public MemberInfo[] ItemContainerMembers = [];
        public MethodInfo? AggregatedUnits;
    }

    private static readonly Dictionary<Type, TypeAccessor> AccessorCache = [];
    private static readonly string[] IgnoredMemberTokens =
    [
        "hover", "mouse", "trash", "held", "cursor", "equip", "armor", "vanity", "dye",
        "temp", "preview", "dummy", "ghost", "fake", "visual", "render", "ui", "recipe",
        "craft", "result", "ingredient", "sample", "icon", "old", "prev", "last", "backup"
    ];

    private static bool ShouldSkipMemberName(string name)
    {
        string lower = name.ToLowerInvariant();
        for (int i = 0; i < IgnoredMemberTokens.Length; i++)
        {
            if (lower.Contains(IgnoredMemberTokens[i], StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool IsItemContainerType(Type t)
    {
        if (t == typeof(Item[]) || t == typeof(Chest) || t == typeof(List<Item>))
            return true;
        if (t.IsGenericType)
        {
            Type def = t.GetGenericTypeDefinition();
            if (def == typeof(IList<>) || def == typeof(IReadOnlyList<>) || def == typeof(ICollection<>))
                return t.GetGenericArguments()[0] == typeof(Item);
        }
        return false;
    }

    private static TypeAccessor GetAccessor(Type type)
    {
        if (AccessorCache.TryGetValue(type, out TypeAccessor? cached))
            return cached;

        var acc=new TypeAccessor();
        if(type.FullName=="MagicStorage.Components.TEStorageHeart")
            acc.AggregatedUnits=type.GetMethod("GetStorageUnits",Type.EmptyTypes);

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // 1. Prefer well-known parameterless item-enumeration methods (e.g. MagicStorage TEStorageHeart.GetStoredItems())
        foreach (string methodName in new[] { "GetStoredItems", "GetItems", "EnumerateItems" })
        {
            MethodInfo? m = type.GetMethods(flags).FirstOrDefault(m=>m.Name==methodName && !m.ContainsGenericParameters &&
                m.GetParameters().Length==0 && typeof(IEnumerable<Item>).IsAssignableFrom(m.ReturnType));
            if (m is not null)
            {
                acc.GetItemsMethod = m;
                break;
            }
        }

        // 2. Fallback: inspect Item[] / List<Item> / Chest fields & properties
        var members = new List<MemberInfo>();
        foreach (FieldInfo f in type.GetFields(flags))
        {
            if (f.IsStatic || f.Name.StartsWith('<')) continue;
            if (ShouldSkipMemberName(f.Name)) continue;
            if (IsItemContainerType(f.FieldType))
                members.Add(f);
        }
        foreach (PropertyInfo p in type.GetProperties(flags))
        {
            if (!p.CanRead || p.GetIndexParameters().Length != 0) continue;
            if (ShouldSkipMemberName(p.Name)) continue;
            if (IsItemContainerType(p.PropertyType))
                members.Add(p);
        }

        acc.ItemContainerMembers = [.. members];
        AccessorCache[type] = acc;
        return acc;
    }

    private static bool ExtractItemsFromObject(object instance, TypeAccessor acc, HashSet<Item> seenRefs, Action<Item> onItem)
    {
        try
        {
            if (acc.GetItemsMethod is not null)
            {
                if(acc.GetItemsMethod.Invoke(instance,null) is not IEnumerable<Item> seq)return false;
                foreach(var item in seq)
                    if(item is {IsAir:false,type:>0,stack:>0} && seenRefs.Add(item))onItem(item);
                return true;
            }

            foreach (MemberInfo m in acc.ItemContainerMembers)
            {
                object? val = null;
                try
                {
                    val = m switch
                    {
                        FieldInfo f => f.GetValue(instance),
                        PropertyInfo p => p.GetValue(instance),
                        _ => null
                    };
                }
                catch { continue; }

                if (val is null) continue;
                if (val is Chest chest && chest.item is not null)
                {
                    foreach (Item item in chest.item)
                    {
                        if (item is { IsAir: false, type: > 0, stack: > 0 } && seenRefs.Add(item))
                            onItem(item);
                    }
                }
                else if (val is IEnumerable<Item> items)
                {
                    foreach (Item item in items)
                    {
                        if (item is { IsAir: false, type: > 0, stack: > 0 } && seenRefs.Add(item))
                            onItem(item);
                    }
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static HashSet<Item> PersonalReferences(Player player,Action<Item>? portable=null,Action<Item>? table=null)
    {
        var seen=new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach(var item in player.inventory.Take(58))
            if(item is {IsAir:false})seen.Add(item);
        foreach(var bank in new[]{player.bank,player.bank2,player.bank3,player.bank4})
            if(bank?.item!=null)foreach(var item in bank.item)if(item is {IsAir:false})seen.Add(item);
        foreach(var mp in player.ModPlayers)
        {
            if(mp?.Mod==null || mp.Mod.Name is "TerrariaInGameWiki" or "MagicStorage")continue;
            if(mp.Mod.Name==ConversionTableBridge.ModName){ConversionTableBridge.Physical(mp,seen,portable,table);continue;}
            ExtractItemsFromObject(mp,GetAccessor(mp.GetType()),seen,portable??(static _=>{}));
        }
        return seen;
    }

    // Only the active, accessible network can be considered on a multiplayer client.
    // Never query the server, change the current access point or cache a player's access.
    internal static ModTileEntity? OpenHeart(Player player)
    {
        foreach(var mp in player.ModPlayers)
        {
            if(mp?.GetType().FullName!="MagicStorage.StoragePlayer")continue;
            try
            {
                if(mp.GetType().GetMethod("CanAccessCurrentNetwork",Type.EmptyTypes)?.Invoke(mp,null) is true &&
                    mp.GetType().GetMethod("GetStorageHeart",Type.EmptyTypes)?.Invoke(mp,null) is ModTileEntity heart &&
                    Allowed(heart))return heart;
            }
            catch(Exception){return null;}
        }
        return null;
    }
    private static bool Allowed(ModTileEntity entity)
    {
        try
        {
            var method=entity.GetType().GetMethod("CanLocalClientAccess",Type.EmptyTypes);
            if(method==null)return entity.Mod?.Name!="MagicStorage";
            return method.Invoke(entity,null) is true;
        }
        catch(Exception){return false;}
    }

    internal static bool CanRead(ModTileEntity entity)
    {
        var acc=GetAccessor(entity.GetType());
        return acc.GetItemsMethod!=null || acc.ItemContainerMembers.Length!=0;
    }

    internal sealed record WorldStore(int Id,ModTileEntity Entity,FurnitureBounds Bounds,bool IsIntegratedHub,bool PlayerPlaced);
    internal static IEnumerable<WorldStore> WorldStores(FurnitureBounds playerTile,bool worldwide,ModTileEntity? open)
    {
        if(open!=null)yield return new(open.ID,open,new(open.Position.X,open.Position.Y,2,2),true,false);
        if(Main.netMode!=Terraria.ID.NetmodeID.SinglePlayer)yield break;
        foreach(var (id,te) in TileEntity.ByID)
        {
            if(te is not ModTileEntity mte || !WorldGen.InWorld(te.Position.X,te.Position.Y,0))continue;
            if(ReferenceEquals(open,mte))continue;
            // A unit (including creative storage) is never a second, independent chest.
            if(mte.Mod?.Name=="MagicStorage" && mte.GetType().FullName!="MagicStorage.Components.TEStorageHeart")continue;
            bool placed=PlayerPlacedContainers.IsPlaced(te.Position.X,te.Position.Y);
            var t=Main.tile[te.Position.X,te.Position.Y];
            if(!t.HasTile || t.IsActuated)continue;
            if(Terraria.ID.TileID.Sets.BasicChest[t.TileType] || Terraria.ID.TileID.Sets.BasicDresser[t.TileType])continue;
            var data=Terraria.ObjectData.TileObjectData.GetTileData(t);
            var bounds=new FurnitureBounds(te.Position.X,te.Position.Y,data?.Width??2,data?.Height??2);
            if(!worldwide && (Math.Abs(bounds.CenterX2-playerTile.CenterX2)>=120 || Math.Abs(bounds.CenterY2-playerTile.CenterY2)>=120))continue;
            var acc=GetAccessor(mte.GetType());
            if(acc.AggregatedUnits!=null || acc.GetItemsMethod!=null || acc.ItemContainerMembers.Length!=0)yield return new(id,mte,bounds,acc.AggregatedUnits!=null && mte.Mod?.Name=="MagicStorage",placed);
        }
    }

    internal static IEnumerable<WorkshopChest> WorldContents(IEnumerable<WorldStore> sources,HashSet<Item> seen,Action incomplete)
    {
        var hubs=new HashSet<ModTileEntity>(ReferenceEqualityComparer.Instance);
        var covered=new HashSet<ModTileEntity>(ReferenceEqualityComparer.Instance);
        foreach(var store in sources)
        {
            var entity=store.Entity;
            if(!hubs.Add(entity))continue;
            if(!TileEntity.ByID.TryGetValue(store.Id,out var live) || !ReferenceEquals(live,entity) ||
                (Main.netMode!=Terraria.ID.NetmodeID.SinglePlayer && !ReferenceEquals(OpenHeart(Main.LocalPlayer),entity)) ||
                !Allowed(entity)){incomplete();continue;}
            var acc=GetAccessor(entity.GetType());
            var items=new List<ChestMaterial>();
            void Add(Item item)=>items.Add(new(item.type,WikiFacade.Instance?.Repository.ResolveLink(new(ItemId:item.type))?.Title??item.Name,item.stack));
            if(entity.Mod?.Name=="MagicStorage")
            {
                // Read real linked storage units once, including remote links. Crafting slots,
                // infinite/creative providers and the UI's sorted item copies are not inventory.
                try
                {
                    if(acc.AggregatedUnits?.Invoke(entity,null) is not IEnumerable units){incomplete();continue;}
                    foreach(var unit in units.OfType<ModTileEntity>())
                    {
                        if(!covered.Add(unit))continue;
                        if(unit.GetType().FullName!="MagicStorage.Components.TEStorageUnit" ||
                            !TileEntity.ByID.TryGetValue(unit.ID,out var current) || !ReferenceEquals(unit,current) ||
                            !Allowed(unit) || !ExtractItemsFromObject(unit,GetAccessor(unit.GetType()),seen,Add))
                            incomplete();
                    }
                }
                catch(Exception){incomplete();}
            }
            else if(!ExtractItemsFromObject(entity,acc,seen,Add))incomplete();
            if(items.Count>0 || store.IsIntegratedHub)yield return new(store.Bounds,items,entity.Mod?.Name);
        }
    }
}
