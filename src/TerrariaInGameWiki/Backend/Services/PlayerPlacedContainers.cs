using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.ObjectData;

namespace TerrariaInGameWiki;

public sealed class PlayerPlacedContainers:ModSystem
{
    private const string TagKey="PlayerPlacedContainers";
    private static readonly HashSet<int> placed=[];
    private static readonly Dictionary<Point16,int> pendingPlacements=[],pendingRemovals=[];
    private static int Key(int x,int y)=>(x<<16)|(y&0xffff);
    internal static bool IsPlaced(int x,int y)=>placed.Contains(Key(x,y));
    internal static bool Container(int type)=>TileID.Sets.BasicChest[type] || TileID.Sets.BasicDresser[type];
    internal static bool Candidate(int type)=>Container(type) || type>=TileID.Count && Main.tileFrameImportant[type];

    internal static void Track(int i,int j,int type,bool placing)
    {
        if(!WorldGen.InWorld(i,j,1) || !Main.tile[i,j].HasTile)return;
        var top=TileObjectData.TopLeft(i,j);
        if(!WorldGen.InWorld(top.X,top.Y,1))return;
        if(placing)pendingPlacements[top]=type;
        else if(IsPlaced(top.X,top.Y))pendingRemovals[top]=type;
    }

    private static void ApplyPlacements()
    {
        foreach(var (pt,type) in pendingRemovals)
        {
            var tile=Main.tile[pt.X,pt.Y];
            if(!tile.HasTile || tile.TileType!=type)placed.Remove(Key(pt.X,pt.Y));
        }
        pendingRemovals.Clear();
        foreach(var (pt,type) in pendingPlacements)
        {
            var tile=Main.tile[pt.X,pt.Y];
            if(tile.HasTile && tile.TileType==type && (Container(type) ||
                TileEntity.ByPosition.TryGetValue(pt,out var te) && te is ModTileEntity entity && UniversalModStorageScanner.CanRead(entity)))
                placed.Add(Key(pt.X,pt.Y));
        }
        pendingPlacements.Clear();
    }
    public override void PostUpdateWorld()=>ApplyPlacements();
    private static void Reset(){placed.Clear();pendingPlacements.Clear();pendingRemovals.Clear();}
    public override void OnWorldUnload()=>Reset();
    public override void Unload()=>Reset();
    public override void SaveWorldData(TagCompound tag)
    {
        ApplyPlacements();
        if(placed.Count>0)tag[TagKey]=placed.ToArray();
    }
    public override void LoadWorldData(TagCompound tag)
    {
        Reset();
        if(tag.TryGet(TagKey,out int[] data) && data!=null)placed.UnionWith(data);
    }
}

public sealed class PlayerPlacedContainerTile:GlobalTile
{
    public override void PlaceInWorld(int i,int j,int type,Item item)
    {
        if(PlayerPlacedContainers.Candidate(type))PlayerPlacedContainers.Track(i,j,type,true);
    }
    public override void KillTile(int i,int j,int type,ref bool fail,ref bool effectOnly,ref bool noItem)
    {
        if(!fail && !effectOnly && PlayerPlacedContainers.Candidate(type))PlayerPlacedContainers.Track(i,j,type,false);
    }
}
