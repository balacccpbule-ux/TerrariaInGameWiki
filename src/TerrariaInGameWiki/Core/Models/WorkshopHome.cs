namespace TerrariaInGameWiki;

[Flags]
internal enum HomeTile { None=0,Wall=1,Anchor=2,Bench=4,Furnace=8,OtherStation=16,Bed=32,Seat=64,DomesticFixture=128 }

internal static class WorkshopHome
{
    // A container must touch a connected patch of housing wall. Evidence on the other
    // side of a gap or on a different floor cannot be added to this patch's evidence.
    internal static bool Contains(FurnitureBounds box,Func<int,int,HomeTile> sample)
    {
        const int rx=8,ry=5,w=2*rx+1,h=2*ry+1;
        int left=box.CenterX2/2-rx,top=box.CenterY2/2-ry;
        Span<bool> visited=stackalloc bool[w*h];visited.Clear();
        Span<int> queue=stackalloc int[w*h];
        int x0=Math.Max(0,box.X-left),x1=Math.Min(w-1,box.X+box.Width-1-left);
        int y0=Math.Max(0,box.Y-top-1),y1=Math.Min(h-1,box.Y+box.Height-1-top);
        for(int sy=y0;sy<=y1;sy++)
        for(int sx=x0;sx<=x1;sx++)
        {
            int seed=sy*w+sx;
            if(visited[seed] || (sample(left+sx,top+sy)&HomeTile.Wall)==0)continue;
            int head=0,tail=1,walls=0;queue[0]=seed;visited[seed]=true;
            HomeTile evidence=0;
            while(head<tail)
            {
                int index=queue[head++],x=index%w,y=index/w;
                HomeTile tile=sample(left+x,top+y);
                if((tile&HomeTile.Wall)==0)continue;
                walls++;evidence|=tile;
                if(walls>=9 && Qualifies(evidence))return true;
                if(x>0)Visit(index-1,visited,queue,ref tail);
                if(x+1<w)Visit(index+1,visited,queue,ref tail);
                if(y>0)Visit(index-w,visited,queue,ref tail);
                if(y+1<h)Visit(index+w,visited,queue,ref tail);
            }
        }
        return false;
    }

    private static void Visit(int index,Span<bool> seen,Span<int> queue,ref int tail)
    {
        if(seen[index])return;
        seen[index]=true;queue[tail++]=index;
    }

    private static bool Qualifies(HomeTile evidence)
    {
        if((evidence&HomeTile.Anchor)!=0)return true;
        var work=evidence&(HomeTile.Bench|HomeTile.Furnace|HomeTile.OtherStation);
        if(work==0)return false;
        bool twoStations=((int)work&((int)work-1))!=0;
        return twoStations || (evidence&HomeTile.Bed)!=0 ||
            (evidence&(HomeTile.Seat|HomeTile.DomesticFixture))==(HomeTile.Seat|HomeTile.DomesticFixture);
    }
}
