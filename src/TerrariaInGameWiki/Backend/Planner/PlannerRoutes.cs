using System.Numerics;

namespace TerrariaInGameWiki;

// World-space geometry shared by the canvas, hit testing and the paste preview.
// A family has one direction, one arrow at the product and one tap per ingredient.
internal static class PlannerRoutes
{
    internal readonly record struct Card(float X,float Y,float Width,float Height,bool Note=false)
    {
        internal float Right=>X+Width;
        internal float Bottom=>Y+Height;
        internal float CX=>X+Width/2;
        internal float CY=>Y+Height/2;
        internal float Foot=>Bottom+(Note?PlannerLayout.NoteReserve:0);
    }

    internal readonly record struct Stroke(Vector2 A,Vector2 B,PlannerEdge Edge,bool Arrow=false,
        bool Trunk=false,bool Secondary=false);
    private readonly record struct Tap(PlannerEdge Edge,Card Card);

    internal static PlannerEdge? Hit(IReadOnlyList<Stroke> lines,Vector2 p,float radius)
    {
        float best=radius*radius;
        Stroke? hit=null;
        foreach(var line in lines)
        {
            var ab=line.B-line.A;
            float t=Math.Clamp(Vector2.Dot(p-line.A,ab)/Math.Max(0.0001f,ab.LengthSquared()),0,1);
            float distance=Vector2.DistanceSquared(p,line.A+ab*t);
            if(distance>best || (distance==best && hit.HasValue && (line.Trunk || !hit.Value.Trunk)))continue;
            best=distance;
            hit=line;
        }
        return hit?.Edge;
    }

    internal static bool TopDown(Card parent,IEnumerable<Card> children)
    {
        bool below=true,left=true;
        float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minY=minX,maxY=maxX;
        foreach(var c in children)
        {
            left&=c.Right<parent.X;
            below&=c.Y>parent.Bottom;
            minX=Math.Min(minX,c.X);maxX=Math.Max(maxX,c.X);
            minY=Math.Min(minY,c.Y);maxY=Math.Max(maxY,c.Y);
        }
        if(below!=left)return below;
        if(maxX-minX!=maxY-minY)return maxX-minX>maxY-minY;
        return Math.Abs(minY-parent.Bottom)<Math.Abs(parent.X-minX-parent.Width);
    }

