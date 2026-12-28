namespace TerrariaInGameWiki;

// Half-tile units preserve the physical centre of even- and odd-sized furniture.
internal readonly record struct FurnitureBounds(int X,int Y,int Width,int Height)
{
    internal int CenterX2=>2*X+Width;
    internal int CenterY2=>2*Y+Height;
    internal bool Covers(FurnitureBounds target)
    {
        int dx=target.CenterX2-CenterX2,dy=target.CenterY2-CenterY2;
        return dx is >=-60 and <60 && dy is >=-60 and <60;
    }
}
internal sealed record WorkshopStation(FurnitureBounds Bounds,int Type,int[] CraftsAt);
internal sealed record ChestMaterial(int Id,string Name,int Count);
internal sealed record WorkshopChest(FurnitureBounds Bounds,IEnumerable<ChestMaterial> Items,string? Source=null);
internal enum ChestCoverage { Complete, Unobserved, OpenOnly, Scanning }

internal sealed class KnownMaterialCounts(Dictionary<int,int> counts,ChestCoverage coverage)
    : System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(counts)
{
    internal WorkstationStorage? Breakdown {get;init;}
    internal ChestCoverage Coverage {get;}=coverage;
    internal static KnownMaterialCounts DuringScan(IReadOnlyDictionary<int,int> personal)=>
        new(new Dictionary<int,int>(personal),ChestCoverage.Scanning);
    internal static ChestCoverage Scope(IReadOnlyDictionary<int,int> stock)=>
        stock is KnownMaterialCounts known?known.Coverage:ChestCoverage.Complete;
    internal static string DisplayLabel(ChestCoverage scope)=>scope switch {
        ChestCoverage.Scanning=>WikiUi.T("正在盘点","Checking storage"),
        ChestCoverage.Unobserved=>WikiUi.T("箱存未知","Storage unknown"),
        ChestCoverage.OpenOnly=>WikiUi.T("其他箱存未知","Other storage unknown"),_=>""};
    internal static string Label(ChestCoverage scope)=>scope switch {
        ChestCoverage.Scanning=>"正在盘点",ChestCoverage.Unobserved=>"箱存未知",ChestCoverage.OpenOnly=>"其他箱存未知",_=>""};
}

internal sealed partial record WorkstationStorage(string Coverage,IReadOnlyList<WorkshopStation> Stations,int ChestCount,
    IReadOnlyDictionary<int,ChestMaterial> Items)
{
    internal IReadOnlyDictionary<string,Dictionary<int,int>> ModStock {get;init;}=new Dictionary<string,Dictionary<int,int>>();
    internal Dictionary<string,int> SourcesFor(int id)=>ModStock.Where(p=>p.Value.ContainsKey(id)).ToDictionary(p=>p.Key,p=>p.Value[id]);
    internal ChestCoverage Scope {get;init;}=ChestCoverage.Complete;
    internal IReadOnlyDictionary<int,int>? PersonalAtCapture {get;init;}
    internal static readonly WorkstationStorage Unavailable=new("当前无法读取世界箱子",[],0,new Dictionary<int,ChestMaterial>()){Scope=ChestCoverage.Unobserved};

    internal static Func<FurnitureBounds,bool> InStationRange(IReadOnlyList<WorkshopStation> stations)
    {
        var buckets=stations.ToLookup(s=>(s.Bounds.CenterX2/120,s.Bounds.CenterY2/120));
        bool InRange(FurnitureBounds chest)
        {
            int bx=chest.CenterX2/120,by=chest.CenterY2/120;
            for(int x=bx-1;x<=bx+1;x++)
                for(int y=by-1;y<=by+1;y++)
                    if(buckets[(x,y)].Any(s=>s.Bounds.Covers(chest)))return true;
            return false;
        }
        return InRange;
    }
    internal static void AddItems(Dictionary<int,ChestMaterial> items,IEnumerable<ChestMaterial> contents)
    {
        foreach(var item in contents)
        {
            if(item.Id<=0 || item.Count<=0)continue;
            int existing=items.GetValueOrDefault(item.Id)?.Count??0;
            items[item.Id]=item with {Count=(int)Math.Min(int.MaxValue,(long)existing+item.Count)};
        }
    }
    internal static WorkstationStorage Collect(string coverage,IReadOnlyList<WorkshopStation> stations,IEnumerable<WorkshopChest> chests,Func<FurnitureBounds,bool>? eligible=null)
    {
        var inRange=eligible??InStationRange(stations);
        var breakdown=new Dictionary<string,Dictionary<int,int>>();
        var locations=new Dictionary<int,List<StockPlace>>();
        int count=0;var items=new Dictionary<int,ChestMaterial>();var seen=new HashSet<(int,int)>();
        foreach(var chest in chests)
        {
            if(!inRange(chest.Bounds) || !seen.Add((chest.Bounds.X,chest.Bounds.Y)))continue;
            count++;
            var contents=chest.Items.ToArray();
            AddItems(items,contents);
            foreach(var group in contents.Where(x=>x.Id>0 && x.Count>0).GroupBy(x=>x.Id)){
                if(!locations.TryGetValue(group.Key,out var list))locations[group.Key]=list=[];
                list.Add(new(chest.Bounds,chest.Source,(int)Math.Min(int.MaxValue,group.Sum(x=>(long)x.Count))));
            }
            if(chest.Source is not {Length:>0} source)continue;
            if(!breakdown.TryGetValue(source,out var totals))breakdown[source]=totals=[];
            foreach(var m in contents)
                if(m.Id>0 && m.Count>0)totals[m.Id]=(int)Math.Min(int.MaxValue,(long)totals.GetValueOrDefault(m.Id)+m.Count);
        }
        return new(coverage,stations,count,items){ModStock=breakdown,Locations=locations};
    }
}

