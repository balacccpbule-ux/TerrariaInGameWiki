using System.Text.Json;
namespace TerrariaInGameWiki;

internal sealed record FieldNotePack(int Schema,string Entry,string Title,string Text,string[] Gear)
{
    internal static FieldNotePack Parse(string json,string expected,Func<string,bool> known)
    {
        if(json.Length>32000)throw new InvalidDataException("Guide exceeds 32 KB");
        var p=JsonSerializer.Deserialize<FieldNotePack>(json);
        if(p is not {Schema:1,Title.Length:>0 and <=160,Text.Length:<=1500,Gear.Length:<=16} ||
            p.Entry!=expected || p.Text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r') ||
            p.Gear.Any(id=>string.IsNullOrWhiteSpace(id)||id.Length>256||!known(id)) ||
            p.Gear.Distinct().Count()!=p.Gear.Length)
            throw new InvalidDataException(WikiUi.T("请核对攻略版本、词条和已安装模组。","Check guide version, entry and installed mods."));
        return p;
    }
}

internal sealed record FieldBook
{
    public string? Goal {get;init;}
    public RoutePriority Priority {get;init;}
    public Dictionary<string,FieldNotePack> Personal {get;init;}=[];
    public Dictionary<string,FieldNotePack> Community {get;init;}=[];
    public bool HideBosses {get;init;}=true;
    internal FieldBook WithNote(FieldNotePack p,bool shared)
    {
        var copy=new Dictionary<string,FieldNotePack>(shared?Community:Personal);
        if(string.IsNullOrWhiteSpace(p.Text)&&p.Gear.Length==0)copy.Remove(p.Entry);else copy[p.Entry]=p;
        return shared ? this with {Community=copy}:this with {Personal=copy};
    }
}

// Follow registered relationships only. A custom script with no registered
// recipe or drop is not evidence that the player cannot obtain the item.
internal static class FieldSources
{
    internal sealed record Path(WikiLinkTarget Source,string Method,int[] Via);
    internal static IEnumerable<Path> Trace(IWikiRepository repo,ItemRuntimeInfo root,int depth=3)
    {
        var work=new Queue<(ItemRuntimeInfo Item,int[] Via)>();
        var seen=new HashSet<int>{root.ItemId};
        work.Enqueue((root,[]));
        var emitted=new HashSet<(WikiLinkTarget,string)>();
        while(work.TryDequeue(out var step)){
            var x=step.Item;
            IEnumerable<Path> Direct(){
                foreach(var d in x.DroppedBy.Where(d=>d.Rate>0))
                    yield return new(new(NpcId:d.NpcId),WikiUi.T("掉落","Drop"),step.Via);
                foreach(var s in x.SoldBy)yield return new(new(NpcId:s.NpcId),WikiUi.T("出售","Vendor"),step.Via);
                foreach(var s in x.OpenedFrom.Where(s=>s.Rate>0))yield return new(new(ItemId:s.ContainerItemId),WikiUi.T("开出","Container"),step.Via);
                foreach(var s in x.ShimmerFrom)yield return new(new(ItemId:s),WikiUi.T("微光","Shimmer"),step.Via);
            }
            foreach(var path in Direct())if(emitted.Add((path.Source,path.Method)))yield return path;
            if(step.Via.Length>=depth)continue;
            foreach(int id in x.CraftedFrom.Where(r=>!r.Recovery).SelectMany(r=>r.Ingredients)
                .SelectMany(g=>g.Alternatives.Prepend(g.ItemId)).Concat(x.OpenedFrom.Select(o=>o.ContainerItemId)).Concat(x.ShimmerFrom)){
                if(seen.Count>=256)break;
                if(seen.Add(id) && repo.ResolveLink(new(ItemId:id))?.RuntimeData?.Item is {} child)
                    work.Enqueue((child,[..step.Via,id]));
            }
        }
    }
}
