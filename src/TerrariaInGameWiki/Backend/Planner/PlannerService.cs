namespace TerrariaInGameWiki;

public sealed partial class PlannerService : IPlannerService
{
    public const float ColumnSpacing=230f;
    public const float RowSpacing=114f;
    internal int CardTier { get; set; }=2;
    internal float LayoutAspect { get; set; }=2f;
    private readonly IWikiRepository repo;
    private readonly TodoService todos;
    private readonly WorldDocument<PlannerWorkspace> store;
    private readonly List<PlannerWorkspace> undoStack = [];
    private readonly List<PlannerWorkspace> redoStack = [];
    private bool trackHistory=true;
    private int headerRevision=-1;
    private IReadOnlyList<(string Id,string Name)> headers=[];
    public IReadOnlyList<(string Id,string Name)> BoardHeaders
    {
        get
        {
            if(headerRevision!=Revision)
            {
                headers=Array.AsReadOnly(store.Value.Boards.Select(b=>(b.Id,b.Name)).ToArray());
                headerRevision=Revision;
            }
            return headers;
        }
    }
    private const int MaxUndoSteps = 40;
    public int Revision { get; private set; }
    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;
    public event Action? Changed;
    public PlannerService(string directory,IWikiRepository repository,TodoService todos,Action<string>? warn=null)
    {
        repo=repository;
        this.todos=todos;
        store=new(directory,"planner",()=>PlannerWorkspace.FromBoard(new()),warn,PlannerWorkspace.Read);
    }
    public void SelectWorld(string? key) { LoadWorld(key); NotifyWorldChanged(); }
    internal void LoadWorld(string? key){store.SelectWorld(key);undoStack.Clear();redoStack.Clear();Revision++;}
    internal void NotifyWorldChanged()=>Changed?.Invoke();
    internal PlannerWorkspace ReadVersion=>store.Value;
    internal PlannerWorkspace Snapshot()=>new(ActiveBoardId,store.Value.Boards.Select(CopyBoard).ToList());
    internal PlannerService Fork(TodoService workingTodos,PlannerWorkspace snapshot)
    {
        var fork=new PlannerService("",repo,workingTodos){CardTier=this.CardTier,LayoutAspect=this.LayoutAspect};fork.store.UseMemory(snapshot);fork.trackHistory=false;return fork;
    }
    internal void Adopt(PlannerWorkspace workspace){store.Adopt(workspace);undoStack.Clear();redoStack.Clear();Revision++;}
    internal void EnsureWritable(string world)=>store.EnsureWritable(world);
    public string ActiveBoardId=>store.Value.ActiveBoardId;
    private PlannerBoard Board=>store.Value.Boards.First(b=>b.Id==ActiveBoardId);
    private static PlannerNode CopyNode(PlannerNode n)=>n.SavedChildStatuses is null?n:n with {SavedChildStatuses=new(n.SavedChildStatuses)};
    private static PlannerStroke CopyStroke(PlannerStroke s)=>s with {Points=[..s.Points]};
    private static PlannerBoard CopyBoard(PlannerBoard b)=>b with {
        Nodes=b.Nodes.Select(CopyNode).ToList(),
        Edges=[..b.Edges],
        Texts=[..(b.Texts??[])],
        Strokes=(b.Strokes??[]).Select(CopyStroke).ToList()
    };
    internal PlannerBoard? ReferenceBoard(string id)=>store.Value.Boards.Find(b=>b.Id==id) is {} b ? CopyBoard(b) : null;
    public PlannerBoard CurrentBoard=>CopyBoard(Board);
    internal (string Name,string[] Titles) ChatSummary(){var b=Board;return (b.Name,b.Nodes.Take(16).Select(n=>n.Title).ToArray());}
    public IReadOnlyList<PlannerBoard> Boards=>store.Value.Boards.Select(CopyBoard).ToArray();
    private void Commit(PlannerWorkspace next,bool recordUndo=true,PreparedFile? prepared=null)
    {
        // All board edits replace their lists. Keep the prior version; public snapshots own defensive copies.
        var previous=recordUndo && trackHistory?store.Value:null;
        if(prepared==null)store.Commit(next);else store.PublishPrepared(next,prepared);
        if(previous!=null)
        {
            undoStack.Add(previous);
            if(undoStack.Count>MaxUndoSteps) undoStack.RemoveAt(0);
            redoStack.Clear();
        }
        Revision++;
        Changed?.Invoke();
    }
    private void Save(PlannerBoard next,bool recordUndo=true)=>Commit(store.Value with {Boards=store.Value.Boards.Select(b=>b.Id==next.Id?next:b).ToList()},recordUndo);
    public bool Undo()
    {
        if(undoStack.Count==0) return false;
        var current=store.Value;
        store.Commit(undoStack[^1]);
        redoStack.Add(current);
        if(redoStack.Count>MaxUndoSteps) redoStack.RemoveAt(0);
        undoStack.RemoveAt(undoStack.Count-1);
        Revision++;
        Changed?.Invoke();
        return true;
    }
    public bool Redo()
    {
        if(redoStack.Count==0) return false;
        var current=store.Value;
        store.Commit(redoStack[^1]);
        undoStack.Add(current);
        if(undoStack.Count>MaxUndoSteps) undoStack.RemoveAt(0);
        redoStack.RemoveAt(redoStack.Count-1);
        Revision++;
        Changed?.Invoke();
        return true;
    }
    private PlannerBoard AppendBoard(PlannerBoard board,bool select)
    {
        Commit(new(select?board.Id:ActiveBoardId,[..store.Value.Boards,board]));
        return CopyBoard(board);
    }
    public PlannerBoard CreateBoard(string name,bool switchTo=true)=>AppendBoard(new(){Name=GoalEntities.Title(name)},switchTo);
    public bool SwitchBoard(string boardId)
    {
        if(boardId==ActiveBoardId || !store.Value.Boards.Any(b=>b.Id==boardId)) return false;
        Commit(store.Value with {ActiveBoardId=boardId},recordUndo:false); return true;
    }
    public bool RenameBoard(string boardId,string newName)
    {
        var board=store.Value.Boards.Find(b=>b.Id==boardId);
        if(board is null) return false;
        var name=GoalEntities.Title(newName);
        if(name==board.Name) return false;
        Save(board with {Name=name}); return true;
    }
    internal string UpsertSharedBoard(PlannerBoard incoming,string? baseHash=null)
    {
        var local=store.Value.Boards.Find(b=>b.Id==incoming.Id);
        if(local==null){AppendBoard(CopyBoard(incoming),false);return "已添加";}
        string hash=SharedDocument.Hash(incoming),current=SharedDocument.Hash(local);
        if(hash==current)return "内容已相同";
        if(current==baseHash)
        {
            Save(CopyBoard(incoming) with {Zoom=local.Zoom,ViewOffsetX=local.ViewOffsetX,ViewOffsetY=local.ViewOffsetY});
            return "已更新";
        }
        string id=SharedDocument.CopyId(hash);
        if(store.Value.Boards.Exists(b=>b.Id==id))return "已收过此版本";
        AppendBoard(CopyBoard(incoming) with {Id=id,Name=incoming.Name+"（共享副本）"},false);
        return "已保留本地版本并另存副本";
    }
    public bool DeleteBoard(string boardId)
    {
        var boards=new List<PlannerBoard>(store.Value.Boards);
        int index=boards.FindIndex(b=>b.Id==boardId);
        if(index<0) return false;
        boards.RemoveAt(index);
        if(boards.Count==0) boards.Add(new());
        Commit(new(boardId==ActiveBoardId?boards[Math.Min(index,boards.Count-1)].Id:ActiveBoardId,boards));
        return true;
    }
    private static float Finite(float value)=>float.IsFinite(value)?value:throw new ArgumentOutOfRangeException(nameof(value));
    private static PlannerNode ItemNode(WikiEntry item,int itemId,int count)=>new() { Title=item.Title,ItemId=itemId,
        Count=count,ModItemFullName=item.PrimaryIcon?.ModFullName,LinkTarget=GoalEntities.Link(item),Icon=item.PrimaryIcon };
    public PlannerNode AddNode(string title,float x,float y,WikiIconRef? icon=null,WikiLinkTarget? link=null,
        int? itemId=null,int? npcId=null,int count=1,string note="")
    {
        var node=MakeNode(title,x,y,icon,link,itemId,npcId,count,note);
        Save(Board with {Nodes=[..Board.Nodes,node]});
        return node;
    }
    internal PlannerNode PlaceRelatedEntry(WikiEntry entry, float x, float y, string? anchorId, bool pickedProduct,
        IEntityRelationService relations)
    {
        var link = anchorId is null ? null : Board.Nodes.Find(node => node.Id == anchorId)?.LinkTarget;
        var anchor = link is null ? null : repo.ResolveLink(link);
        var direction = PlacementDirection(relations, anchor, entry, pickedProduct);
        return PlaceEntry(entry, x, y, direction == PlannerPlacementEdge.None ? null : anchorId,
            fromAnchor: direction == PlannerPlacementEdge.FromAnchor);
    }

