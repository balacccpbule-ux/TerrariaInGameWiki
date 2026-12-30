using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;

namespace TerrariaInGameWiki.UI;

internal sealed partial class ExplorationTrailSidebar
{
    private CancellationTokenSource? stopTree;
    private Task<List<TrailExpansion.Step>>? expanding;
    private string? treeRoot;

    internal void SelectRoute(WikiEntry owner,WikiRecipe recipe)
    {
        if(owner.RuntimeData?.Item?.ItemId!=recipe.ResultId)return;
        var item=nodes.Find(n=>n.EntryId==owner.Id);
        if(item==null){RecordVisit(owner,false);item=nodes[^1];}
        if(item.RouteIndex!=recipe.Index && treeRoot==item.Key)CancelExpansion();
        item.RouteIndex=recipe.Index;
    }

    private static void Attach(TrailNode child,TrailNode parent,bool product,EntityRelationKind kind,TrailRecipe route)
    {
        child.ParentKey=parent.Key;
        child.IsProduct=product;
        child.Branch=route;
        child.Kind=kind;
    }

    private void Connect(TrailNode node,string? preferred)
    {
        if(facade==null || facade.Repository.GetById(node.EntryId) is not {} entry)return;
        var map=nodes.ToDictionary(n=>n.Key);
        string Root(TrailNode n)
        {
            int left=map.Count;
            while(left-->0 && n.ParentKey is {} p && map.TryGetValue(p,out var next))n=next;
            return n.Key;
        }
        var links=new List<(TrailNode Other,bool Product,EntityRelationKind Kind,TrailRecipe Route)>();
        foreach(var other in nodes)
        {
            if(node.Key==other.Key || facade.Repository.GetById(other.EntryId) is not {} peer)continue;
            var kind=facade.Relations.EvaluateDirectDependency(peer,entry).Kind;
            bool product=kind==EntityRelationKind.None;
            if(product)kind=facade.Relations.EvaluateDirectDependency(entry,peer).Kind;
            if(kind==EntityRelationKind.None)continue;
            var route=TrailRecipe.Match((product?entry:peer).RuntimeData?.Item,
                (product?peer:entry).RuntimeData,(product?node:other).RouteIndex,kind);
            links.Add((other,product,kind,route));
        }
        foreach(var (other,product,kind,route) in links.OrderByDescending(l=>l.Other.Key==preferred)
            .ThenByDescending(l=>l.Kind==EntityRelationKind.DirectIngredient))
        {
            if(node.ParentKey==other.Key || other.ParentKey==node.Key)
            {
                if(other.Key==preferred)
                {
                    if(node.ParentKey==other.Key)Attach(node,other,product,kind,route);
                    else Attach(other,node,!product,kind,route);
                }
                continue;
            }
            if(Root(node)!=Root(other))
            {
                if(node.ParentKey==null){Attach(node,other,product,kind,route);continue;}
                if(other.ParentKey==null){Attach(other,node,!product,kind,route);continue;}
            }
            // Only actual direct ingredients can share a secondary dependency.
            if(kind==EntityRelationKind.DirectIngredient)
                ((product?other:node).OtherProducts??=[]).Add((product?node:other).Key);
        }
    }

    private static string Role(TrailNode n)
    {
        var b=n.Branch;
        string label=n.ParentKey==null ? WikiUi.T("目标","Goal") :
            n.IsProduct? WikiUi.T("成品","Product") : b.Station ? WikiUi.T("工作站","Station") :
            n.Kind==EntityRelationKind.ShimmerInput ? WikiUi.T("微光转化","Shimmer") :
            n.Kind is EntityRelationKind.DroppedBy or EntityRelationKind.NpcDrop ? WikiUi.T("掉落","Drop") :
            b.Choice ? WikiUi.T("任选其一","Any one") : WikiUi.T("材料","Material");
        if(b.Multiple && b.Number>0)label=WikiUi.T("配方 ","Recipe ")+b.Number+" · "+label;
        if(n.Needed>0) label+="  "+n.Covered+"/"+n.Needed;
        else if(!b.Station && b.Number>0)label+=" ×"+n.PlanCount;
        return label;
    }

