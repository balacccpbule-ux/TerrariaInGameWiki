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
        var scan=UniversalModStorageScanner.CapturePersonal(player);
        return scan.Stacks.Select(s=>new BackpackSlot(s.Slot,s.Item.type,
            WikiFacade.Instance?.Repository.ResolveLink(new(ItemId:s.Item.type))?.Title??s.Item.Name,s.Item.stack){
                Source=s.Source,Offered=s.Offered,ShootsArrows=s.Item.useAmmo==Terraria.ID.AmmoID.Arrow,
                IsArrow=s.Item.ammo==Terraria.ID.AmmoID.Arrow}).ToArray();
    }

    internal static int CountOwned(int itemId, IReadOnlyList<int>? alternatives = null)
    {
        return RecipeMaterials.CountAvailable(itemId,alternatives,Counts);
    }

    private static IEnumerable<(int,int)> Slots()
    {
        if(Main.dedServ || Main.gameMenu || Main.LocalPlayer is not { active:true } player) yield break;
        foreach(var pair in UniversalModStorageScanner.CapturePersonal(player).Owned)yield return (pair.Key,pair.Value);
    }
}
