using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal sealed class TerrariaWorkshopHome
{
    private readonly HashSet<(int,int)> anchors=[];
    private readonly Dictionary<(FurnitureBounds,bool),bool> accepted=[];
    internal TerrariaWorkshopHome(Player player)
    {
        if(player.SpawnX>0 && player.SpawnY>0)anchors.Add((player.SpawnX,player.SpawnY));
        foreach(var npc in Main.ActiveNPCs)
            if(HasAssignedHome(npc))anchors.Add((npc.homeTileX,npc.homeTileY));
    }
    internal static bool HasAssignedHome(NPC npc)=>npc.townNPC && !npc.homeless &&
        npc.type is not (NPCID.OldMan or NPCID.TravellingMerchant or NPCID.SkeletonMerchant) &&
        npc.ModNPC?.TownNPCStayingHomeless!=true && npc.homeTileX>0 && npc.homeTileY>0 &&
        WorldGen.InWorld(npc.homeTileX,npc.homeTileY,0);

    internal bool Contains(FurnitureBounds box,bool integrated=false)
    {
        if(!accepted.TryGetValue((box,integrated),out bool home))
        {
            HomeTile Local(int x,int y)
            {
                var tile=Sample(x,y);
                if(integrated && x>=box.X && x<box.X+box.Width && y>=box.Y && y<box.Y+box.Height)
                    tile|=HomeTile.OtherStation;
                return tile;
            }
            accepted[(box,integrated)]=home=WorkshopHome.Contains(box,Local);
        }
        return home;
    }
    private static HomeTile Furniture(int type)=>type switch {
        TileID.WorkBenches or TileID.HeavyWorkBench=>HomeTile.Bench,
        TileID.Furnaces or TileID.AdamantiteForge=>HomeTile.Furnace,
        TileID.Anvils or TileID.MythrilAnvil or TileID.Loom or TileID.Sawmill or TileID.TinkerersWorkbench=>HomeTile.OtherStation,
        TileID.Beds=>HomeTile.Bed,TileID.Chairs or TileID.Benches=>HomeTile.Seat,
        TileID.ClosedDoor or TileID.OpenDoor or TileID.Torches or TileID.Lamps or TileID.Chandeliers or TileID.HangingLanterns=>HomeTile.DomesticFixture,
        _=>HomeTile.None};
    private HomeTile Sample(int x,int y)
    {
        if(!WorldGen.InWorld(x,y,0))return 0;
        var t=Main.tile[x,y];
        if(t.WallType==WallID.None || t.WallType>=Main.wallHouse.Length || !Main.wallHouse[t.WallType])return 0;
        var flags=HomeTile.Wall;
        if(anchors.Contains((x,y)))flags|=HomeTile.Anchor;
        if(!t.HasTile || t.IsActuated)return flags;
        var furniture=Furniture(t.TileType);
        if(furniture==0 && TileLoader.GetTile(t.TileType)?.AdjTiles is {} equivalents)
            foreach(int type in equivalents)
            {
                var match=Furniture(type);
                if(match!=0){furniture=match;break;}
            }
        return flags|furniture;
    }
}