    private void CancelExpansion()
    {
        var c=stopTree;stopTree=null;
        expanding=null;treeRoot=null;
        c?.Cancel();c?.Dispose();
    }

    private void ExpandActive()
    {
        if(expanding!=null){CancelExpansion();onStatusMessage(WikiUi.T("已取消列树","Expansion cancelled"));return;}
        var root=nodes.Find(n=>n.Key==activeKey);
        if(root==null || facade?.Repository.GetById(root.EntryId) is not {} entry)return;
        var data=entry.RuntimeData?.Item;
        var chosen=data?.CraftedFrom.Find(r=>r.Index==root.RouteIndex)??facade.Field.Best(data,facade)??RecipeRoute.Default(data,true);
        if(chosen==null || data==null){onStatusMessage(WikiUi.T("没有可展开的合成配方","No crafting recipe to expand"));return;}
        var stock=new Dictionary<int,int>(TerrariaInventory.Counts);
        var repo=facade.Repository;
        root.GeneratedBy=null;
        treeRoot=root.Key;
        var token=(stopTree=new()).Token;
        expanding=Task.Run(()=>TrailExpansion.Read(repo,entry,chosen,stock,token),token);
        onStatusMessage(WikiUi.T("少女祈祷中…","Weaving recipes…"));
    }

    private void FinishExpansion()
    {
        if(expanding is not {IsCompleted:true} job)return;
        var root=nodes.Find(n=>n.Key==treeRoot);
        try
        {
            if(root==null || job.IsCanceled)return;
            var rows=job.GetAwaiter().GetResult();
            RefreshGenerated(root,rows);
            var existing=nodes.DistinctBy(n=>n.EntryId).ToDictionary(n=>n.EntryId);
            var originalKeys=nodes.Select(n=>n.Key).ToHashSet();
            var branch=new TrailNode[rows.Count];
            var before=nodes.Count;
            var touched=new HashSet<string>();
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];var entry=row.Entry;
                if(!existing.TryGetValue(entry.Id,out var card))
                {
                    card=CreateTrailNode(entry,null,0,0);
                    card.GeneratedBy=root.Key;
                    existing.Add(entry.Id,card);nodes.Add(card);
                }
                branch[i]=card;
                if(touched.Add(card.Key)){card.Needed=0;card.Covered=0;}
                card.Needed=(int)Math.Min(int.MaxValue,(long)card.Needed+row.Needed);
                card.Covered=(int)Math.Min(int.MaxValue,(long)card.Covered+row.Covered);
                if(row.Route!=null)card.RouteIndex=row.Route.Index;
                if(row.Parent<0)continue;
                var target=branch[row.Parent];
                if(target==card || target.ParentKey==card.Key && target.IsProduct)continue;
                var owner=rows[row.Parent];
                var route=TrailRecipe.Match(owner.Entry.RuntimeData?.Item,entry.RuntimeData,
                    owner.Route?.Index,EntityRelationKind.DirectIngredient);
                if(card.ParentKey==target.Key || card.ParentKey==null && !AncestorOf(card,target))
                    Attach(card,target,false,EntityRelationKind.DirectIngredient,route);
                else if(target.ParentKey!=card.Key)(card.OtherProducts??=[]).Add(target.Key);
            }
            ClosePreview();ArrangeColumn();
            if(nodes.Count<=14)FitViewportToTree();
            else
            {
                var canvas=GetCanvasRect();
                var metrics=GetCardMetrics();
                viewZoom=Math.Clamp(canvas.Width/(metrics.W+132f),.55f,1f);
                viewOffset=new Vector2(36-root.X,24-root.Y);
            }
            onStatusMessage(WikiUi.Format("新增 {0} 项 · 备齐的分支已收起","Added {0} items · Stocked branches folded",nodes.Count-before));