    internal static bool PreferVertical(PlannerBoard board,float width,float height)
    {
        var cards=board.Nodes.ToDictionary(n=>n.Id,n=>new Card(n.X,n.Y,width*n.Scale,height*n.Scale));
        var families=board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow &&
            cards.ContainsKey(e.FromNodeId) && cards.ContainsKey(e.ToNodeId))
            .DistinctBy(e=>e.FromNodeId).GroupBy(e=>e.ToNodeId);
        int preference=0;
        foreach(var g in families)
            preference+=TopDown(cards[g.Key],g.Select(e=>cards[e.FromNodeId]))?g.Count():-g.Count();
        return preference>=0;
    }

    internal static List<Stroke> Build(IReadOnlyDictionary<string,Card> cards,IReadOnlyList<PlannerEdge> edges)
        => Build(cards,edges,null,null);

    // Keep the full set of taps when routing a highlight. Rebuilding with just
    // the selected edges would move shared rails or change a secondary path.
    internal static List<Stroke> Trace(IReadOnlyDictionary<string,Card> cards,IReadOnlyList<PlannerEdge> edges,
        IReadOnlyList<Stroke> original,IReadOnlySet<string> trace)
        => Build(cards,edges,original,trace);

    private static List<Stroke> Build(IReadOnlyDictionary<string,Card> cards,IReadOnlyList<PlannerEdge> edges,
        IReadOnlyList<Stroke>? original,IReadOnlySet<string>? trace)
    {
        var lines=new List<Stroke>(edges.Count*2);
        var families=new Dictionary<string,List<Tap>>();
        var assigned=new HashSet<string>();
        var extra=new List<PlannerEdge>();
        foreach(var e in edges)
        {
            if(!cards.TryGetValue(e.FromNodeId,out var child) || !cards.TryGetValue(e.ToNodeId,out var parent))continue;
            if(e.Style!=PlannerEdgeStyle.Arrow) { if(trace==null)Direct(lines,e,child,parent);continue; }
            if(!assigned.Add(e.FromNodeId)) {extra.Add(e);continue;}
            if(!families.TryGetValue(e.ToNodeId,out var group))families.Add(e.ToNodeId,group=[]);
            group.Add(new(e,child));
        }
        foreach(var (id,taps) in families)
        {
            var parent=cards[id];
            bool vertical=TopDown(parent,taps.Select(t=>t.Card));
            // An individually moved card can end up behind its product.
            for(int i=taps.Count-1;i>=0;i--)
            {
                var tap=taps[i];
                if(vertical?tap.Card.Y>parent.Bottom:tap.Card.Right<parent.X)continue;
                if(trace==null || trace.Contains(tap.Edge.Id))Direct(lines,tap.Edge,tap.Card,parent);
                taps.RemoveAt(i);
            }
            if(taps.Count==0)continue;
            if(!vertical && ColumnRails(lines,parent,taps,cards,trace))continue;
            Family(lines,parent,taps,vertical,trace);
        }
        if(trace==null)foreach(var e in extra) Secondary(lines,e,cards);
        else foreach(var s in original!)
            if(s.Secondary && trace.Contains(s.Edge.Id))lines.Add(s);
        return lines;
    }

    // A column may contain entire subtrees. Put its bus next to the inputs,
    // never halfway through the preceding column's subtree. Use geometry rather
    // than persisted layout metadata so paste, reload and tracing agree.
    private static bool ColumnRails(List<Stroke> lines,Card parent,List<Tap> taps,
        IReadOnlyDictionary<string,Card> cards,IReadOnlySet<string>? trace)
    {
        if(taps.Count<2 || taps.All(t=>t.Card.X==taps[0].Card.X))return false;
        var columns=taps.GroupBy(t=>t.Card.X).OrderByDescending(g=>g.Key)
            .Select(g=>(Left:g.Key, Right:g.Max(t=>t.Card.Right), Taps:g)).ToArray();
        float limit=parent.X;
        foreach(var col in columns)
        {
            if(col.Right>=limit)return false;
            limit=col.Left;
        }
        float Bus(float right)=>right+Math.Min(17,(parent.X-right)/2);
        float far=Bus(columns[^1].Right);
        // Older leaf grids and manually edited boards may have no such aisle.
        if(cards.Values.Any(c=>c.X<parent.X && c.Right>far && c.Y<=parent.CY && c.Foot>=parent.CY))
            return false;

        float end=parent.X;
        PlannerEdge? arrow=null;
        foreach(var col in columns)
        {
            float bus=Bus(col.Right),lo=parent.CY,hi=lo;
            PlannerEdge? edge=null;
            foreach(var tap in col.Taps)
            {
                if(trace!=null && !trace.Contains(tap.Edge.Id))continue;
                edge??=tap.Edge;
                lo=Math.Min(lo,tap.Card.CY);hi=Math.Max(hi,tap.Card.CY);
                lines.Add(new(new(tap.Card.Right,tap.Card.CY),new(bus,tap.Card.CY),tap.Edge));
            }
            if(edge==null)continue;
            var join=new Vector2(bus,parent.CY);
            if(lo<parent.CY)lines.Add(new(new(bus,lo),join,edge,Trunk:true));
            if(hi>parent.CY)lines.Add(new(new(bus,hi),join,edge,Trunk:true));
            arrow??=edge;end=bus;
        }
        if(arrow!=null)lines.Add(new(new(end,parent.CY),new(parent.X,parent.CY),arrow,Arrow:true,Trunk:true));
        return true;
    }

    private static void Family(List<Stroke> lines,Card parent,List<Tap> taps,bool vertical,IReadOnlySet<string>? trace)
    {
        // Rotate the horizontal case into the same (across, depth) coordinate frame.
        Vector2 Point(float across,float depth)=>vertical?new(across,depth):new(-depth,across);
        float Across(Card c)=>vertical?c.CX:c.CY;
        float Near(Card c)=>vertical?c.Y:-c.Right;
        float Far(Card c)=>vertical?c.Bottom:-c.X;
        float Low(Card c)=>vertical?c.X:c.Y;
        float High(Card c)=>vertical?c.Right:c.Foot;
        void Add(Vector2 a,Vector2 b,PlannerEdge edge,bool arrow=false,bool trunk=true)
        {
            if(a!=b)lines.Add(new(a,b,edge,arrow,trunk));
        }

        var rows=taps.OrderBy(t=>Near(t.Card)).ToList();
        int last=trace==null?rows.Count-1:rows.FindLastIndex(t=>trace.Contains(t.Edge.Id));
        float prev=Far(parent),feed=Across(parent),lastBus=0;
        bool notes=vertical && parent.Note;
        int first=0;
        while(first<=last)
        {
            int end=first+1;
            float near=Near(rows[first].Card),far=Far(rows[first].Card);
            // Slightly staggered cards and differently scaled cards share a bus.
            while(end<rows.Count && Near(rows[end].Card)<far)
            {
                far=Math.Max(far,Far(rows[end].Card));
                end++;
            }
            float bus=(prev+near)/2;
            if(notes)bus=Math.Max(bus,near-22);
            var edge=rows[trace==null?first:last].Edge;
            if(first==0)
            {
                if(notes)
                {
                    // Default station notes sit directly below the product.
                    // Enter through the side instead of cutting through the text.
                    feed=parent.Right+12;
                    Add(Point(feed,bus),Point(feed,parent.CY),edge);
                    Add(Point(feed,parent.CY),Point(parent.Right,parent.CY),edge,true);
                }
                else Add(Point(feed,bus),Point(feed,prev),edge,true);
            }
            else Add(Point(feed,bus),Point(feed,lastBus),edge);

            float lo=feed,hi=feed;
            notes=false;
            for(int i=first;i<end;i++)
            {
                var tap=rows[i];
                notes|=vertical && tap.Card.Note;
                if(trace!=null && !trace.Contains(tap.Edge.Id))continue;
                float cross=Across(tap.Card);
                lo=Math.Min(lo,cross);hi=Math.Max(hi,cross);
                Add(Point(cross,Near(tap.Card)),Point(cross,bus),tap.Edge,trunk:false);
            }
            if(end<=last)
            {
                // Continue through the closest free gutter in this row. Later
                // rows get their own rail instead of wires behind the first row.
                float low=Across(rows[end].Card),high=low;
                for(int i=end+1;i<rows.Count && Near(rows[i].Card)<Far(rows[end].Card);i++)
                {
                    low=Math.Min(low,Across(rows[i].Card));
                    high=Math.Max(high,Across(rows[i].Card));
                }
                float target=(low+high)/2;
                var sorted=rows.GetRange(first,end-first).OrderBy(t=>Low(t.Card)).ToArray();
                feed=Low(sorted[0].Card)-12;
                for(int i=0;i<sorted.Length;i++)
                {
                    float a=High(sorted[i].Card);
                    float b=i+1<sorted.Length?Low(sorted[i+1].Card):a+24;
                    if(b>a && Math.Abs((a+b)/2-target)<Math.Abs(feed-target))feed=(a+b)/2;
                }
                lo=Math.Min(lo,feed);hi=Math.Max(hi,feed);
            }
            Add(Point(lo,bus),Point(hi,bus),edge);
            prev=far;lastBus=bus;first=end;
        }
    }

    private static void Direct(List<Stroke> lines,PlannerEdge edge,Card a,Card b,bool secondary=false)
    {
        bool vertical=Math.Abs(b.CY-a.CY)>Math.Abs(b.CX-a.CX)*1.15f;
        var start=vertical?new Vector2(a.CX,b.CY<a.CY?a.Y:a.Bottom):new Vector2(b.CX>=a.CX?a.Right:a.X,a.CY);
        var end=vertical?new Vector2(b.CX,b.CY<a.CY?b.Bottom:b.Y):new Vector2(b.CX>=a.CX?b.X:b.Right,b.CY);
        lines.Add(new(start,end,edge,edge.Style==PlannerEdgeStyle.Arrow,Secondary:secondary));
    }

    // Shared stations/materials have additional parents. Keep those references
    // out of the primary buses and try side ports and clear lanes above/below.
    private static void Secondary(List<Stroke> lines,PlannerEdge edge,IReadOnlyDictionary<string,Card> cards)
    {
        var a=cards[edge.FromNodeId];var b=cards[edge.ToNodeId];
        Vector2[]? best=null;
        float score=float.PositiveInfinity;
        void Try(Vector2[] path)
        {
            float length=0;
            for(int i=1;i<path.Length;i++)
            {
                var p=path[i-1];var q=path[i];
                if(p==q)continue;
                length+=Vector2.Distance(p,q);
                if(length>=score)return;
                foreach(var c in cards.Values)
                    if(Math.Max(p.X,q.X)>c.X && Math.Min(p.X,q.X)<c.Right &&
                       Math.Max(p.Y,q.Y)>c.Y && Math.Min(p.Y,q.Y)<c.Foot)return;
                foreach(var l in lines)
                {
                    if(l.Secondary && l.Edge.FromNodeId==edge.FromNodeId)continue;
                    float overlapX=Math.Min(Math.Max(p.X,q.X),Math.Max(l.A.X,l.B.X))-
                        Math.Max(Math.Min(p.X,q.X),Math.Min(l.A.X,l.B.X));
                    float overlapY=Math.Min(Math.Max(p.Y,q.Y),Math.Max(l.A.Y,l.B.Y))-
                        Math.Max(Math.Min(p.Y,q.Y),Math.Min(l.A.Y,l.B.Y));
                    if(overlapX<0 || overlapY<0)continue;
                    // A crossing costs roughly one extra column. Avoid sharing
                    // any length of wire with an unrelated primary connection.
                    length+=overlapX+overlapY>0?1000:240;
                }
            }
            if(length>=score)return;
            best=path;score=length;
        }
        foreach(int from in new[]{-1,1})
        foreach(int to in new[]{-1,1})
        {
            var start=new Vector2(from<0?a.X:a.Right,a.Y+a.Height*0.28f);
            var end=new Vector2(to<0?b.X:b.Right,b.Y+b.Height*0.28f);
            float x=start.X+from*12,z=end.X+to*24;
            if(start.Y==end.Y)Try([start,end]);
            foreach(float y in new[]{start.Y,end.Y,a.Y-12,b.Y-12,a.Y-34,b.Y-34,a.Foot+12,b.Foot+12})
                Try([start,new(x,start.Y),new(x,y),new(z,y),new(z,end.Y),end]);
        }
        if(best==null){Direct(lines,edge,a,b,secondary:true);return;}
        for(int i=1;i<best.Length;i++)
            if(best[i-1]!=best[i])lines.Add(new(best[i-1],best[i],edge,i==best.Length-1,Secondary:true));
    }
}