internal static class RecipeMaterials
{
    internal static int CountAvailable(int primary,IReadOnlyList<int>? alternatives,IReadOnlyDictionary<int,int> owned)
    {
        long count=owned.GetValueOrDefault(primary);
        // RecipeIndex stores distinct alternatives, excluding the primary ingredient.
        if(alternatives!=null)foreach(var id in alternatives)
            if(id!=primary)count+=owned.GetValueOrDefault(id);
        return (int)Math.Min(int.MaxValue,count);
    }

    // Reserve distinct stacks for every requirement. With overlapping recipe groups an earlier
    // reservation can be rerouted to a different material through the reverse residual edge.
    internal static bool Covers(IReadOnlyList<Ingredient> ingredients,IReadOnlyDictionary<int,int> owned,int crafts=1)
    {
        if(ingredients.Count==0 || crafts<=0 || ingredients.Any(i=>i.Stack<=0))return false;
        var allocated = Allocate(ingredients, owned, crafts);
        return ingredients.Select((ingredient, i) => allocated[i] >= (long)ingredient.Stack * crafts).All(ok => ok);
    }

    internal static long[] Allocate(IReadOnlyList<Ingredient> ingredients, IReadOnlyDictionary<int,int> owned, int crafts,
        Action<int,int,int>? reserve=null)
    {
        var choices=ingredients.Select(i=>i.Alternatives.Prepend(i.ItemId).Distinct().Where(id=>owned.GetValueOrDefault(id)>0).ToArray()).ToArray();
        var ids=choices.SelectMany(c=>c).Distinct().ToArray();
        if(choices.Sum(c=>c.Length)==ids.Length)
        {
            var result=new long[ingredients.Count];
            for(int i=0;i<ingredients.Count;i++)
                foreach(int id in choices[i])
                {
                    int used=(int)Math.Min((long)ingredients[i].Stack*crafts-result[i],owned[id]);
                    if(used>0){result[i]+=used;reserve?.Invoke(i,id,used);}
                }
            return result;
        }

        int sink=1+ingredients.Count+ids.Length;
        var edges=Enumerable.Range(0,sink+1).Select(_=>new Dictionary<int,long>()).ToArray();
        var nodes=ids.Select((id,i)=>(id,node:1+ingredients.Count+i)).ToDictionary(p=>p.id,p=>p.node);
        void Link(int from,int to,long capacity){edges[from][to]=capacity;edges[to][from]=0;}
        for(int i=0;i<ingredients.Count;i++)
        {
            long need=(long)ingredients[i].Stack*crafts;
            Link(0,i+1,need);
            foreach(int id in choices[i])Link(i+1,nodes[id],need);
        }
        foreach(int id in ids)Link(nodes[id],sink,owned[id]);
        while(true)
        {
            var parent=Enumerable.Repeat(-1,sink+1).ToArray();parent[0]=0;
            var queue=new Queue<int>();queue.Enqueue(0);
            while(parent[sink]<0 && queue.TryDequeue(out var from))
                foreach(var (to,capacity) in edges[from])
                    if(capacity>0 && parent[to]<0){parent[to]=from;queue.Enqueue(to);}
            if(parent[sink]<0)break;
            long moved=long.MaxValue;
            for(int n=sink;n!=0;n=parent[n])moved=Math.Min(moved,edges[parent[n]][n]);
            for(int n=sink;n!=0;n=parent[n]){edges[parent[n]][n]-=moved;edges[n][parent[n]]+=moved;}
        }
        if(reserve!=null)
            for(int i=0;i<ingredients.Count;i++)
                foreach(int id in choices[i])
                    if(edges[nodes[id]][i+1] is >0 and var used)reserve(i,id,(int)used);
        return Enumerable.Range(1,ingredients.Count).Select(node=>edges[node][0]).ToArray();
    }
}
