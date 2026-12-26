using System.Collections.ObjectModel;

namespace TerrariaInGameWiki;

public sealed class InventorySnapshotProvider(Func<IEnumerable<(int ItemId,int Stack)>> items,
    Func<string,int?> resolveModItem,Func<long>? milliseconds=null) : IInventorySnapshotProvider
{
    private IReadOnlyDictionary<int,int>? snapshot;
    private long sampledAt;

    public void Invalidate()=>snapshot=null;
    public IReadOnlyDictionary<int,int> Capture()
    {
        long now=milliseconds?.Invoke() ?? Environment.TickCount64;
        if(snapshot is not null && now-sampledAt is >=0 and <500) return snapshot;
        var counts=new Dictionary<int,int>();
        foreach(var (id,stack) in items())
        {
            if(id<=0 || stack<=0) continue;
            counts[id]=(int)Math.Min(int.MaxValue,(long)counts.GetValueOrDefault(id)+stack);
        }
        sampledAt=now;
        return snapshot=new ReadOnlyDictionary<int,int>(counts);
    }
    public int? ResolveItemId(int? itemId,string? modItemFullName)=>
        string.IsNullOrEmpty(modItemFullName) ? itemId : resolveModItem(modItemFullName);
    public int GetOwnedCount(int? itemId,string? modItemFullName=null)
    {
        int? id=ResolveItemId(itemId,modItemFullName);
        return id is >0 ? Capture().GetValueOrDefault(id.Value) : 0;
    }
}