            bool AncestorOf(TrailNode card,TrailNode target)
            {
                if(card.Key==root.Key)return true;
                if(!originalKeys.Contains(card.Key))return false;
                int left=nodes.Count;
                while(target.ParentKey is {} key && left-->0)
                {
                    if(key==card.Key)return true;
                    if(nodes.Find(n=>n.Key==key) is not {} parent)break;
                    target=parent;
                }
                return false;
            }
        }
        catch(Exception e){onStatusMessage(e.Message);}
        finally{CancelExpansion();}
    }

    // Re-expansion only replaces untouched automatic cards. Preserve the player's
    // own visits, dragged cards and unrelated branches, including shared materials.
    private void RefreshGenerated(TrailNode root,IReadOnlyList<TrailExpansion.Step> rows)
    {
        var retained=rows.Select(r=>r.Entry.Id).ToHashSet();
        var remove=nodes.Where(n=>n.GeneratedBy==root.Key && !n.Manual && !retained.Contains(n.EntryId))
            .Select(n=>n.Key).ToHashSet();
        if(remove.Count!=0)
        {
            nodes.RemoveAll(n=>remove.Contains(n.Key));
            foreach(var n in nodes)
            {
                n.OtherProducts?.ExceptWith(remove);
                if(n.ParentKey is {} p && remove.Contains(p))
                {
                    n.ParentKey=null;n.IsProduct=false;n.Kind=default;n.Branch=default;
                }
            }
            if(activeKey==null || remove.Contains(activeKey))activeKey=root.Key;
        }
        if(root.IsProduct)MakeTarget(root,nodes.ToDictionary(n=>n.Key));
    }

    // A pure Used In list is a comparison of siblings. Once a recipe chain
    // takes shape, its unique final product owns the branch, even if the
    // player started in the middle. A fork has no unique target: keep both
    // products on their own outgoing rail instead of guessing one.
    private void OrientChains()
    {
        if(!nodes.Any(n=>n.IsProduct))return;
        var map=nodes.ToDictionary(n=>n.Key);
        var products=nodes.Where(n=>n.ParentKey!=null && n.IsProduct &&
            n.Kind==EntityRelationKind.DirectIngredient).ToLookup(n=>n.ParentKey!);
        var recipes=nodes.Where(n=>!n.IsProduct && n.ParentKey!=null)
            .Select(n=>n.ParentKey!).ToHashSet();
        foreach(var start in nodes.Where(n=>n.ParentKey==null).ToArray())
        {
            var end=start;
            int steps=0;
            while(steps<map.Count && products[end.Key].Count()==1)
            {
                end=products[end.Key].First();
                steps++;
            }
            if(steps>1 || steps==1 && (recipes.Contains(start.Key) || recipes.Contains(end.Key)))
                MakeTarget(end,map);
        }
    }

    // Reverse only display ownership. The recipe, count and direction belong
    // to the same material -> product pair on either side of the operation.
    private static void MakeTarget(TrailNode root,IReadOnlyDictionary<string,TrailNode> map)
    {
        var chain=new List<(TrailNode Child,TrailNode Parent,bool Product,EntityRelationKind Kind,TrailRecipe Route)>();
        var cursor=root;
        while(cursor.ParentKey is {} key && map.TryGetValue(key,out var parent))
        {
            if(chain.Count>=map.Count)return;
            chain.Add((cursor,parent,!cursor.IsProduct,cursor.Kind,cursor.Branch));
            cursor=parent;
        }
        root.ParentKey=null;root.IsProduct=false;root.Kind=default;root.Branch=default;
        foreach(var edge in chain)
            Attach(edge.Parent,edge.Child,edge.Product,edge.Kind,edge.Route);
    }

    private void ReserveRow(TrailNode moved)
    {
        float h=GetCardMetrics().H;
        foreach(var other in nodes.Where(n=>n.Manual && n!=moved).OrderBy(n=>n.Y))
            if(moved.Y<other.Y+h*other.Scale+8 && other.Y<moved.Y+h*moved.Scale+8)
                moved.Y=other.Y+h*other.Scale+8;
    }
}
