using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace TerrariaInGameWiki;

internal sealed class TerrariaWorkshopStorage
{
    private readonly Dictionary<int,int[]> stationTypes=[];
    internal TerrariaWorkshopStorage(IReadOnlySet<int> requiredTiles)
    {
        for(int type=0;type<TileLoader.TileCount;type++)
        {
            // Equivalences used by Player.AdjTiles, plus registered ModTile equivalents.
            int[] vanilla=type switch {
                TileID.Hellforge or TileID.GlassKiln=>[TileID.Furnaces],
                TileID.AdamantiteForge=>[TileID.Furnaces,TileID.Hellforge],
                TileID.MythrilAnvil=>[TileID.Anvils],
                TileID.BewitchingTable or TileID.Tables2 or TileID.PicnicTable=>[TileID.Tables],
                TileID.AlchemyTable=>[TileID.Bottles,TileID.Tables],_=>[]};
            var stations=vanilla.Concat(TileLoader.GetTile(type)?.AdjTiles??[]).Prepend(type).Where(requiredTiles.Contains).Distinct().ToArray();
            if(stations.Length>0)stationTypes[type]=stations;
        }
    }

    private static FurnitureBounds BoundsAt(int x,int y)
    {
        var data=TileObjectData.GetTileData(Main.tile[x,y]);
        var top=TileObjectData.TopLeft(x,y);
        return new(top.X,top.Y,data?.Width??1,data?.Height??1);
    }

    // Only inspect chunks near a relevant chest or the player. A shared chunk is visited once
    // per request; furniture and chest contents are read fresh on the game thread.
    private WorkshopStation[] ScanChunk(int bx,int by)
    {
        var stations=new Dictionary<FurnitureBounds,WorkshopStation>();
        for(int x=bx*16;x<Math.Min(Main.maxTilesX,(bx+1)*16);x++)
            for(int y=by*16;y<Math.Min(Main.maxTilesY,(by+1)*16);y++)
            {
                var tile=Main.tile[x,y];
                if(!tile.HasTile || tile.IsActuated || !stationTypes.TryGetValue(tile.TileType,out var craftsAt))continue;
                var bounds=BoundsAt(x,y);
                stations.TryAdd(bounds,new(bounds,tile.TileType,craftsAt));
            }
        return stations.Values.ToArray();
    }

    private static IEnumerable<(int Index,FurnitureBounds Bounds,Chest Container)> Chests(Player player,bool multiplayer,FurnitureBounds playerTile,bool worldwide)
    {
        for(int index=0;index<Main.chest.Length;index++)
        {
            if(multiplayer && index!=player.chest)continue;
            if(Main.chest[index] is not {} chest || !WorldGen.InWorld(chest.x,chest.y,0))continue;
            var tile=Main.tile[chest.x,chest.y];
            if(!tile.HasTile || !(TileID.Sets.BasicChest[tile.TileType] || TileID.Sets.BasicDresser[tile.TileType]))continue;
            var bounds=BoundsAt(chest.x,chest.y);
            if(!worldwide && (Math.Abs(bounds.CenterX2-playerTile.CenterX2)>=120 || Math.Abs(bounds.CenterY2-playerTile.CenterY2)>=120))continue;
            if(Chest.IsLocked(chest.x,chest.y))continue;
            yield return (index,bounds,chest);
        }
    }

