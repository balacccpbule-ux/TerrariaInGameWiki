namespace TerrariaInGameWiki;

// One branch per distinct output, independent of the number of equivalent ingredient slots.
// This is a discovery board: do not turn every possible use into a shopping list.
internal sealed record ProductTree(List<PlannerImportNode> Nodes,List<PlannerImportEdge> Edges,int Total,int Additional)
{
    internal const int PageSize=12;
    internal static int[] Outputs(IWikiRepository repo,ItemRuntimeInfo item)
    {
        static int Rank(ItemRuntimeInfo i)=>i switch {
            {Category:WikiItemCategory.Weapon}=>0,{Category:WikiItemCategory.Equipment}=>1,
            {Category:WikiItemCategory.Tool}=>2,{Station:true}=>3,{Category:WikiItemCategory.Material}=>4,_=>5};
        return item.UsedIn.Select(r=>r.ResultId).Where(id=>id>0 && id!=item.ItemId).Distinct()
            .Select(id=>repo.ResolveLink(new(ItemId:id))?.RuntimeData?.Item).OfType<ItemRuntimeInfo>()
            .OrderBy(Rank).Select(x=>x.ItemId).ToArray();
    }
    internal static ProductTree Build(IWikiRepository repo,WikiEntry origin,int page,bool twoLevels,int tier=2)
    {
        var root=origin.RuntimeData!.Item!;
        var nodes=new List<PlannerImportNode>();
        var links=new List<PlannerImportEdge>();
        var keys=new Dictionary<int,string>();
        string Add(WikiEntry e,int id)
        {
            if(keys.TryGetValue(id,out var existing))return existing;
            string key="item"+id;keys[id]=key;
            nodes.Add(new(key,e.Title,e.PrimaryIcon,new(EntryId:e.Id,ItemId:id),id));
            return key;
        }
        var start=Add(origin,root.ItemId);
        var products=Outputs(repo,root);
        int omitted=0;
        var first=new List<WikiEntry>();
        foreach(int id in products.Skip(Math.Max(0,page)*PageSize).Take(PageSize))
        {
            if(repo.ResolveLink(new(ItemId:id)) is not {RuntimeData.Item:not null} entry)continue;
            links.Add(new(start,Add(entry,id)));first.Add(entry);
        }
        var layer=keys.Keys.ToHashSet();
        if(twoLevels)foreach(var e in first)
        {
            var item=e.RuntimeData!.Item!;
            int shown=0;
            foreach(int id in Outputs(repo,item))
            {
                if(layer.Contains(id))continue;
                if(shown==4){omitted++;continue;}
                if(repo.ResolveLink(new(ItemId:id)) is not {RuntimeData.Item:not null} next)continue;
                links.Add(new(keys[item.ItemId],Add(next,id)));shown++;
            }
        }
        // Fan out from the material to both sides. Keep each branch together, counting a shared
        // product only once for placement, but preserving every edge to it.
        var metrics=PlannerLayout.Metrics(tier);
        float dx=metrics.Width+144,dy=metrics.Height+38;
        var placed=new Dictionary<string,(float X,float Y)>{{start,(0,0)}};
        var assigned=new HashSet<string>();
        var branches=links.Where(e=>e.FromKey==start).Select(e=>(Key:e.ToKey,
            Children:links.Where(f=>f.FromKey==e.ToKey && assigned.Add(f.ToKey)).Select(f=>f.ToKey).ToArray())).ToArray();
        int[] height=[0,0];
        var sides=new List<(string Key,string[] Children)>[]{[],[]};
        foreach(var branch in branches)
        {
            int side=height[0]<=height[1]?0:1;
            sides[side].Add(branch);
            height[side]+=Math.Max(1,branch.Children.Length);
        }
        for(int side=0;side<2;side++)
        {
            float y=(1-height[side])*dy/2,x=side==0?dx:-dx;
            foreach(var (key,children) in sides[side])
            {
                int span=Math.Max(1,children.Length);
                placed[key]=(x,y+(span-1)*dy/2);
                for(int i=0;i<children.Length;i++)placed[children[i]]=(x*2,y+i*dy);
                y+=span*dy;
            }
        }
        float left=placed.Values.Min(pt=>pt.X),top=placed.Values.Min(pt=>pt.Y);
        for(int i=0;i<nodes.Count;i++)
        {
            var (x,y)=placed[nodes[i].LocalKey];
            nodes[i]=nodes[i] with {OffsetX=x-left,OffsetY=y-top};
        }
        return new(nodes,links,products.Length,omitted);
    }
}
