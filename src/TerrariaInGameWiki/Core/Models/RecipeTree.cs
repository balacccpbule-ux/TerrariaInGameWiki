using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace TerrariaInGameWiki;

// Indices follow registered material slots breadth first. Keep the identity of the whole selected tree
// with every exported goal, so two equal materials under different parents keep distinct reservations.
internal sealed class RecipeTree
{
    internal sealed record Node(WikiEntry Item,WikiRecipe? Recipe,Ingredient? Ingredient,int Parent,int Slot,int Depth,int Nominal);
    internal sealed class State
    {
        internal int Needed,Owned,Crafts,FromPlanned;
        internal Dictionary<int,int> Used {get;}=[];
        internal bool DirectReady;
    }
    internal List<Node> Nodes {get;}=[];
    internal bool Limited {get;private set;}
    internal string Signature {get;}
    internal RecipeTree(IWikiRepository repo,WikiEntry root,WikiRecipe selected,int count)
    {
        Nodes.Add(new(root,selected,null,-1,-1,0,count));
        for(int i=0;i<Nodes.Count;i++)
        {
            var p=Nodes[i];if(p.Recipe==null)continue;
            if(p.Depth>=9 || Nodes.Count+p.Recipe.Ingredients.Count>256)
            {Limited=true;if(i!=0)Nodes[i]=p with {Recipe=null};continue;}
            var ancestors=new HashSet<int>();
            for(int a=i;a>=0;a=Nodes[a].Parent)ancestors.Add(Nodes[a].Item.RuntimeData!.Item!.ItemId);
            int crafts=RecipeRoute.Crafts(p.Nominal,p.Recipe);
            for(int slot=0;slot<p.Recipe.Ingredients.Count;slot++)
            {
                var ing=p.Recipe.Ingredients[slot];var child=GoalEntities.Item(repo,ing.ItemId);
                WikiRecipe? next=null;
                if(ing.Alternatives.Count==0 && !ancestors.Contains(ing.ItemId))
                    next=child.RuntimeData?.Item?.CraftedFrom.Where(r=>r.Stack>0 && r.Ingredients.Count>0 &&
                        !r.Ingredients.Any(g=>g.ItemId==ing.ItemId || ancestors.Contains(g.ItemId)))
                        .OrderBy(r=>r.Owner=="Terraria"?0:1).ThenBy(r=>r.Ingredients.Count)
                        .ThenBy(RecipeRoute.Key,StringComparer.Ordinal).FirstOrDefault();
                Nodes.Add(new(child,next,ing,i,slot,p.Depth+1,RecipeRoute.Needed(ing,crafts)));
            }
        }
        Signature=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",Nodes.Select(n=>n.Recipe==null?"-":RecipeRoute.Key(n.Recipe))))));
    }

    internal RecipeRequirement Requirement(int i)
    {
        var n=Nodes[i];var p=Nodes[n.Parent];var root=Nodes[0];
        return new(p.Item.Id,RecipeRoute.Key(p.Recipe!),n.Slot,RecipeRoute.Crafts(p.Nominal,p.Recipe!))
            {Position=new(root.Item.Id,RecipeRoute.Key(root.Recipe!),root.Nominal,i,Signature)};
    }

    internal State[] Allocate(IReadOnlyDictionary<int,int> inventory)
    {
        var left=new Dictionary<int,int>(inventory);
        var states=Nodes.Select(_=>new State()).ToArray();var surplus=new Dictionary<int,int>();
        foreach(var level in Enumerable.Range(0,Nodes.Count).GroupBy(i=>Nodes[i].Depth))
        {
            int[] ids=level.ToArray();
            var requirements=new Ingredient[ids.Length];
            for(int j=0;j<ids.Length;j++)
            {
                int i=ids[j];var n=Nodes[i];
                int needed=n.Parent<0?n.Nominal:RecipeRoute.Needed(n.Ingredient!,states[n.Parent].Crafts);
                states[i].Needed=needed;
                requirements[j]=n.Ingredient==null?new(n.Item.RuntimeData!.Item!.ItemId,needed,[]):n.Ingredient with {Stack=needed};
            }
            RecipeMaterials.Allocate(requirements,left,1,(slot,id,count)=>{
                var state=states[ids[slot]];state.Owned+=count;state.Used[id]=count;
            });
            foreach(int i in ids)
                foreach(var (id,count) in states[i].Used)left[id]-=count;
            foreach(int i in ids)
            {
                var n=Nodes[i];var s=states[i];int id=n.Item.RuntimeData!.Item!.ItemId;
                int missing=s.Needed-s.Owned;
                s.FromPlanned=Math.Min(missing,surplus.GetValueOrDefault(id));missing-=s.FromPlanned;
                if(s.FromPlanned>0)surplus[id]-=s.FromPlanned;
                if(n.Recipe==null || missing==0)continue;
                s.Crafts=RecipeRoute.Crafts(missing,n.Recipe);
                surplus[id]=(int)Math.Min(int.MaxValue,surplus.GetValueOrDefault(id)+(long)s.Crafts*n.Recipe.Stack-missing);
                s.DirectReady=true;
            }
        }
        if(Limited && Nodes.Count==1)states[0].DirectReady=false;
        for(int i=1;i<Nodes.Count;i++)
            if(states[i].Needed>states[i].Owned)states[Nodes[i].Parent].DirectReady=false;
        return states;
    }

    private sealed record Bill(RecipeTree Tree,State[] States);
    private static readonly ConditionalWeakTable<IReadOnlyDictionary<int,int>,ConditionalWeakTable<IWikiRepository,Dictionary<(string,string,int),Bill>>> Cache=new();
    internal static State? Progress(IWikiRepository repo,RecipeRequirement req,IReadOnlyDictionary<int,int> inventory)
    {
        if(req.Position is not {} pos || pos.Index<1 || pos.Count<1)return null;
        var item=repo.GetById(pos.Root);var rootRecipe=RecipeRoute.Find(item?.RuntimeData?.Item,pos.Key);
        if(rootRecipe==null || RecipeRoute.Find(repo.GetById(req.ProductEntryId)?.RuntimeData?.Item,req.RecipeKey)==null)return null;
        var cache=Cache.GetOrCreateValue(inventory).GetOrCreateValue(repo);
        lock(cache)
        {
            if(!cache.TryGetValue((pos.Root,pos.Key,pos.Count),out var bill))
            {
                var tree=new RecipeTree(repo,item!,rootRecipe,pos.Count);
                bill=new(tree,tree.Allocate(inventory));cache[(pos.Root,pos.Key,pos.Count)]=bill;
            }
            if(pos.Signature!=bill.Tree.Signature || pos.Index>=bill.Tree.Nodes.Count)return null;
            var n=bill.Tree.Nodes[pos.Index];var p=bill.Tree.Nodes[n.Parent];
            return n.Slot==req.Slot && p.Item.Id==req.ProductEntryId && RecipeRoute.Key(p.Recipe!)==req.RecipeKey?bill.States[pos.Index]:null;
        }
    }
}