    internal WorkstationStorage Capture(bool combineBases)
    {
        var result=WorkstationStorage.Unavailable;
        foreach(var _ in Scan(combineBases,s=>result=s)){}
        return result;
    }
    internal async System.Threading.Tasks.Task<WorkstationStorage> CaptureAsync(bool combineBases,AgentDispatcher dispatcher,System.Threading.CancellationToken token)
    {
        var result=WorkstationStorage.Unavailable;
        using var scan=Scan(combineBases,s=>result=s).GetEnumerator();
        while(await dispatcher.Run(()=>{
            var start=System.Diagnostics.Stopwatch.GetTimestamp();
            do
            {
                token.ThrowIfCancellationRequested();
                if(!scan.MoveNext())return false;
            }while(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds<1.5);
            return true;
        },token,nextFrame:true).ConfigureAwait(false)){}
        return result;
    }
    private IEnumerable<int> Scan(bool combineBases,Action<WorkstationStorage> complete)
    {
        if(Main.gameMenu || Main.dedServ || Main.LocalPlayer is not {active:true} player){complete(WorkstationStorage.Unavailable);yield break;}
        var playerTile=new FurnitureBounds((int)(player.Center.X/16),(int)(player.Center.Y/16),1,1);
        bool multiplayer=Main.netMode==NetmodeID.MultiplayerClient;
        bool worldwide=combineBases && !multiplayer;
        var chests=Chests(player,multiplayer,playerTile,worldwide).ToArray();
        var open=UniversalModStorageScanner.OpenHeart(player);
        var stores=UniversalModStorageScanner.WorldStores(playerTile,worldwide,open).ToArray();
        var targets=worldwide?chests.Select(c=>c.Bounds).Concat(stores.Select(s=>s.Bounds)).Append(playerTile):[playerTile];
        var chunks=new Dictionary<(int,int),WorkshopStation[]>();
        var found=new Dictionary<FurnitureBounds,WorkshopStation>();
        int visited=0;
        foreach(var target in targets)
        {
            int cx=target.CenterX2/2,cy=target.CenterY2/2;
            for(int bx=Math.Max(0,cx-31)/16;bx<=Math.Min(Main.maxTilesX-1,cx+31)/16;bx++)
                for(int by=Math.Max(0,cy-31)/16;by<=Math.Min(Main.maxTilesY-1,cy+31)/16;by++)
                {
                    if(!chunks.TryGetValue((bx,by),out var stations))chunks[(bx,by)]=stations=ScanChunk(bx,by);
                    if((++visited&3)==0)yield return 0;
                    foreach(var station in stations)
                        if(station.Bounds.Covers(target))found.TryAdd(station.Bounds,station);
                }
        }
        var stationsFound=found.Values.ToArray();
        var inRange=WorkstationStorage.InStationRange(stationsFound);
        var home=new TerrariaWorkshopHome(player);
        bool EligibleNative(FurnitureBounds b)=>inRange(b) && (PlayerPlacedContainers.IsPlaced(b.X,b.Y) || home.Contains(b));
        bool EligibleModStore(UniversalModStorageScanner.WorldStore s)
        {
            if(ReferenceEquals(open,s.Entity))return true;
            if(multiplayer)return false;
            // Storage hearts are player-built, including in older saves without placement history.
            if(s.IsIntegratedHub)return worldwide || playerTile.Covers(s.Bounds) || inRange(s.Bounds);
            return inRange(s.Bounds) && (s.PlayerPlaced || home.Contains(s.Bounds));
        }
        var acceptedModStores=new List<UniversalModStorageScanner.WorldStore>();
        foreach(var store in stores)
        {
            if(EligibleModStore(store))acceptedModStores.Add(store);
            yield return 0;
        }
        var acceptedChests=new List<(int Index,FurnitureBounds Bounds,Chest Container)>();
        foreach(var chest in chests)
        {
            if(EligibleNative(chest.Bounds))acceptedChests.Add(chest);
            yield return 0;
        }
        // Geometry can span frames. Take all quantities in the same game-thread update so a
        // transfer cannot show up in both an older chest snapshot and a newer backpack.
        var backpack=new Dictionary<int,int>();
        var physical=new Dictionary<int,int>();
        static void Record(Dictionary<int,int> dest,Item it)=>dest[it.type]=(int)Math.Min(int.MaxValue,(long)dest.GetValueOrDefault(it.type)+it.stack);
        foreach(var it in player.inventory.Take(58))if(it is {IsAir:false})Record(backpack,it);
        var seen=UniversalModStorageScanner.PersonalReferences(player,table:it=>Record(physical,it));
        var personal=new Dictionary<int,int>();
        foreach(var item in seen)
            personal[item.type]=(int)Math.Min(int.MaxValue,(long)personal.GetValueOrDefault(item.type)+item.stack);
        var inventories=new List<WorkshopChest>();
        bool incomplete=multiplayer;
        foreach(var chest in acceptedChests)
        {
            // A multiplayer chest may have closed while this scan yielded.
            bool present=ReferenceEquals(Main.chest[chest.Index],chest.Container) && (!multiplayer || player.chest==chest.Index);
            if(present && !Chest.IsLocked(chest.Container.x,chest.Container.y))
                inventories.Add(new(chest.Bounds,chest.Container.item.Where(i=>i is {IsAir:false} && seen.Add(i))
                    .Select(i=>new ChestMaterial(i.type,WikiFacade.Instance?.Repository.ResolveLink(new(ItemId:i.type))?.Title??i.Name,i.stack)),TileLoader.GetTile(Main.tile[chest.Container.x,chest.Container.y].TileType)?.Mod.Name));
        }
        inventories.AddRange(UniversalModStorageScanner.WorldContents(acceptedModStores,seen,()=>incomplete=true));
        string coverage=multiplayer?"多人：仅当前打开且已同步的合格箱子或有权访问的魔法存储，其他仓储未知":
            worldwide?"单人：跨基地工作区与可访问的储存核心，制作时可能需要搬运":
            "单人：工作站周围家园箱、附近 60×60 格或已打开的可访问储存核心，个人储物单列";
        if(incomplete && !multiplayer)coverage+="。部分仓储无权访问或未能读取，总量未知";
        var snapshot=WorkstationStorage.Collect(coverage,stationsFound,inventories,_=>true);
        complete(snapshot with { PersonalAtCapture=personal,Backpack=backpack,TablePhysical=physical,
            Table=ConversionTableBridge.Capture(player),
            MagicHearts=ModLoader.HasMod("MagicStorage")?inventories.Count(x=>x.Source=="MagicStorage"):null,
            Scope=!incomplete?ChestCoverage.Complete:snapshot.ChestCount>0?ChestCoverage.OpenOnly:ChestCoverage.Unobserved });
    }
}
