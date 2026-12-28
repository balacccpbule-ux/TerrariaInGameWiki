namespace TerrariaInGameWiki;

// Physical stacks are counted once. Whether they are exposed to vanilla crafting
// is separate. A provider with no usable hook contributes an unknown quantity.
internal readonly record struct BagQuantity(int Owned,int Offered,int Unknown)
{
    private static int Sum(int a,int b)=>(int)Math.Min(int.MaxValue,(long)a+b);
    internal BagQuantity Add(int stack,bool? offered)=>stack<=0?this:
        new(Sum(Owned,stack),Sum(Offered,offered==true?stack:0),Sum(Unknown,offered==null?stack:0));
}
internal sealed class CarriedStock
{
    internal const string MainBag="Terraria";
    internal const string BigBag="ImproveGame";
    internal const string Satchel="MyriadSatchel";
    private readonly Dictionary<int,Dictionary<string,BagQuantity>> portable=[];
    private readonly Dictionary<int,int> totals=[];
    private readonly Dictionary<int,int> vanilla=[];
    internal IReadOnlyDictionary<int,int> Totals=>totals;
    internal static string Label(string source)=>source switch{
        BigBag=>WikiUi.T("大背包","Big Bag"),
        Satchel=>WikiUi.T("万象行囊","Myriad Satchel"),
        "AfireSatchel"=>WikiUi.T("随身行囊","Field Satchel"),
        MainBag=>WikiUi.T("背包","Inventory"),
        _=>source
    };
    internal void Add(string source,int id,int stack,bool? offered)
    {
        if(id<=0 || stack<=0)return;
        totals[id]=(int)Math.Min(int.MaxValue,(long)totals.GetValueOrDefault(id)+stack);
        if(source==MainBag){
            vanilla[id]=(int)Math.Min(int.MaxValue,(long)vanilla.GetValueOrDefault(id)+stack);
            return;
        }
        if(!portable.TryGetValue(id,out var groups))portable[id]=groups=new(StringComparer.Ordinal);
        groups[source]=groups.GetValueOrDefault(source).Add(stack,offered);
    }
    internal bool HasExtra(int id)=>portable.ContainsKey(id);
    internal IReadOnlyDictionary<string,BagQuantity>? Sources(int id)=>portable.GetValueOrDefault(id);
    internal int InventoryOnly(int id)=>vanilla.GetValueOrDefault(id);
    internal int? Available(int id)
    {
        if(!portable.TryGetValue(id,out var groups))return totals.GetValueOrDefault(id);
        if(groups.Values.Any(v=>v.Unknown>0))return null;
        return (int)Math.Min(int.MaxValue,InventoryOnly(id)+groups.Values.Sum(v=>(long)v.Offered));
    }
    internal bool SameBags(CarriedStock? other)=>ReferenceEquals(this,other) ||
        other!=null && portable.Count==other.portable.Count && portable.All(pair=>
            other.portable.TryGetValue(pair.Key,out var group) && group.Count==pair.Value.Count &&
            pair.Value.All(q=>group.TryGetValue(q.Key,out var qty)&&qty==q.Value));
}
