using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static class TerrariaInventory
{
    private static readonly InventorySnapshotProvider Materials=new(Slots,
        name=>ModContent.TryFind<ModItem>(name,out var modItem) ? modItem.Type : null);
    internal static InventorySnapshotProvider Create()=>Materials;
    internal static IReadOnlyDictionary<int,int> Counts=>WikiFacade.Instance?.PlanningMaterials()??Materials.Capture();
    internal static IReadOnlyList<BackpackSlot>? Backpack()
    {
        if(Main.dedServ || Main.gameMenu || Main.LocalPlayer is not {active:true} player)return null;
        return player.inventory.Take(58).Select((item,index)=>(item,index)).Where(s=>s.item is {IsAir:false} && !WikiFieldNote.IsNote(s.item))
            .Select(s=>new BackpackSlot(s.index+1,s.item.type,WikiFacade.Instance?.Repository.ResolveLink(new(ItemId:s.item.type))?.Title??s.item.Name,s.item.stack){
                ShootsArrows=s.item.useAmmo==Terraria.ID.AmmoID.Arrow,IsArrow=s.item.ammo==Terraria.ID.AmmoID.Arrow}).ToArray();
    }

    internal static int CountOwned(int itemId, IReadOnlyList<int>? alternatives = null)
    {
        return RecipeMaterials.CountAvailable(itemId,alternatives,Counts);
    }

    private static IEnumerable<(int,int)> Slots()
    {
        if(Main.dedServ || Main.gameMenu || Main.LocalPlayer is not { active:true } player) yield break;
        // Slot 58 is Terraria's temporary mouse/held-item slot, outside the inventory grid.
        foreach(var item in player.inventory.Take(58))
            if(item is { IsAir:false } && !WikiFieldNote.IsNote(item)) yield return (item.type,item.stack);
        foreach(var bank in new[]{player.bank,player.bank2,player.bank3,player.bank4})
            foreach(var item in bank.item)
                if(item is { IsAir:false } && !WikiFieldNote.IsNote(item)) yield return (item.type,item.stack);
        var portable=new List<Item>();
        UniversalModStorageScanner.PersonalReferences(player,portable.Add);
        foreach(var item in portable)if(!WikiFieldNote.IsNote(item))yield return (item.type,item.stack);
    }
}
