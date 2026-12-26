using Terraria;
using Terraria.ModLoader;
using System.Reflection;

namespace TerrariaInGameWiki;

// TableForConversionProMax 1.0.0.50. Mod.Call("GetEnergy") gives the SELL price.
// Read the mod's own buy quote and progression checks on the game thread instead.
internal static class ConversionTableBridge
{
    internal const string ModName="TableForConversionProMax";
    private delegate bool Locked(Player player,int id,out string reason);
    private sealed class Access(Type type)
    {
        private Type Need(string name)=>type.Assembly.GetType(ModName+".Systems."+name,true)!;
        internal readonly FieldInfo? Store=type.GetField("StoredItems");
        internal readonly FieldInfo? Learned=type.GetField("accessibleTypes",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        internal readonly FieldInfo? Pending=type.GetField("PendingStoragePage");
        internal Func<Player,ulong>? Balance;
        internal Func<int,Player,ulong>? Buy;
        internal Locked? Blocked;
        internal void Bind()
        {
            Balance??=Need("WorldEnergySystem").GetMethod("GetPlayerEnergy",[typeof(Player)])!.CreateDelegate<Func<Player,ulong>>();
            Buy??=Need("EnergyPricingSystem").GetMethod("GetBuyPrice",[typeof(int),typeof(Player)])!.CreateDelegate<Func<int,Player,ulong>>();
            Blocked??=Need("ConversionSystem").GetMethod("IsItemLocked")!.CreateDelegate<Locked>();
        }
    }
    private static Access? access;
    internal static void Physical(ModPlayer mp,HashSet<Item> seen,Action<Item>? portable,Action<Item>? table)
    {
        if(mp.GetType().FullName!=ModName+".Systems.ConversionPlayer")return;
        var info=access??=new(mp.GetType());
        IEnumerable<Item>? items;
        try{items=info.Store?.GetValue(mp) as IEnumerable<Item>;}
        catch(Exception){return;}
        if(items==null)return;
        foreach(var item in items)
            if(item is {IsAir:false,stack:>0} && seen.Add(item)){portable?.Invoke(item);table?.Invoke(item);}
    }
    internal static ExchangeStock? Capture(Player player)
    {
        if(!ModLoader.HasMod(ModName) || !ModContent.GetInstance<WikiClientConfig>().ShowConversionQuotes)return null;
        try
        {
            foreach(var mp in player.ModPlayers)
            {
                if(mp?.Mod.Name!=ModName || mp.GetType().FullName!=ModName+".Systems.ConversionPlayer")continue;
                var info=access??=new(mp.GetType());
                if(Main.netMode==Terraria.ID.NetmodeID.MultiplayerClient && info.Pending?.GetValue(mp) is int page && page>=0)break;
                if(info.Learned?.GetValue(mp) is not IEnumerable<int> learned)break;
                info.Bind();
                var result=new Dictionary<int,ulong>();
                foreach(int id in learned)
                    if(id>0 && id<ItemLoader.ItemCount)result[id]=info.Blocked!(player,id,out _)?0:info.Buy!(id,player);
                return new(info.Balance!(player),result);
            }
        }
        catch(Exception){ /* Unknown versions must not turn a failed read into stock. */ }
        return new(0,new Dictionary<int,ulong>(),false);
    }
}
