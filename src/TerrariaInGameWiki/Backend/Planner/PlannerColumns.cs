namespace TerrariaInGameWiki;

// Keep each ingredient subtree intact. Fold tall sibling lists into columns,
// leaving a horizontal aisle across the preceding columns for the shared arrow.
internal static class PlannerColumns
{
    private readonly record struct Box(int Columns,int Rows,double RootY);
    private readonly record struct Column(int Begin,int End,int Width,int Height,int Above);

    internal static (double X,double Y)[] Balance((double X,double Y)[] classic,List<int>[] children,
        List<int> order,int[] roots,double sx,double sy,double width,double height,double note,double aspect,
        IReadOnlyList<PlannerNode>? nodes,double baseHeight)
    {
        double Score(double w,double h)=>Math.Max(w/aspect,h)+0.08*(w/aspect+h);
        double oldWidth=classic.Max(p=>p.X)+width,oldHeight=classic.Max(p=>p.Y)+height+note;
        if(oldHeight<=oldWidth/aspect)return classic;

        // For an explicit reflow of several recipes, pack their bounding boxes
        // together. The temporary parent never becomes a node or an edge.
        bool forest=roots.Length>1;
        if(forest)
        {
            children=[..children,new List<int>(roots)];
            order=[classic.Length,..order];
        }
        int n=order.Count;
        var sizes=new int[n];
        for(int i=n-1;i>=0;i--)
        {
            int id=order[i];
            sizes[id]=1;
            foreach(int child in children[id])sizes[id]+=sizes[child];
        }
        if(forest && roots.All(id=>sizes[id]<12))return classic;

        var boxes=new Box[n];
        var offsets=new (double X,double Y)[n];
        var columns=new List<Column>();
        var result=classic;
        double best=Score(oldWidth,oldHeight)*0.94;
        void Pack(int id,int limit)
        {
            var kids=children[id];
            if(kids.Count==0){boxes[id]=new(1,1,0);return;}
            // Small hand-drawn trees keep their products in the same column.
            if(n<32 && kids.Any(k=>children[k].Count!=0))limit=n;
            columns.Clear();
            int top=0,bottom=0;
            for(int first=0;first<kids.Count;)
            {
                int end=first,used=0,span=0;
                do
                {
                    var box=boxes[kids[end++]];
                    used+=box.Rows;
                    span=Math.Max(span,box.Columns);
                }while(end<kids.Count && used+boxes[kids[end]].Rows<=limit);
                // Don't send a single leftover material to the far side of
                // a broad subtree just to save one row.
                if(end==kids.Count-1 && span>=4 && sizes[kids[end]]==1){end++;used++;}

                // Split at the nearest boundary between whole subtrees.
                // The final column has no through traffic.
                int above=0;
                if(end<kids.Count)
                {
                    for(int j=first;j<end;j++)
                    {
                        int next=above+boxes[kids[j]].Rows;
                        if(next+above>used || (next+above==used && top>bottom))break;
                        above=next;
                    }
                    top=Math.Max(top,above);
                    bottom=Math.Max(bottom,used-above);
                }
                columns.Add(new(first,end,span,used,above));
                first=end;
            }

            int rows=Math.Max(top+bottom,columns[^1].Height);
            // Align single-column parents with the actual ports, including
            // a lone ingredient whose own branches have asymmetric heights.
            var last=boxes[kids[^1]];
            double rootY=(boxes[kids[0]].RootY+(rows-last.Rows)*sy+last.RootY)/2;
            if(columns.Count>1)
            {
                // Align the actual card centre with the free space between
                // the foot of the last note and the top of the next card.
                top=Math.Max(1,top);
                bottom=Math.Max(1,bottom);
                rows=Math.Max(top+bottom,rows);
                top+=(rows-top-bottom)/2;
                double own=nodes==null || id==classic.Length?height:baseHeight*nodes[id].Scale;
                rootY=(top-.5)*sy+(height+note-own)/2;
            }
            int col=1;
            foreach(var c in columns)
            {
                double y=c.End==kids.Count?(rows-c.Height)*sy/2:(top-c.Above)*sy;
                for(int j=c.Begin;j<c.End;j++)
                {
                    int child=kids[j];
                    offsets[child]=(col*sx,y);
                    y+=boxes[child].Rows*sy;
                }
                col+=c.Width;
            }
            boxes[id]=new(col,rows,rootY);
        }

        // Height budgets for the branches and the whole board are independent.
        // Four deep branches, for instance, may all fit into a single stack
        // after each has been packed. Reuse the subtrees for every root trial.
        int goal=order[0];
        int ideal=(int)Math.Ceiling(Math.Sqrt(n*sx/(aspect*sy)));
        foreach(double factor in new[]{.36,.5,.63,.75,.85,1,1.16,1.35,1.6,1.9,2.3,2.8,3.5,4.5})
        {
            for(int i=n-1;i>0;i--)
            {
                int id=order[i];
                Pack(id,Math.Max(2,(int)Math.Round(Math.Sqrt(sizes[id])*factor)));
            }
            int target=Math.Max(2,(int)Math.Round(Math.Sqrt(n)*factor));
            foreach(int rows in new[]{target,ideal,ideal*5/4,ideal*3/2,ideal*2,n})
            {
                Pack(goal,rows);
                var root=boxes[goal];
                double score=Score((root.Columns-(forest?2:1))*sx+width,(root.Rows-1)*sy+height+note);
                if(score>=best)continue;
                best=score;
                if(result==classic)result=new (double,double)[n];
                result[goal]=((root.Columns-1)*sx,root.RootY);
                foreach(int id in order)
                {
                    var (x,y)=result[id];
                    foreach(int k in children[id])
                        result[k]=(x-offsets[k].X,y-boxes[id].RootY+offsets[k].Y+boxes[k].RootY);
                }
            }
        }
        if(result==classic)return classic;
        if(forest)result=result[..classic.Length];
        // On a landscape canvas use some of the remaining space for clearer
        // wire gutters. Never shrink a slot or stretch the cards themselves.
        double extent=result.Max(p=>p.X);
        if(extent>0)
        {
            double room=aspect*(result.Max(p=>p.Y)+height+note)-width;
            double stretch=Math.Min(1.25,room/extent);
            if(stretch>1 && float.IsFinite((float)(extent*stretch)))
                for(int i=0;i<result.Length;i++)result[i].X*=stretch;
        }
        return result;
    }
}