    internal static PlannerPlacementEdge PlacementDirection(IEntityRelationService relations, WikiEntry? anchor, WikiEntry entry, bool pickedProduct)
    {
        if (anchor is null)
            return PlannerPlacementEdge.None;
        if (!pickedProduct && relations.EvaluateDirectDependency(anchor, entry).Kind != EntityRelationKind.None)
            return PlannerPlacementEdge.ToAnchor;
        var dependency = relations.EvaluateDirectDependency(entry, anchor).Kind;
        if (pickedProduct ? dependency == EntityRelationKind.DirectIngredient : dependency != EntityRelationKind.None)
            return PlannerPlacementEdge.FromAnchor;
        return PlannerPlacementEdge.None;
    }

    public PlannerNode PlaceEntry(WikiEntry entry,float x,float y,string? parentNodeId=null) =>
        PlaceEntry(entry, x, y, parentNodeId, fromAnchor: false);

    private PlannerNode PlaceEntry(WikiEntry entry, float x, float y, string? anchorId, bool fromAnchor)
    {
        var board=Board;
        var item=entry.Kind==WikiEntryKind.Item?entry.PrimaryIcon?.ResolvedId:null;
        var npc=entry.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss?entry.PrimaryIcon?.ResolvedId:null;
        var node=MakeNode(entry.Title,x,y,entry.PrimaryIcon,GoalEntities.Link(entry),item,npc,1,"");
        var edges=board.Edges;
        if(anchorId!=null && board.Nodes.Any(n=>n.Id==anchorId))
        {
            var (from, to) = fromAnchor ? (anchorId, node.Id) : (node.Id, anchorId);
            edges=[..edges,new PlannerEdge(Guid.NewGuid().ToString("N"),from,to)];
        }
        Save(board with {Nodes=[..board.Nodes,node],Edges=edges});return node;
    }
    private PlannerNode MakeNode(string title,float x,float y,WikiIconRef? icon,WikiLinkTarget? link,
        int? itemId,int? npcId,int count,string note)
    {
        if(itemId.HasValue && npcId.HasValue) throw new ArgumentException("节点只能指定一种实体。");
        var doc=itemId is int i ? GoalEntities.Item(repo,i) : npcId is int n ? GoalEntities.Npc(repo,n) :
            link is not null ? repo.ResolveLink(link) : null;
        return new PlannerNode { Title=GoalEntities.Title(title),X=Finite(x),Y=Finite(y),Note=note,
            Icon=icon??doc?.PrimaryIcon, LinkTarget=link??(doc is null?null:GoalEntities.Link(doc)),
            ItemId=itemId,ModItemFullName=itemId.HasValue?doc?.PrimaryIcon?.ModFullName:null,NpcId=npcId,Count=GoalEntities.Count(count) };
    }
    private bool Edit(string id,Func<PlannerNode,PlannerNode> change)
    {
        int index=Board.Nodes.FindIndex(n=>n.Id==id);
        if(index<0) return false;
        var node=change(Board.Nodes[index]);
        if(node==Board.Nodes[index]) return false;
        Save(Board with { Nodes=new List<PlannerNode>(Board.Nodes){ [index]=node } });
        return true;
    }
    public bool SetNodeScale(string nodeId,float scale) =>
        float.IsFinite(scale) && Edit(nodeId,n=>n with {Scale=Math.Clamp(scale,0.65f,1.80f)});

