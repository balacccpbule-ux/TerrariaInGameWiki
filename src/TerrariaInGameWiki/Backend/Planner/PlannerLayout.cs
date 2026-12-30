namespace TerrariaInGameWiki;

public static class PlannerLayout
{
    internal const float NoteReserve=86f;
    internal static (float Width,float Height,float StepX,float StepY) Metrics(int tier)=>tier switch
    {
        1=>(148,54,182,92),
        3=>(242,86,282,134),
        _=>(192,68,PlannerService.ColumnSpacing,PlannerService.RowSpacing)
    };
    private const int LeafColumns=8;

    public static IReadOnlyDictionary<string,(float X,float Y)> ComputeUniformTreeLayout(IReadOnlyList<string> nodeKeys,
        IReadOnlyList<(string FromKey,string ToKey)> arrowEdges,float cardWidth,float cardHeight,float spacingX,float spacingY,bool topDown=true)
    {
        ArgumentNullException.ThrowIfNull(nodeKeys);
        ArgumentNullException.ThrowIfNull(arrowEdges);
        var offsets=Offsets(nodeKeys,arrowEdges,cardWidth,cardHeight,spacingX,spacingY,topDown);
        var points=new Dictionary<string,(float X,float Y)>(offsets.Length,StringComparer.Ordinal);
        for(int i=0;i<offsets.Length;i++) points.Add(nodeKeys[i],((float)offsets[i].X,(float)offsets[i].Y));
        return points;
    }

