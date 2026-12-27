using System.Collections;
using System.Reflection;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static partial class UniversalModStorageScanner
{
    internal readonly record struct CarriedStack(Item Item,string Source,int Slot,bool? Offered);
    // Game-thread only. Only the counts and BackpackSlot projections leave the capture.
    internal sealed class PersonalScan
    {
        internal readonly HashSet<Item> Seen=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<int,int> Owned=[];
        internal readonly Dictionary<int,int> Table=[];
        internal readonly CarriedStock Bags=new();
        internal readonly List<CarriedStack> Stacks=[];
        internal bool Incomplete;
        static void Add(Dictionary<int,int> counts,Item item)=>
            counts[item.type]=(int)Math.Min(int.MaxValue,(long)counts.GetValueOrDefault(item.type)+item.stack);
        internal void Record(Item item,string? source=null,int slot=0,bool? offered=null)
        {
            if(!Real(item))return;
            Add(Owned,item);
            if(source==null)return;
            if(source==ConversionTableBridge.ModName){Add(Table,item);return;}
            Bags.Add(source,item.type,item.stack,offered);
            Stacks.Add(new(item,source,slot,offered));
        }
    }

    private static bool IsPortableName(string name)=>name.Contains("Bag",StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Backpack",StringComparison.OrdinalIgnoreCase) || name.Contains("Satchel",StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Pouch",StringComparison.OrdinalIgnoreCase) || name.Contains("PortableStorage",StringComparison.OrdinalIgnoreCase) ||
        name.Contains("ExtraInventory",StringComparison.OrdinalIgnoreCase) || name.Contains("SuperVault",StringComparison.OrdinalIgnoreCase);
    private static bool Real(Item? item)=>item is {IsAir:false,type:>0,stack:>0} && item.type<ItemLoader.ItemCount && !WikiFieldNote.IsNote(item);
    private const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private sealed record SatchelAccess(PropertyInfo Entries,MemberInfo Parts,MethodInfo? Carrying);
    private static SatchelAccess? satchel;
    private static FieldInfo? vault;
    [ThreadStatic] private static bool reading;

    private static IEnumerable<Item> SatchelItems(ModPlayer mp)
    {
        // MyriadSatchel 0.2.x: the row and its preview are not stacks.
        // Count only live Parts. Do not include a row currently on the cursor.
        var type=mp.GetType();
        if(satchel==null || satchel.Entries.DeclaringType!=type){
            var entries=type.GetProperty("Entries",Instance)??throw new MissingMemberException("Entries");
            var row=entries.PropertyType.GetGenericArguments().Single();
            var parts=(MemberInfo?)row.GetField("Parts",Instance)??row.GetProperty("Parts",Instance)??throw new MissingMemberException("Parts");
            satchel=new(entries,parts,type.GetMethod("Carrying",Instance,null,[row],null));
        }
        var api=satchel;
        if(api.Entries.GetValue(mp) is not IEnumerable rows)yield break;
        foreach(var row in rows){
            if(row==null || api.Carrying?.Invoke(mp,[row]) is true)continue;
            var items=api.Parts is FieldInfo f?f.GetValue(row):((PropertyInfo)api.Parts).GetValue(row);
            if(items is IEnumerable<Item> parts)foreach(var item in parts)yield return item;
        }
    }

    private static Item[] BigBagItems(ModPlayer mp)
    {
        if(vault?.DeclaringType!=mp.GetType())vault=mp.GetType().GetField("SuperVault",Instance);
        return vault?.GetValue(mp) as Item[]??throw new MissingMemberException("SuperVault");
    }

    // Read the current recipe contribution. Never run the returned consumption
    // callback. A material list is a second view, not a second set of owned items.
    private static HashSet<Item>? Offered(ModPlayer mp,TypeAccessor acc)
    {
        if(!acc.HasCraftHook)return null;
        try{
            var result=new HashSet<Item>(ReferenceEqualityComparer.Instance);
            var items=mp.AddMaterialsForCrafting(out _);
            if(items!=null)foreach(var item in items)if(Real(item))result.Add(item);
            return result;
        }catch(Exception){return null;}
    }

    private static void ReadStorage(ModPlayer mp,PersonalScan scan)
    {
        string mod=mp.Mod.Name;
        if(mod is "TerrariaInGameWiki" or "MagicStorage")return;
        if(mod==ConversionTableBridge.ModName){
            ConversionTableBridge.Physical(mp,scan.Seen,null,it=>scan.Record(it,mod));
            return;
        }
        var type=mp.GetType();
        var acc=GetAccessor(type);
        bool big=mod==CarriedStock.BigBag && type.FullName=="ImproveGame.Common.ModPlayers.DataPlayer";
        bool grouped=mod==CarriedStock.Satchel && type.FullName=="MyriadSatchel.SatchelPlayer";
        if(!big && !grouped && acc.ItemContainerMembers.Length==0 && acc.GetItemsMethod==null &&
            !(acc.HasCraftHook && acc.BagLike))return;
        if(big || grouped){
            var offered=Offered(mp,acc);
            IEnumerable<Item> stacks=big?BigBagItems(mp):SatchelItems(mp);
            foreach(var item in stacks)
                if(Real(item)&&scan.Seen.Add(item))scan.Record(item,mod,offered:offered?.Contains(item));
            return;
        }
        // Keep non-bag personal stores in planning, outside the AI backpack scope.
        // For a hook-only bag, accept its exposed materials once. Do not union
        // estimates or copies from hooks with a physical container view.
        var craft=Offered(mp,acc);
        if(acc.ItemContainerMembers.Length==0 && acc.GetItemsMethod==null){
            if(craft!=null)foreach(var item in craft)
                if(scan.Seen.Add(item))scan.Record(item,mod,offered:true);
            return;
        }
        if(!ExtractItemsFromObject(mp,acc,scan.Seen,it=>{
            bool? available=craft?.Contains(it);
            scan.Record(it,acc.BagLike || available==true?mod:null,offered:available);
        }))
            scan.Incomplete=true;
    }

    internal static PersonalScan CapturePersonal(Player player)
    {
        var scan=new PersonalScan();
        for(int i=0;i<Math.Min(58,player.inventory.Length);i++){
            var item=player.inventory[i];
            if(Real(item)&&scan.Seen.Add(item))scan.Record(item,CarriedStock.MainBag,i+1,true);
        }
        foreach(var bank in new[]{player.bank,player.bank2,player.bank3,player.bank4})
            if(bank?.item!=null)foreach(var item in bank.item)
                if(Real(item)&&scan.Seen.Add(item))scan.Record(item);
        if(reading){scan.Incomplete=true;return scan;}
        reading=true;
        try{
            // Keep the original owner when another mod also exposes a stack.
            for(int pass=0;pass<2;pass++){
                foreach(var mp in player.ModPlayers){
                    if(mp?.Mod==null)continue;
                    bool known=mp.Mod.Name is CarriedStock.BigBag or CarriedStock.Satchel or ConversionTableBridge.ModName;
                    if(known!=(pass==0))continue;
                    try{ReadStorage(mp,scan);}
                    catch(Exception){scan.Incomplete=true;}
                }
            }
        }finally{reading=false;}
        return scan;
    }
}
