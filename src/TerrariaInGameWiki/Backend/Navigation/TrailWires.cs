namespace TerrariaInGameWiki;

// In a vertical outline a bus belongs in a side gutter. Choose a free lane for
// each overlapping family, including when a card is dragged above its parent.
internal static class TrailWires
{
    internal readonly record struct Box(int Left,int Top,int Right,int Bottom)
    {
        internal int Y=>(Top+Bottom)/2;
    }
    internal readonly record struct Link(string Parent,string Child,int Branch,bool Product,bool Secondary=false,
        EntityRelationKind Kind=EntityRelationKind.None)
    {
        // The display parent can be a material being compared across products.
        internal string Input=>Product?Parent:Child;
        internal string Result=>Product?Child:Parent;
        internal PlannerImportEdge ToPlannerEdge()=>new(Input,Result,Label:Kind switch
        {
            EntityRelationKind.DirectIngredient=>"原料",
            EntityRelationKind.CraftingStation=>"工作站",
            _=>""
        });
    }
    internal readonly record struct Path(int X,int Top,int Bottom,int Port,bool Right,bool Secondary,int Branch,Link[] Links);

    internal static int ChildPort(Box box)=>box.Top+(box.Bottom-box.Top)*3/10;
    internal static IEnumerable<Path> Route(Dictionary<string,Box> boxes,IEnumerable<Link> links,int inset)
    {
        var valid=links.Where(l=>boxes.ContainsKey(l.Parent)&&boxes.ContainsKey(l.Child)).ToArray();
        var groups=valid
            .GroupBy(l=>(l.Parent,l.Branch,l.Secondary,l.Product))
            .Select(g=>{
                int y=boxes[g.Key.Parent].Y;
                return (g,lo:Math.Min(y,g.Min(l=>boxes[l.Child].Y)),hi:Math.Max(y,g.Max(l=>boxes[l.Child].Y)));
            }).OrderBy(g=>g.lo).ThenBy(g=>g.hi).ToList();
        var ports=new Dictionary<(string,int,bool,bool),int>();
        var children=valid.Where(l=>!l.Secondary).Select(l=>l.Child).ToHashSet();
        foreach(var siblings in groups.GroupBy(g=>(g.g.Key.Parent,g.g.Key.Secondary)))
        {
            var box=boxes[siblings.Key.Parent];
            bool hasParent=children.Contains(siblings.Key.Parent);
            var ordered=siblings.OrderByDescending(s=>s.hi).ToArray();
            float top=hasParent?.42f:.12f;
            for(int i=0;i<ordered.Length;i++)
                ports[ordered[i].g.Key]=box.Top+(int)((box.Bottom-box.Top)*(top+(.88f-top)*(i+.5f)/ordered.Length));
        }
        var rows=boxes.Values.OrderBy(r=>r.Top).ToArray();
        List<(int Bottom,int X,bool Right)> lanes=[];
        int first=0;
        foreach(var (group,lo,hi) in groups)
        {
            while(first<rows.Length && rows[first].Bottom<lo)first++;
            // A branch dragged above its parent takes the opposite gutter.
            bool right=group.Key.Secondary || group.Key.Product || lo<boxes[group.Key.Parent].Y;
            int x=right?int.MinValue:int.MaxValue;
            for(int j=first;j<rows.Length && rows[j].Top<=hi;j++)
                x=right?Math.Max(x,rows[j].Right+inset):Math.Min(x,rows[j].Left-inset);
            lanes.RemoveAll(l=>l.Bottom+2<lo);
            int step=Math.Max(4,inset*3/4);
            while(lanes.Any(l=>l.Right==right && Math.Abs(l.X-x)<step))x+=right?step:-step;
            lanes.Add((hi,x,right));
            int port=ports[group.Key];
            int start=port,end=port;
            foreach(var link in group)
            {
                int y=ChildPort(boxes[link.Child]);
                start=Math.Min(start,y);end=Math.Max(end,y);
            }
            yield return new(x,start,end,port,right,group.Key.Secondary,group.Key.Branch,group.ToArray());
        }
    }
}