    public bool MoveNode(string nodeId,float x,float y)=>Edit(nodeId,n=>n with { X=Finite(x),Y=Finite(y) });
    public bool MoveNodes(IReadOnlyDictionary<string,(float X,float Y)> positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        foreach(var (x,y) in positions.Values) { Finite(x); Finite(y); }
        var board=Board;
        List<PlannerNode>? next=null;
        for(int i=0;i<board.Nodes.Count;i++)
        {
            var node=board.Nodes[i];
            if(!positions.TryGetValue(node.Id,out var point) || (node.X,node.Y)==point) continue;
            next??=[..board.Nodes];
            next[i]=node with {X=point.X,Y=point.Y};
        }
        if(next is null) return false;
        Save(board with {Nodes=next});
        return true;
    }
    public bool RelayoutBoardUniform(bool topDown=true,float originX=80f,float originY=80f)
    {
        var board=Board;
        var offsets=PlannerLayout.Forest(board.Nodes,board.Edges,topDown,CardTier,LayoutAspect);
        var points=PlannerLayout.Place(offsets,[],topDown,originX,originY,automatic:true,CardTier);
        var positions=new Dictionary<string,(float X,float Y)>(points.Length);
        for(int i=0;i<points.Length;i++) positions.Add(board.Nodes[i].Id,points[i]);
        return MoveNodes(positions);
    }
    public IReadOnlyDictionary<string,(float X,float Y)> ComputeUniformTreeLayout(IReadOnlyList<string> nodeKeys,
        IReadOnlyList<(string FromKey,string ToKey)> arrowEdges,float cardWidth,float cardHeight,float spacingX,float spacingY,bool topDown=true) =>
        PlannerLayout.ComputeUniformTreeLayout(nodeKeys,arrowEdges,cardWidth,cardHeight,spacingX,spacingY,topDown);
    public bool MoveNodeNote(string nodeId,float offsetX,float offsetY)=>Edit(nodeId,n=>n with {NoteOffsetX=Finite(offsetX),NoteOffsetY=Finite(offsetY)});
    public bool SetNodeStatusWithCascade(string nodeId,PlannerNodeStatus newStatus)=>UpdateNode(nodeId,status:newStatus);
    public bool UpdateNode(string nodeId,string? title=null,string? note=null,PlannerNodeStatus? status=null)
    {
        if(status.HasValue && !Enum.IsDefined(status.Value)) throw new ArgumentOutOfRangeException(nameof(status));
        var board=Board;
        var parent=board.Nodes.Find(n=>n.Id==nodeId);
        if(parent is null) return false;
        var updated=parent with {Title=title is null?parent.Title:GoalEntities.Title(title),Note=note??parent.Note,Status=status??parent.Status};
        if(updated==parent) return false;
        Dictionary<string,PlannerNodeStatus>? children=null;
        if(updated.Status!=parent.Status && updated.Status==PlannerNodeStatus.Done)
        {
            var inputs=board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow).ToLookup(e=>e.ToNodeId,e=>e.FromNodeId);
            var seen=new HashSet<string>{parent.Id};
            var pending=new Stack<string>();
            pending.Push(parent.Id);
            while(pending.TryPop(out var current))
                foreach(var child in inputs[current]) if(seen.Add(child)) pending.Push(child);
            seen.Remove(parent.Id);
            var saved=board.Nodes.Where(n=>seen.Contains(n.Id)).ToDictionary(n=>n.Id,n=>n.Status);
            updated=updated with {SavedChildStatuses=saved};
            children=saved.Keys.ToDictionary(id=>id,_=>PlannerNodeStatus.Done);
        }
        else if(updated.Status!=parent.Status && parent.Status==PlannerNodeStatus.Done)
        {
            children=parent.SavedChildStatuses;
            updated=updated with {SavedChildStatuses=null};
        }
        PlannerNode Apply(PlannerNode node)
        {
            if(node.Id==parent.Id) return updated;
            return children is not null && children.TryGetValue(node.Id,out var state) ? node with {Status=state} : node;
        }
        Save(board with {Nodes=board.Nodes.Select(Apply).ToList()});
        return true;
    }
    public PlannerNodeStatus? CycleNodeStatus(string nodeId)
    {
        var node=Board.Nodes.Find(n=>n.Id==nodeId);
        if(node is null) return null;
        var next=node.Status switch { PlannerNodeStatus.Pending=>PlannerNodeStatus.InProgress,
            PlannerNodeStatus.InProgress=>PlannerNodeStatus.Done, _=>PlannerNodeStatus.Pending };
        SetNodeStatusWithCascade(nodeId,next);
        return next;
    }
    public bool RemoveNode(string nodeId)
    {
        var board=Board;
        if(board.Nodes.Find(n=>n.Id==nodeId) is not {} node)return false;
        Save(board with {Nodes=board.Nodes.Where(n=>n.Id!=nodeId).ToList(),
            Edges=board.Edges.Where(e=>e.FromNodeId!=nodeId && e.ToNodeId!=nodeId).ToList(),
            Texts=board.Texts.Select(t=>t.BoundNodeId==nodeId?t with {BoundNodeId=null,X=node.X+t.X,Y=node.Y+t.Y}:t).ToList()});
        return true;
    }
    public PlannerEdge? AddEdge(string fromNodeId,string toNodeId,string label="") =>
        AddStyledEdge(fromNodeId,toNodeId,PlannerEdgeStyle.Arrow,label);
    public PlannerEdge? AddStyledEdge(string fromNodeId,string toNodeId,PlannerEdgeStyle style,string label="")
    {
        if(!Enum.IsDefined(style)) throw new ArgumentOutOfRangeException(nameof(style));
        if(fromNodeId==toNodeId || !Board.Nodes.Any(n=>n.Id==fromNodeId) || !Board.Nodes.Any(n=>n.Id==toNodeId)
            || Board.Edges.Any(e=>e.FromNodeId==fromNodeId && e.ToNodeId==toNodeId)) return null;
        var edge=new PlannerEdge(Guid.NewGuid().ToString("N"),fromNodeId,toNodeId,label){Style=style};
        Save(Board with { Edges=[..Board.Edges,edge] });
        return edge;
    }
    public bool SetEdgeStyle(string edgeId,PlannerEdgeStyle style)
    {
        if(!Enum.IsDefined(style)) throw new ArgumentOutOfRangeException(nameof(style));
        int index=Board.Edges.FindIndex(e=>e.Id==edgeId);
        if(index<0 || Board.Edges[index].Style==style) return false;
        var edges=new List<PlannerEdge>(Board.Edges);
        edges[index]=edges[index] with {Style=style};
        Save(Board with {Edges=edges});
        return true;
    }
    public bool RemoveEdge(string edgeId)
    {
        var edges=Board.Edges.Where(e=>e.Id!=edgeId).ToList();
        if(edges.Count==Board.Edges.Count) return false;
        Save(Board with { Edges=edges });
        return true;
    }
    public void SetViewport(float offsetX,float offsetY,float zoom)
    {
        if(Finite(zoom)<=0) throw new ArgumentOutOfRangeException(nameof(zoom));
        var next=Board with {ViewOffsetX=Finite(offsetX),ViewOffsetY=Finite(offsetY),Zoom=zoom};
        if(next!=Board) Save(next,recordUndo:false);
    }
    public void ClearBoard()=>Save(Board with { Nodes=[],Edges=[],Texts=[],Strokes=[],ViewOffsetX=0,ViewOffsetY=0,Zoom=1 });

    public PlannerTextAnnotation AddText(string text,float x,float y,string? boundNodeId=null,string colorHex="#FFF4CC",float scale=1f)
    {
        var item=new PlannerTextAnnotation {
            Text=text??"",X=Finite(x),Y=Finite(y),BoundNodeId=boundNodeId,
            ColorHex=string.IsNullOrWhiteSpace(colorHex)?"#FFF4CC":colorHex,
            Scale=Math.Clamp(float.IsFinite(scale)?scale:1f,0.6f,2.4f)
        };
        var texts=Board.Texts??[];
        Save(Board with { Texts=[..texts,item] });
        return item;
    }
    public bool UpdateText(string textId,string? text=null,float? x=null,float? y=null,string? boundNodeId=null,bool clearBinding=false,string? colorHex=null,float? scale=null)
    {
        var texts=Board.Texts??[];
        int idx=texts.FindIndex(t=>t.Id==textId);
        if(idx<0) return false;
        var cur=texts[idx];
        var next=cur with {
            Text=text??cur.Text,
            X=x.HasValue?Finite(x.Value):cur.X,
            Y=y.HasValue?Finite(y.Value):cur.Y,
            BoundNodeId=clearBinding?null:(boundNodeId??cur.BoundNodeId),
            ColorHex=colorHex??cur.ColorHex,
            Scale=scale.HasValue?Math.Clamp(Finite(scale.Value),0.6f,2.4f):cur.Scale
        };
        if(next==cur) return false;
        var list=new List<PlannerTextAnnotation>(texts){[idx]=next};
        Save(Board with { Texts=list });
        return true;
    }
    public bool RemoveText(string textId)
    {
        var texts=Board.Texts??[];
        var next=texts.Where(t=>t.Id!=textId).ToList();
        if(next.Count==texts.Count) return false;
        Save(Board with { Texts=next });
        return true;
    }
    public PlannerStroke AddStroke(PlannerStroke stroke)
    {
        var strokes=Board.Strokes??[];
        var copy=CopyStroke(stroke);
        Save(Board with { Strokes=[..strokes,copy] });
        return CopyStroke(copy);
    }
    public bool ReplaceStrokes(IReadOnlyList<PlannerStroke> strokes)
    {
        Save(Board with { Strokes=strokes.Select(CopyStroke).ToList() });
        return true;
    }
    public bool RemoveStroke(string strokeId)
    {
        var strokes=Board.Strokes??[];
        var next=strokes.Where(s=>s.Id!=strokeId).ToList();
        if(next.Count==strokes.Count) return false;
        Save(Board with { Strokes=next });
        return true;
    }

    private (PlannerBoard Board,List<PlannerNode> Pasted) Import(PlannerBoard board,IReadOnlyList<PlannerImportNode> nodes,
        IReadOnlyList<PlannerImportEdge> edges,float originX,float originY,bool vertical)
    {
        Finite(originX); Finite(originY);
        var pasted=new List<PlannerNode>(nodes.Count);
        var ids=new Dictionary<string,string>(StringComparer.Ordinal);
        bool explicitLayout=nodes.Count>0 && nodes[0].OffsetX.HasValue;
        var offsets=new (double X,double Y)[nodes.Count];
        foreach(var input in nodes)
        {
            if(input.OffsetX.HasValue!=explicitLayout || input.OffsetY.HasValue!=explicitLayout)
                throw new ArgumentException("所有导入节点必须同时提供 OffsetX 和 OffsetY，或全部省略。",nameof(nodes));
            if(explicitLayout) offsets[pasted.Count]=(Finite(input.OffsetX!.Value),Finite(input.OffsetY!.Value));
            if(string.IsNullOrWhiteSpace(input.LocalKey) || ids.ContainsKey(input.LocalKey))
                throw new ArgumentException("导入节点的 LocalKey 必须唯一且非空。",nameof(nodes));
            var itemId=input.ItemId;
            var npcId=input.NpcId;
            if(itemId is null && npcId is null && input.LinkTarget is {} link && repo.ResolveLink(link) is {} doc)
            {
                if(doc.Kind==WikiEntryKind.Item) itemId=doc.PrimaryIcon?.ResolvedId;
                else if(doc.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss) npcId=doc.PrimaryIcon?.ResolvedId;
            }
            var node=MakeNode(input.Title,0,0,input.Icon,input.LinkTarget,itemId,npcId,input.Count,input.Note)
                with { SelectedRecipe=input.SelectedRecipe,MaterialRequirement=input.MaterialRequirement };
            ids.Add(input.LocalKey,node.Id);
            pasted.Add(node);
        }
        var importedEdges=new List<PlannerEdge>(edges.Count);
        var pairs=new HashSet<(string,string)>();
        foreach(var edge in edges)
        {
            if(!ids.TryGetValue(edge.FromKey,out var from) || !ids.TryGetValue(edge.ToKey,out var to) ||
               from==to || !pairs.Add((from,to)) || !Enum.IsDefined(edge.Style))
                throw new ArgumentException("导入连线包含无效端点、自环、重复边或未知样式。",nameof(edges));
            importedEdges.Add(new PlannerEdge(Guid.NewGuid().ToString("N"),from,to,edge.Label){Style=edge.Style});
        }
        if(!explicitLayout) offsets=PlannerLayout.Forest(pasted,importedEdges,vertical,CardTier,LayoutAspect);
        var points=PlannerLayout.Place(offsets,board.Nodes,vertical,originX,originY,automatic:!explicitLayout,
            tier:CardTier,hasNotes:pasted.Any(n=>!string.IsNullOrWhiteSpace(n.Note)));
        for(int i=0;i<points.Length;i++)
            pasted[i]=pasted[i] with {X=points[i].X,Y=points[i].Y};
        return (board with {Nodes=[..board.Nodes,..pasted],Edges=[..board.Edges,..importedEdges]},pasted);
    }
    // Use the real import pipeline on an empty board, without saving or
    // changing selection. On placement the same tree can move to avoid cards.
    internal IReadOnlyList<PlannerNode> PreviewPaste(IReadOnlyList<PlannerImportNode> nodes,
        IReadOnlyList<PlannerImportEdge> edges) => Import(new(),nodes,edges,0,0,false).Pasted;

    public IReadOnlyList<PlannerNode> PasteSubgraph(IReadOnlyList<PlannerImportNode> nodes,IReadOnlyList<PlannerImportEdge> edges,
        float originX,float originY,bool verticalLayout=true)
    {
        var result=Import(Board,nodes,edges,originX,originY,verticalLayout);
        if(result.Pasted.Count>0) Save(result.Board);
        return result.Pasted;
    }
    public PlannerBoard CreateBoardFromSubgraph(string boardName,IReadOnlyList<PlannerImportNode> nodes,
        IReadOnlyList<PlannerImportEdge> edges,bool verticalLayout=true)
    {
        return CreateBoardFromSubgraph(Guid.NewGuid().ToString("N"),boardName,nodes,edges,verticalLayout);
    }

    internal PlannerBoard CreateBoardFromSubgraph(string id,string name,IReadOnlyList<PlannerImportNode> nodes,
        IReadOnlyList<PlannerImportEdge> edges,bool verticalLayout=true)
    {
        if(store.Value.Boards.Find(b=>b.Id==id) is {} existing) return CopyBoard(existing);
        var board=new PlannerBoard {Id=id,Name=GoalEntities.Title(name)};
        return AppendBoard(Import(board,nodes,edges,80,80,verticalLayout).Board,true);
    }

    private sealed record Branch(PlannerNode Node,WikiEntry Item,int Depth,Branch? Parent)
    {
        public bool Contains(int id)
        {
            for(Branch? b=this;b is not null;b=b.Parent)
                if(b.Node.ItemId==id) return true;
            return false;
        }
    }
    public IReadOnlyList<PlannerNode> GenerateRecipeTree(int targetItemId,float originX=80f,float originY=80f,int maxDepth=4,int maxNodes=36)
        => BuildRecipeTree(targetItemId, null, originX, originY, maxDepth, maxNodes);

    internal IReadOnlyList<PlannerNode> GenerateSelectedRecipeTree(int itemId,string key,int count=1) =>
        BuildRecipeTree(itemId,key,80f,80f,4,36,GoalEntities.Count(count));

    private IReadOnlyList<PlannerNode> BuildRecipeTree(int targetItemId,string? key,float originX,float originY,int maxDepth,int maxNodes,int count=1,
        RecipeBuild? build=null,string? signature=null,(float X,float Y)? position=null)
    {
        Finite(originX); Finite(originY);
        if(maxDepth<0 || maxNodes<0) throw new ArgumentOutOfRangeException(maxDepth<0?nameof(maxDepth):nameof(maxNodes));
        if(maxNodes==0) return [];
        var item=GoalEntities.Item(repo,targetItemId);
        var root = ItemNode(item,targetItemId,count);
        var forest=new PlannerForest(Board);
        var tree=new List<Branch>{new(root,item,0,null)};
        if(key!=null)
        {
            var selected=RecipeRoute.Require(item,key);
            var existing=ExistingRecipe(root with {SelectedRecipe=key},forest);
            if(existing!=null && signature==null)return [existing];
            var bill=BuildBill(repo,item,selected,count,build);
            if(signature!=null && bill.Signature!=signature)
                throw new InvalidOperationException("这条多级路线已变更，请重新核验。");
            if(existing!=null)return [existing];
            tree.Clear();
            for(int i=0;i<bill.Nodes.Count;i++)
            {
                if((i&63)==0)build?.Report(RecipeStep.Cards,i,bill.Nodes.Count);
                var part=bill.Nodes[i];
                var node=ItemNode(part.Item,part.Item.RuntimeData!.Item!.ItemId,part.Nominal) with {
                    MaterialRequirement=i==0?null:bill.Requirement(i),SelectedRecipe=part.Recipe==null?null:RecipeRoute.Key(part.Recipe),
                    Note=part.Recipe==null?RecipeRoute.MaterialNote(repo,part.Ingredient):RecipeRoute.Describe(repo,part.Recipe)};
                tree.Add(new(node,part.Item,part.Depth,part.Parent<0?null:tree[part.Parent]));
            }
        }
        else for(int index=0;index<tree.Count && tree.Count<maxNodes;index++)
        {
            var parent=tree[index];
            if(parent.Depth>=maxDepth)continue;
            if(parent.Node.MaterialRequirement is {} req &&
               RecipeRoute.Find(parent.Parent?.Item.RuntimeData?.Item,req.RecipeKey) is {} upstream &&
               (uint)req.Slot<(uint)upstream.Ingredients.Count && upstream.Ingredients[req.Slot].Alternatives.Count>0)continue;
            foreach(var (id,needed,source,ingredient) in RecipeRoute.Materials(parent.Item,parent.Node.Count,null,automaticBranch:parent.Depth>0))
            {
                if(parent.Contains(id))continue;
                var child=GoalEntities.Item(repo,id);
                var sub=ItemNode(child,id,needed) with {MaterialRequirement=source,Note=RecipeRoute.MaterialNote(repo,ingredient)};
                tree.Add(new(sub,child,parent.Depth+1,parent));
                if(tree.Count>=maxNodes)break;
            }
        }

        if(key==null && tree.Count>1 && ExistingRecipe(root,forest) is {} prior)return [prior];
        var placed=tree.Select(b=>b.Node).ToList();
        var edges=new List<PlannerEdge>();
        foreach(var branch in tree)
        {
            if(branch.Parent is {} parent)
                edges.Add(new(Guid.NewGuid().ToString("N"),branch.Node.Id,parent.Node.Id,"原料"));
        }
        build?.Report(RecipeStep.Layout,placed.Count);
        return MergeRecipeTree(forest,placed,edges,originX,originY,position);
    }

    internal bool HasRecipe(PlannerNode node)
    {
        var item=ResolveItemEntry(node);
        return item?.RuntimeData?.Item?.CraftedFrom.Count > 0;
    }

    internal static bool IsMaterialLink(PlannerEdge edge,PlannerNode parent,PlannerNode child) =>
        edge.Style==PlannerEdgeStyle.Arrow && (edge.Label=="原料" ||
            child.MaterialRequirement is {} requirement && requirement.RecipeKey==parent.SelectedRecipe);

    // Hide the workstation with the corresponding recipe, without counting
    // it as a consumed ingredient in direct-only mode or material totals.
    internal static bool IsStationLink(PlannerEdge edge) =>
        edge.Style==PlannerEdgeStyle.Arrow && edge.Label=="工作站";

    private static bool HasMaterialLinks(PlannerBoard board,PlannerNode parent)
    {
        return board.Edges.Any(e=>e.ToNodeId==parent.Id &&
            board.Nodes.Find(n=>n.Id==e.FromNodeId) is {} child && IsMaterialLink(e,parent,child));
    }

    internal bool IsRecipeTreeExpanded(string nodeId) =>
        Board.Nodes.Find(n=>n.Id==nodeId) is {RecipeCollapsed:false} node && HasMaterialLinks(Board,node);

    // Collapse is a view operation. Follow recipe links only, retaining shared branches
    // wherever another visible goal still needs them.
    internal static PlannerBoard VisibleBoard(PlannerBoard board,IReadOnlySet<string>? automatic=null,IReadOnlySet<string>? revealed=null)
    {
        bool Folded(PlannerNode n)=>(n.RecipeCollapsed || automatic?.Contains(n.Id)==true) && revealed?.Contains(n.Id)!=true;
        if(!board.Nodes.Any(Folded))return board;
        var nodes=board.Nodes.ToDictionary(n=>n.Id);
        var parentsLeft=board.Edges.GroupBy(e=>e.FromNodeId).ToDictionary(g=>g.Key,g=>g.Count());
        var ingredients=board.Edges.Where(e=>nodes.TryGetValue(e.ToNodeId,out var parent) &&
            nodes.TryGetValue(e.FromNodeId,out var child) && (IsMaterialLink(e,parent,child) || IsStationLink(e))).ToLookup(e=>e.ToNodeId);
        var hidden=new HashSet<string>();
        var pending=new Queue<string>(board.Nodes.Where(Folded).Select(n=>n.Id));
        var visited=new HashSet<string>();
        while(pending.TryDequeue(out var parent))
        {
            if(!visited.Add(parent))continue;
            foreach(var edge in ingredients[parent])
                if(--parentsLeft[edge.FromNodeId]==0 && hidden.Add(edge.FromNodeId))pending.Enqueue(edge.FromNodeId);
        }
        return board with {
            Nodes=board.Nodes.Where(n=>!hidden.Contains(n.Id)).ToList(),
            Edges=board.Edges.Where(e=>!hidden.Contains(e.FromNodeId) && !hidden.Contains(e.ToNodeId) &&
                !(Folded(nodes[e.ToNodeId]) && (IsMaterialLink(e,nodes[e.ToNodeId],nodes[e.FromNodeId]) || IsStationLink(e)))).ToList(),
            Texts=board.Texts.Where(t=>t.BoundNodeId==null || !hidden.Contains(t.BoundNodeId)).ToList()
        };
    }

    private WikiEntry? ResolveItemEntry(PlannerNode node)
    {
        if(!string.IsNullOrEmpty(node.ModItemFullName))
            return repo.GetById("item:"+node.ModItemFullName);
        if(node.ItemId is int id && id>0)
            return repo.ResolveLink(new WikiLinkTarget(ItemId:id));
        return node.LinkTarget is {} link?repo.ResolveLink(link):null;
    }

    internal (bool Expanded,int ChangedCount,string Message) ToggleNodeRecipeTree(string nodeId,int maxDepth=int.MaxValue,int maxNodes=int.MaxValue,RecipeBuild? build=null,string? preferred=null)
    {
        var board=Board;
        var root=board.Nodes.Find(n=>n.Id==nodeId);
        if(root==null) return (false,0,WikiL10n.T("未找到目标节点。","Target node not found."));

        if(HasMaterialLinks(board,root))
        {
            bool expand=root.RecipeCollapsed;
            var next=board with {Nodes=board.Nodes.Select(n=>n.Id==root.Id?n with {RecipeCollapsed=!expand}:n).ToList()};
            int changed=Math.Abs(VisibleBoard(board).Nodes.Count-VisibleBoard(next).Nodes.Count);
            Save(next);
            return (expand,changed,expand?WikiL10n.T($"已展开「{root.Title}」的合成树。","Recipe tree expanded."):
                WikiL10n.T($"已收起「{root.Title}」的合成树。","Recipe tree collapsed."));
        }

        var entry=ResolveItemEntry(root);
        if(entry?.RuntimeData?.Item is not {CraftedFrom.Count:>0} itemInfo)
            return (false,0,WikiL10n.T($"「{root.Title}」没有可展开的合成配方。",$"\"{root.Title}\" has no crafting recipe to expand."));

        var selected=(root.SelectedRecipe??preferred) is {} routeKey?RecipeRoute.Find(itemInfo,routeKey):RecipeRoute.Default(itemInfo);
        if(selected==null)return (false,0,WikiL10n.T("所选配方已失效，请重新选择。","Selected recipe unavailable. Select a new recipe."));
        if(maxDepth<1 || maxNodes<1)return (false,0,WikiL10n.T("已达到展开上限。","Expansion limit reached."));
        var bill=BuildBill(repo,entry,selected,Math.Max(1,root.Count),build);
        if(bill.Nodes.Count<=1)
            return (false,0,WikiL10n.T($"「{root.Title}」没有前置合成材料。",$"\"{root.Title}\" has no ingredient steps."));

        var tree=new List<Branch>{new(root,entry,0,null)};
        int limit=Math.Min(bill.Nodes.Count-1,maxNodes)+1;
        for(int i=1;i<limit;i++)
        {
            if((i&63)==0)build?.Report(RecipeStep.Cards,i,bill.Nodes.Count);
            var part=bill.Nodes[i];
            if(part.Depth>maxDepth || part.Parent<0 || part.Parent>=tree.Count) continue;
            var node=ItemNode(part.Item,part.Item.RuntimeData!.Item!.ItemId,part.Nominal) with {
                MaterialRequirement=bill.Requirement(i),
                SelectedRecipe=part.Recipe==null?null:RecipeRoute.Key(part.Recipe),
                Note=part.Recipe==null?RecipeRoute.MaterialNote(repo,part.Ingredient):RecipeRoute.Describe(repo,part.Recipe)
            };
            tree.Add(new(node,part.Item,part.Depth,tree[part.Parent]));
        }

        var placed=tree.Select(b=>b.Node).ToList();
        var edges=new List<PlannerEdge>();
        for(int i=1;i<tree.Count;i++)
        {
            if(tree[i].Parent is {} parent)
                edges.Add(new(Guid.NewGuid().ToString("N"),tree[i].Node.Id,parent.Node.Id,"原料"));
        }
        // Also enrich root's station note if it had no note yet
        var updatedRoot=string.IsNullOrWhiteSpace(root.Note)
            ? root with { SelectedRecipe=RecipeRoute.Key(selected), Note=RecipeRoute.Describe(repo,selected) }
            : root with { SelectedRecipe=root.SelectedRecipe??RecipeRoute.Key(selected) };
        placed[0]=updatedRoot;
        var link=board.Edges.Find(e=>e.Style==PlannerEdgeStyle.Arrow && e.FromNodeId==nodeId);
        var product=link==null?null:board.Nodes.Find(n=>n.Id==link.ToNodeId);
        bool topDown=false;
        if(product!=null)
        {
            var (cardWidth,cardHeight,_,_)=PlannerLayout.Metrics(CardTier);
            var siblings=board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow && e.ToNodeId==product.Id)
                .Select(e=>e.FromNodeId).ToHashSet();
            PlannerRoutes.Card Bounds(PlannerNode n)=>new(n.X,n.Y,cardWidth*n.Scale,cardHeight*n.Scale);
            topDown=PlannerRoutes.TopDown(Bounds(product),board.Nodes.Where(n=>siblings.Contains(n.Id)).Select(Bounds));
        }
        build?.Report(RecipeStep.Layout,placed.Count);
        MergeRecipeTree(new PlannerForest(board),placed,edges,0,0,null,root,topDown);
        int added=Board.Nodes.Count-board.Nodes.Count;
        return (true,added,WikiL10n.T($"已为「{root.Title}」展开合成树（新增 {added} 个材料节点，Ctrl+Z 可撤销）。",$"Expanded recipe tree for \"{root.Title}\" (+{added} nodes; Ctrl+Z to undo)."));
    }
    public TodoTask? OrganizeNodesToTodo(IReadOnlyList<string> nodeIds,string? customTitle=null,bool pinToHud=true)
    {
        var ids=nodeIds.ToHashSet(StringComparer.Ordinal);
        var nodes=Board.Nodes.Where(n=>ids.Contains(n.Id)).OrderBy(n=>n.Y).ThenBy(n=>n.X)
            .ThenBy(n=>n.Id,StringComparer.Ordinal).ToArray();
        if(nodes.Length==0) return null;
        if(nodes.Length==1) return todos.ImportNode(nodes[0],false,pinToHud);
        var forest=TodoForest.Build(nodes.Select(n=>n.Id).ToArray(),
            Board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow).Select(e=>(e.FromNodeId,e.ToNodeId)));
        var index=nodes.ToDictionary(n=>n.Id);
        var title=string.IsNullOrWhiteSpace(customTitle)?$"规划整理：{nodes[0].Title} 等 {nodes.Length} 项":customTitle.Trim();
        var root=forest.SingleRoot?index[forest.Nodes[0].Id]:new PlannerNode {Title=title};
        return todos.ImportGroup(root,index,forest,pinToHud);
    }

    public TodoTask? SendNodeToTodo(string nodeId,bool expandRecipe=false)
    {
        var node=Board.Nodes.Find(n=>n.Id==nodeId);
        return node is null ? null : todos.ImportNode(node,expandRecipe);
    }
}