    internal static (double X,double Y)[] Forest(IReadOnlyList<PlannerNode> nodes,IReadOnlyList<PlannerEdge> edges,bool topDown,int tier=2,float aspect=2)
    {
        var (cardWidth,cardHeight,stepX,stepY)=Metrics(tier);
        float scale=nodes.Count==0 ? 1f : nodes.Max(n=>n.Scale);
        float width=cardWidth*scale,height=cardHeight*scale;
        bool hasNotes=nodes.Any(n=>!string.IsNullOrWhiteSpace(n.Note));
        float extraY=hasNotes ? NoteReserve : 12f;
        return Offsets(nodes.Select(n=>n.Id).ToArray(),edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow).Select(e=>(e.FromNodeId,e.ToNodeId)),
            width,height,width+(stepX-cardWidth),height+(stepY-cardHeight)+extraY,topDown,
            hasNotes?NoteReserve:0,aspect,nodes,cardHeight);
    }

    // The anchor belongs to an existing board. Only the new block can move.
    // Find the nearest gap across the growth axis, preserving all relative positions.
    internal static (float X,float Y)[] ExpandAt(PlannerNode root,(double X,double Y)[] offsets,
        IReadOnlyList<PlannerNode> occupied,bool topDown,int tier)
    {
        var (width,height,_,_)=Metrics(tier);
        double dx=root.X-offsets[0].X,dy=root.Y-offsets[0].Y;
        double left=double.PositiveInfinity,right=double.NegativeInfinity,top=left,bottom=right;
        for(int i=1;i<offsets.Length;i++)
        {
            double x=offsets[i].X+dx,y=offsets[i].Y+dy;
            left=Math.Min(left,x); right=Math.Max(right,x+width);
            top=Math.Min(top,y); bottom=Math.Max(bottom,y+height+NoteReserve);
        }
        var blocked=new List<(double Start,double End)>();
        foreach(var node in occupied)
        {
            if(node.Id==root.Id)continue;
            double farX=node.X+width*node.Scale,farY=node.Y+height*node.Scale+(string.IsNullOrWhiteSpace(node.Note)?0:NoteReserve);
            if(topDown && node.Y<bottom && farY>top)
                blocked.Add((node.X-right-18,farX-left+18));
            if(!topDown && node.X<right && farX>left)
                blocked.Add((node.Y-bottom-18,farY-top+18));
        }
        double positive=0,negative=0;
        foreach(var (start,end) in blocked.OrderBy(b=>b.Start))
            if(start<positive && positive<end)positive=end;
        foreach(var (start,end) in blocked.OrderByDescending(b=>b.End))
            if(start<negative && negative<end)negative=start;
        double shift=positive<=-negative?positive:negative;
        if(topDown)dx+=shift;else dy+=shift;
        return Place(offsets,[],topDown,(float)dx,(float)dy,automatic:true,tier);
    }

    // Both canvases use the same dependency forest. The narrow view walks it
    // as an outline, while the full planner fits whole subtrees to the canvas.
    internal static (List<int>[] Children,int[] Roots,List<int> Order,bool IsForest) Hierarchy(
        IReadOnlyList<string> keys,IEnumerable<(string FromKey,string ToKey)> edges)
    {
        int count=keys.Count;
        var indices=new Dictionary<string,int>(count);
        var children=new List<int>[count];
        var hasParent=new bool[count];
        var components=new int[count];
        for(int i=0;i<count;i++)
        {
            if(string.IsNullOrWhiteSpace(keys[i]) || !indices.TryAdd(keys[i],i))
                throw new ArgumentException("布局节点的键必须非空且唯一。",nameof(keys));
            children[i]=[];
            components[i]=i;
        }
        int Component(int i)
        {
            while(components[i]!=i)
            {
                components[i]=components[components[i]];
                i=components[i];
            }
            return i;
        }

        // First eligible stored Arrow wins. A second parent or a cycle is ignored only
        // for geometry; the board still owns the complete original edge list.
        bool isForest=true;
        foreach(var (from,to) in edges)
        {
            if(!indices.TryGetValue(from,out int child) || !indices.TryGetValue(to,out int parent))continue;
            int childComponent=Component(child),parentComponent=Component(parent);
            if(hasParent[child] || childComponent==parentComponent){isForest=false;continue;}
            components[childComponent]=parentComponent;
            hasParent[child]=true;
            children[parent].Add(child);
        }

        var roots=Enumerable.Range(0,count).Where(i=>!hasParent[i]).ToArray();
        var order=new List<int>(roots);
        for(int i=0;i<order.Count;i++)
            order.AddRange(children[order[i]]);
        return (children,roots,order,isForest);
    }

    private static (double X,double Y)[] Offsets(IReadOnlyList<string> keys,IEnumerable<(string FromKey,string ToKey)> edges,
        float width,float height,float spacingX,float spacingY,bool topDown,
        float note=0,float aspect=2,IReadOnlyList<PlannerNode>? nodes=null,float baseHeight=0)
    {
        if(!float.IsFinite(width) || width<=0 || !float.IsFinite(height) || height<=0 ||
           !float.IsFinite(spacingX) || spacingX<width || !float.IsFinite(spacingY) || spacingY<height)
            throw new ArgumentException("卡片宽高必须为正有限数，两个方向的步距均须为有限数且足以容纳卡片。");
        int count=keys.Count;
        var (children,roots,order,isForest)=Hierarchy(keys,edges);

        // Contours run deepest level first, so a chain can extend its child's
        // contour in O(1). Only levels occupied by BOTH siblings constrain spacing.
        var contours=new List<(double Low,double High)>[count];
        var cross=new double[count];
        var depth=new int[count];
        var centers=new double[count];
        for(int i=order.Count-1;i>=0;i--)
        {
            int node=order[i];
            var group=new List<(double Low,double High)>();
            int leaves=children[node].Count(c=>children[c].Count==0);
            int leaf=0;
            double gridStart=0;
            foreach(int child in children[node])
            {
                depth[child]=1;
                if(leaves>LeafColumns && children[child].Count==0)
                {
                    if(leaf==0)
                    {
                        // Reserve the entire grid, including the gutters used by
                        // the feeder between rows. Center the incomplete last row.
                        int rows=(leaves+LeafColumns-1)/LeafColumns;
                        var grid=Enumerable.Repeat((0d,LeafColumns-1d),rows).ToList();
                        gridStart=AppendContour(ref group,grid);
                    }
                    int row=leaf/LeafColumns, inRow=Math.Min(LeafColumns,leaves-row*LeafColumns);
                    cross[child]=gridStart+leaf%LeafColumns+(LeafColumns-inRow)*0.5;
                    depth[child]+=row;
                    leaf++;
                }
                else cross[child]=AppendContour(ref group,contours[child]);
                contours[child]=null!;
            }
            double center=0;
            if(group.Count>0)
            {
                var (low,high)=group[^1];
                if(leaves>LeafColumns)
                {
                    low=group.Min(level=>level.Low);
                    high=group.Max(level=>level.High);
                }
                center=(low+high)*0.5;
            }
            // Store the parent's position in the same local coordinates as the
            // contour. Add the enclosing subtree translation in the forward pass.
            centers[node]=center;
            group.Add((center,center));
            contours[node]=group;
        }
        double cursor=0;
        foreach(int root in roots)
        {
            var levels=contours[root];
            cross[root]=cursor-levels.Min(level=>level.Low);
            cursor=cross[root]+levels.Max(level=>level.High)+1;
        }
        foreach(int node in order)
        {
            foreach(int child in children[node])
            {
                cross[child]+=cross[node];
                depth[child]+=depth[node];
            }
            cross[node]+=centers[node];
        }
        int deepest=count==0?0:depth.Max();
        double sx=Pitch(spacingX,width,topDown?count:deepest),sy=Pitch(spacingY,height,topDown?deepest:count);
        var offsets=new (double X,double Y)[count];
        for(int i=0;i<count;i++)
        {
            double center=cross[i];
            offsets[i]=topDown?(center*sx,depth[i]*sy):((deepest-depth[i])*sx,center*sy);
            if(!float.IsFinite((float)offsets[i].X) || !float.IsFinite((float)offsets[i].Y))
                throw new ArgumentException("节点坐标超出单精度画布范围。");
        }
        if(isForest && !topDown && count>=12 && spacingX>width && spacingY>height+note)
            return PlannerColumns.Balance(offsets,children,order,roots,Pitch(spacingX,width,count),sy,
                width,height,note,aspect,nodes,baseHeight);
        return offsets;
    }

    private static double AppendContour(ref List<(double Low,double High)> group,List<(double Low,double High)> next)
    {
        if(group.Count==0) {group=next;return 0;}
        double shift=double.NegativeInfinity;
        int common=Math.Min(group.Count,next.Count);
        for(int level=1;level<=common;level++)
            shift=Math.Max(shift,group[^level].High+1-next[^level].Low);

        if(next.Count>group.Count)
        {
            int extra=next.Count-group.Count;
            group.InsertRange(0,next.Take(extra).Select(pair=>(pair.Low+shift,pair.High+shift)));
        }
        for(int level=1;level<=common;level++)
            group[^level]=(group[^level].Low,next[^level].High+shift);
        return shift;
    }

    // At a zero/tiny gutter independently rounded floats can intrude into the next card.
    // Use a representable half-slot at the output scale only when the gutter cannot absorb that rounding.
    private static double Pitch(float spacing,float card,int slots)
    {
        double extent=(double)spacing*Math.Max(slots,1);
        double quantum=Math.ScaleB(1d,Math.Max(-149,Math.ILogB(extent)-22));
        return spacing-card>=quantum ? spacing : Math.Ceiling(spacing/(2*quantum))*(2*quantum);
    }

    internal static (float X,float Y)[] Place((double X,double Y)[] offsets,IReadOnlyList<PlannerNode> occupied,
        bool vertical,float originX,float originY,bool automatic,int tier=2,bool hasNotes=false)
    {
        if(!float.IsFinite(originX) || !float.IsFinite(originY)) throw new ArgumentException("布局原点必须是有限数。");
        var (cardWidth,cardHeight,stepX,stepY)=Metrics(tier);
        var points=new (float X,float Y)[offsets.Length];
        double shift=0,step=vertical?stepY:stepX;
        void Position(double displacement)
        {
            double baseX=(double)originX+(vertical?0:displacement),baseY=(double)originY+(vertical?displacement:0);
            for(int i=0;i<offsets.Length;i++)
            {
                var (dx,dy)=offsets[i];
                float x=(float)(baseX+dx),y=(float)(baseY+dy);
                if(!float.IsFinite(x) || !float.IsFinite(y) || (automatic &&
                   (Math.Abs(((double)x-baseX)-dx)>(stepX-cardWidth)/2 ||
                    Math.Abs(((double)y-baseY)-dy)>(stepY-cardHeight)/2)))
                    throw new ArgumentException("当前坐标范围无法表示所需布局。");
                points[i]=(x,y);
            }
        }
        bool reserveTree=automatic && points.Length>1;
        double newHeight=cardHeight+(reserveTree && hasNotes?NoteReserve:0);
        double ExistingHeight(PlannerNode n)=>cardHeight*(double)n.Scale+
            (reserveTree && !string.IsNullOrWhiteSpace(n.Note)?NoteReserve:0);
        bool Collides()
        {
            // Reserve the gaps too. An existing card between branches could
            // otherwise occupy the only clear path for the new tree's trunk.
            if(reserveTree)
            {
                double left=points.Min(p=>p.X),right=(double)points.Max(p=>p.X)+cardWidth;
                double top=points.Min(p=>p.Y),bottom=points.Max(p=>p.Y)+newHeight;
                return occupied.Any(n=>left<n.X+(double)cardWidth*n.Scale && n.X<right &&
                    top<n.Y+ExistingHeight(n) && n.Y<bottom);
            }
            return points.Any(p=>occupied.Any(n=>
                (double)p.X < n.X+(double)cardWidth*n.Scale && n.X < (double)p.X+cardWidth &&
                (double)p.Y < n.Y+ExistingHeight(n) && n.Y < (double)p.Y+cardHeight));
        }

        Position(0);
        if(points.Length==0 || occupied.Count==0 || !Collides()) return points;
        Position(step);
        if(!Collides()) return points;

        // For a dense occupied board, sweep obstacles once instead of testing every
        // node pair again for every grid step. Move the entire group's envelope.
        double crossMin=points.Min(p=>vertical?p.X:p.Y),crossMax=points.Max(p=>vertical?p.X:p.Y);
        double crossSize=vertical?cardWidth:newHeight,size=vertical?newHeight:cardWidth;
        double origin=vertical?originY:originX;
        double minOffset=offsets.Min(p=>vertical?p.Y:p.X),maxOffset=offsets.Max(p=>vertical?p.Y:p.X);
        var obstacles=occupied.Where(n=>(vertical?n.X+cardWidth*(double)n.Scale:n.Y+ExistingHeight(n))>crossMin &&
                (vertical?n.X:n.Y)<crossMax+crossSize)
            .Select(n=>(Start:vertical?n.Y:n.X,Length:vertical?ExistingHeight(n):cardWidth*(double)n.Scale)).OrderBy(o=>o.Start);
        shift=step;
        foreach(var (old,length) in obstacles)
        {
            float first=(float)((origin+shift)+minOffset),last=(float)((origin+shift)+maxOffset);
            if((double)old-last>=size) break;
            if((double)first-old>=length) continue;
            // Allow for rounding when converting the final world positions back to float.
            float boundary=(float)(old+length);
            if((double)boundary-old<length) boundary=MathF.BitIncrement(boundary);
            shift=Math.Max(shift+step,Math.Ceiling(((double)boundary-origin-minOffset)/step)*step);
        }
        Position(shift);
        if(Collides()) throw new ArgumentException("当前坐标精度不足以避让已有卡片。");
        return points;
    }
}
