namespace TerrariaInGameWiki;

public static class PlannerLayout
{
    private const float CardWidth=192f, CardHeight=68f;
    private const float StepX=PlannerService.ColumnSpacing, StepY=PlannerService.RowSpacing;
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

    internal static (double X,double Y)[] Forest(IReadOnlyList<PlannerNode> nodes,IReadOnlyList<PlannerEdge> edges,bool topDown)
    {
        float scale=nodes.Count==0 ? 1f : nodes.Max(n=>n.Scale);
        float width=CardWidth*scale,height=CardHeight*scale;
        bool hasNotes=nodes.Any(n=>!string.IsNullOrWhiteSpace(n.Note));
        float extraY=hasNotes ? 86f : 12f;
        return Offsets(nodes.Select(n=>n.Id).ToArray(),edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow).Select(e=>(e.FromNodeId,e.ToNodeId)),
            width,height,width+(StepX-CardWidth),height+(StepY-CardHeight)+extraY,topDown);
    }

    private static (double X,double Y)[] Offsets(IReadOnlyList<string> keys,IEnumerable<(string FromKey,string ToKey)> edges,
        float width,float height,float spacingX,float spacingY,bool topDown)
    {
        if(!float.IsFinite(width) || width<=0 || !float.IsFinite(height) || height<=0 ||
           !float.IsFinite(spacingX) || spacingX<width || !float.IsFinite(spacingY) || spacingY<height)
            throw new ArgumentException("卡片宽高必须为正有限数，两个方向的步距均须为有限数且足以容纳卡片。");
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
        foreach(var (from,to) in edges)
        {
            if(!indices.TryGetValue(from,out int child) || !indices.TryGetValue(to,out int parent) || hasParent[child]) continue;
            int childComponent=Component(child),parentComponent=Component(parent);
            if(childComponent==parentComponent) continue;
            components[childComponent]=parentComponent;
            hasParent[child]=true;
            children[parent].Add(child);
        }

        var roots=Enumerable.Range(0,count).Where(i=>!hasParent[i]).ToArray();
        var order=new List<int>(roots);
        for(int i=0;i<order.Count;i++)
            order.AddRange(children[order[i]]);

        // Measure a subtree in leaf slots. Walking parent-first order backwards works
        // for deep chains without consuming the process call stack.
        var span=new int[count];
        var leaves=new int[count];
        for(int i=order.Count-1;i>=0;i--)
        {
            int node=order[i];
            int branchSlots=0;
            foreach(int child in children[node])
            {
                if(children[child].Count==0) leaves[node]++;
                else branchSlots+=span[child];
            }
            span[node]=Math.Max(1,branchSlots+Math.Min(LeafColumns,leaves[node]));
        }
        var start=new double[count];
        var depth=new int[count];
        int cursor=0;
        foreach(int root in roots) { start[root]=cursor; cursor+=span[root]; }
        foreach(int node in order)
        {
            double slot=start[node],gridStart=0;
            int leafIndex=0;
            foreach(int child in children[node])
            {
                depth[child]=depth[node]+1;
                if(leaves[node]>LeafColumns && children[child].Count==0)
                {
                    // The first leaf reserves one contiguous grid; adjacent branches keep their full width.
                    if(leafIndex==0) { gridStart=slot; slot+=LeafColumns; }
                    int row=leafIndex/LeafColumns, column=leafIndex%LeafColumns;
                    int rowCount=Math.Min(LeafColumns,leaves[node]-row*LeafColumns);
                    start[child]=gridStart+column+(LeafColumns-rowCount)*0.5;
                    depth[child]+=row;
                    leafIndex++;
                }
                else { start[child]=slot; slot+=span[child]; }
            }
        }
        // Compact wide roots (e.g. progression trees with 5+ sibling branches) into balanced rows
        // so the graph doesn't stretch into a flat 20-column ribbon.
        const int MaxRowSlots=7;
        foreach(int root in roots)
        {
            if(children[root].Count<4 || span[root]<=MaxRowSlots) continue;
            var subBranches=children[root].Where(c=>children[c].Count>0).ToList();
            // A direct leaf grid may extend below the first band of branches. Keep mixed roots in their existing disjoint spans.
            if(subBranches.Count!=children[root].Count) continue;
            int half=(subBranches.Count+1)/2;
            int firstHalfMaxDepth=0;
            for(int bi=0;bi<half;bi++)
            {
                var q=new Queue<int>(); q.Enqueue(subBranches[bi]);
                while(q.Count>0){int u=q.Dequeue(); if(depth[u]>firstHalfMaxDepth) firstHalfMaxDepth=depth[u]; foreach(int v in children[u]) q.Enqueue(v);}
            }
            double shiftX=start[subBranches[half]]-start[subBranches[0]];
            int shiftDepth=firstHalfMaxDepth-depth[subBranches[half]]+1;
            if(shiftDepth>0 && shiftX>0)
            {
                for(int bi=half;bi<subBranches.Count;bi++)
                {
                    var q=new Queue<int>(); q.Enqueue(subBranches[bi]);
                    while(q.Count>0){int u=q.Dequeue(); start[u]-=shiftX; depth[u]+=shiftDepth; foreach(int v in children[u]) q.Enqueue(v);}
                }
                double minC=subBranches.Min(b=>start[b]);
                double maxC=subBranches.Max(b=>start[b]+span[b]);
                start[root]=(minC+maxC-1)*0.5;
                span[root]=1;
            }
        }
        int deepest=count==0?0:depth.Max();
        double sx=Pitch(spacingX,width,topDown?cursor:deepest),sy=Pitch(spacingY,height,topDown?deepest:cursor);
        var offsets=new (double X,double Y)[count];
        for(int i=0;i<count;i++)
        {
            double center=start[i]+(span[i]-1)*0.5;
            offsets[i]=topDown?(center*sx,depth[i]*sy):((deepest-depth[i])*sx,center*sy);
            if(!float.IsFinite((float)offsets[i].X) || !float.IsFinite((float)offsets[i].Y))
                throw new ArgumentException("节点坐标超出单精度画布范围。");
        }
        return offsets;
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
        bool vertical,float originX,float originY,bool automatic)
    {
        if(!float.IsFinite(originX) || !float.IsFinite(originY)) throw new ArgumentException("布局原点必须是有限数。");
        var points=new (float X,float Y)[offsets.Length];
        double shift=0,step=vertical?StepY:StepX;
        void Position(double displacement)
        {
            double baseX=(double)originX+(vertical?0:displacement),baseY=(double)originY+(vertical?displacement:0);
            for(int i=0;i<offsets.Length;i++)
            {
                var (dx,dy)=offsets[i];
                float x=(float)(baseX+dx),y=(float)(baseY+dy);
                if(!float.IsFinite(x) || !float.IsFinite(y) || (automatic &&
                   (Math.Abs(((double)x-baseX)-dx)>(StepX-CardWidth)/2 ||
                    Math.Abs(((double)y-baseY)-dy)>(StepY-CardHeight)/2)))
                    throw new ArgumentException("当前坐标范围无法表示所需布局。");
                points[i]=(x,y);
            }
        }
        bool Collides()=>points.Any(p=>occupied.Any(n=>
            (double)p.X < n.X+(double)CardWidth*n.Scale && n.X < (double)p.X+CardWidth &&
            (double)p.Y < n.Y+(double)CardHeight*n.Scale && n.Y < (double)p.Y+CardHeight));

        Position(0);
        if(points.Length==0 || occupied.Count==0 || !Collides()) return points;
        Position(step);
        if(!Collides()) return points;

        // For a dense occupied board, sweep obstacles once instead of testing every
        // node pair again for every grid step. Move the entire group's envelope.
        double crossMin=points.Min(p=>vertical?p.X:p.Y),crossMax=points.Max(p=>vertical?p.X:p.Y);
        double crossSize=vertical?CardWidth:CardHeight,size=vertical?CardHeight:CardWidth;
        double origin=vertical?originY:originX;
        double minOffset=offsets.Min(p=>vertical?p.Y:p.X),maxOffset=offsets.Max(p=>vertical?p.Y:p.X);
        var obstacles=occupied.Where(n=>(vertical?n.X:n.Y)+crossSize*n.Scale>crossMin && (vertical?n.X:n.Y)<crossMax+crossSize)
            .Select(n=>(Start:vertical?n.Y:n.X, Length:size*n.Scale)).OrderBy(o=>o.Start);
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
