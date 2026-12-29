using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

// These records are reference material only. They never enter RecipeIndex, stock or crafting logic.
internal sealed record CommunityPack(int Schema,string Id,string Name,string Version,CommunityEntry[] Items,
    Dictionary<string,string>? Mods=null);
internal sealed record CommunityEntry(string Id,string Title,string Text="",string Alias="",CommunityRecipe[]? Recipes=null);
internal sealed record CommunityRecipe(string Source,CommunityMaterial[] Materials,int Output=1,string Station="",string Conditions="");
internal sealed record CommunityMaterial(string Id,int Count);
internal sealed record LiveItem(string Entry,string Title,WikiRecipe[] Recipes);
internal sealed class CommunityRuntime
{
    internal readonly Dictionary<string,LiveItem> Items=new(StringComparer.Ordinal);
    internal readonly Dictionary<int,string> Keys=[];
    internal readonly Dictionary<string,string> Entries=new(StringComparer.Ordinal);
    internal readonly Dictionary<string,string> Mods=new(StringComparer.Ordinal);
    internal void Add(string key,WikiEntry entry){
        var it=entry.RuntimeData!.Item!;
        Items[key]=new(entry.Id,entry.Title,it.CraftedFrom.ToArray());
        Keys[it.ItemId]=key;Entries[entry.Id]=key;
    }
    internal bool Matches(LiveItem target,CommunityRecipe recipe)=>target.Recipes.Any(r=>
        r.Stack==recipe.Output && r.Ingredients.Count==recipe.Materials.Length &&
        // Compare material multisets. Multiple ingredient slots and alternative recipes must not be summed.
        recipe.Materials.Select(x=>(x.Id,x.Count)).OrderBy(x=>x.Id,StringComparer.Ordinal).ThenBy(x=>x.Count)
            .SequenceEqual(r.Ingredients.Select(i=>(Id:Keys.GetValueOrDefault(i.ItemId,"?"),Count:i.Stack))
                .OrderBy(x=>x.Id,StringComparer.Ordinal).ThenBy(x=>x.Count)));
}
internal enum ReferenceStatus { MaterialsMatch, Different, NoRecipe, NotLoaded }
internal sealed class CommunityIndex
{
    internal readonly CommunityPack Pack;
    internal readonly Dictionary<string,CommunityEntry> Rows;
    internal readonly Dictionary<CommunityRecipe,ReferenceStatus> Checks=[];
    internal readonly int Matched,Missing,Unknown,Duplicate,Conflicts;
    internal readonly string[] Versions;
    internal readonly CommunityRuntime Live;
    internal CommunityIndex(CommunityPack data,CommunityRuntime live){
        CommunityReader.Validate(data);
        Live=live;Rows=new(StringComparer.Ordinal);
        foreach(var e in data.Items){
            if(!Rows.TryAdd(e.Id,e)){
                if(!JsonSerializer.SerializeToUtf8Bytes(e).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(Rows[e.Id])))
                    throw new InvalidDataException(WikiUi.T("同一物品有两条不同记录，请合并后再导入。","Merge conflicting duplicate item records first."));
                Duplicate++;continue;
            }
            if(live.Items.TryGetValue(e.Id,out var target))Matched++;
            else if(!live.Mods.ContainsKey(e.Id.Split('/')[0]))Missing++;
            else Unknown++;
            foreach(var r in e.Recipes??[]){
                var status=target==null?ReferenceStatus.NotLoaded:target.Recipes.Length==0?ReferenceStatus.NoRecipe:
                    live.Matches(target,r)?ReferenceStatus.MaterialsMatch:ReferenceStatus.Different;
                Checks[r]=status;
                if(status is ReferenceStatus.NoRecipe or ReferenceStatus.Different)Conflicts++;
            }
        }
        Pack=data with {Items=Rows.Values.ToArray()};
        Versions=(data.Mods??[]).Where(m=>live.Mods.TryGetValue(m.Key,out var ver)&&ver!=m.Value)
            .Select(m=>$"{m.Key} {m.Value} → {live.Mods[m.Key]}").ToArray();
    }
    internal string NameOf(string id)=>Live.Items.GetValueOrDefault(id)?.Title??Rows.GetValueOrDefault(id)?.Title??id;
    internal string Materials(IEnumerable<CommunityMaterial> items,int max=16){
        var rows=items.Take(max+1).ToArray();
        return string.Join(" · ",rows.Take(max).Select(x=>NameOf(x.Id)+" ×"+x.Count))+(rows.Length>max?" …":"");
    }
    // Explain a delta only when the comparison is unambiguous. Never transfer these amounts into the planner.
    internal string Difference(CommunityEntry e,CommunityRecipe recipe){
        if(Checks[recipe]!=ReferenceStatus.Different||!Live.Items.TryGetValue(e.Id,out var item)||item.Recipes.Length!=1)return "";
        var live=item.Recipes[0];
        var counts=new Dictionary<string,long>(StringComparer.Ordinal);
        foreach(var x in recipe.Materials)counts[x.Id]=counts.GetValueOrDefault(x.Id)+x.Count;
        foreach(var i in live.Ingredients){
            string key=Live.Keys.GetValueOrDefault(i.ItemId,"?");
            counts[key]=counts.GetValueOrDefault(key)-i.Stack;
        }
        var changes=new List<string>();
        if(live.Stack!=recipe.Output)changes.Add(WikiUi.T($"产量 {recipe.Output} → 本局 {live.Stack}",$"Output {recipe.Output} → live {live.Stack}"));
        foreach(var x in counts.Where(k=>k.Value!=0).Take(8))
            changes.Add((x.Value>0?WikiUi.T("资料多列 ","Reference adds "):WikiUi.T("资料少列 ","Reference lacks "))+NameOf(x.Key)+" ×"+Math.Abs(x.Value));
        if(counts.Count(k=>k.Value!=0)>8)changes.Add("…");
        return string.Join("  ·  ",changes);
    }
    internal string Current(CommunityEntry e){
        if(!Live.Items.TryGetValue(e.Id,out var target))return WikiUi.T("本局未匹配，不能用于合成规划。","Not matched in this game. Reference only.");
        if(target.Recipes.Length==0)return WikiUi.T("本局没有登记配方。","No registered recipe in this game.");
        return string.Join(" / ",target.Recipes.Take(2).Select(r=>Materials(r.Ingredients.Select(i=>
            new CommunityMaterial(Live.Keys.GetValueOrDefault(i.ItemId,"?"),i.Stack)))))+
            (target.Recipes.Length>2?WikiUi.T(" … 更多见物品页"," … more in game"):"");
    }
    internal IEnumerable<(int Rank,CommunityEntry Entry)> Search(string query){
        var q=query.Trim();
        if(Live.Entries.TryGetValue(q,out var resolved))q=resolved;
        if(q.StartsWith("item:",StringComparison.Ordinal))q=q[5..];
        if(Rows.TryGetValue(q,out var row))return new[]{(0,row)}.AsEnumerable();
        int Score(CommunityEntry e){
            const StringComparison cmp=StringComparison.OrdinalIgnoreCase;
            if(q.Length==0)return 0;
            if(e.Title.Equals(q,cmp)||e.Alias.Equals(q,cmp)||e.Id.Equals(q,cmp))return 0;
            if(e.Title.StartsWith(q,cmp)||e.Alias.StartsWith(q,cmp))return 1;
            if(e.Title.Contains(q,cmp)||e.Alias.Contains(q,cmp)||e.Id.Contains(q,cmp))return 2;
            return e.Text.Contains(q,cmp)?3:4;
        }
        return Pack.Items.Select(e=>(Score(e),e)).Where(x=>x.Item1<4);
    }
}
internal record InstalledReference(CommunityIndex Data,bool Enabled=true,bool AllowAI=false);
internal sealed record CommunityHit(CommunityIndex Index,CommunityEntry Row);
internal sealed class CommunityLibrary
{
    internal readonly string Imports;
    internal readonly CommunityRuntime Runtime;
    private readonly string settings;
    private readonly object gate=new();
    private volatile InstalledReference[] installed=[];
    internal InstalledReference[] Packs=>installed;
    private InstalledReference[]? undo;
    internal bool CanUndo=>undo!=null;
    internal bool CanAsk=>installed.Any(x=>x.Enabled && x.AllowAI);
    internal bool Has(string entry)=>Runtime.Entries.TryGetValue(entry,out var key) &&
        installed.Any(x=>x.Enabled&&x.Data.Rows.ContainsKey(key));
    private sealed record Saved(CommunityPack Pack,bool Enabled,bool AllowAI);
    internal Task Loading {get;}
    internal CommunityLibrary(string folder,CommunityRuntime runtime){
        Runtime=runtime;
        string home=Path.Combine(folder,"Community");
        Imports=Path.Combine(home,"Imports");
        settings=Path.Combine(home,"library.json");
        Loading=!File.Exists(settings)?Task.CompletedTask:Task.Run(()=>{
            var list=CommunityReader.ReadSaved<Saved[]>(settings);
            if(list.Length>12)throw new InvalidDataException();
            installed=list.Select(x=>new InstalledReference(new(x.Pack,Runtime),x.Enabled,x.AllowAI)).ToArray();
        });
    }
    internal Task<CommunityIndex> Preview(string file,CancellationToken ct=default)=>Task.Run(()=>{
        var data=CommunityReader.ReadFile(file,ct);
        ct.ThrowIfCancellationRequested();
        return new CommunityIndex(data,Runtime);
    },ct);
    private Task Save(Func<InstalledReference[],InstalledReference[]> change,bool reverting=false)=>Task.Run(async()=>{
        await Loading.ConfigureAwait(false);
        lock(gate){
            var next=change(installed);
            if(next.Length>12 || next.Sum(p=>p.Data.Rows.Count)>100000)
                throw new InvalidDataException(WikiUi.T("最多启用 12 份资料、共 10 万条。请先移除旧资料。","Limit of 12 packs and 100,000 entries. Remove an older pack first."));
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            var tmp=settings+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    JsonSerializer.Serialize(f,next.Select(x=>new Saved(x.Data.Pack,x.Enabled,x.AllowAI)),CommunityReader.Options);
                    if(f.Position>CommunityReader.MaxLibrary)throw new InvalidDataException(WikiUi.T("资料库总量超限。","Library size limit exceeded."));
                    f.Flush(true);
                }
                File.Move(tmp,settings,true);
                undo=reverting?null:installed;
                installed=next;
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    });
    internal Task Install(CommunityIndex data)=>Save(old=>[new(data),..old.Where(p=>p.Data.Pack.Id!=data.Pack.Id)]);
    internal Task Toggle(InstalledReference pack,bool ai)=>Save(old=>old.Select(x=>!ReferenceEquals(x,pack)?x:
        ai?x with {AllowAI=x.Enabled&&!x.AllowAI}:x with {Enabled=!x.Enabled,AllowAI=false}).ToArray());
    internal Task Remove(InstalledReference pack)=>Save(old=>old.Where(x=>!ReferenceEquals(x,pack)).ToArray());
    // Recover content, never silently restore revoked grants or inherit consent on a different version.
    internal Task Undo()=>Save(old=>undo?.Select(p=>p with {AllowAI=p.AllowAI&&old.Any(v=>v.Data==p.Data&&v.AllowAI)}).ToArray()??old,true);
    internal CommunityHit[] Search(string query,int limit=6,bool ai=false,string? pack=null,int offset=0)=>
        installed.Where(x=>x.Enabled&&(!ai||x.AllowAI)&&(pack==null||x.Data.Pack.Id==pack))
            .SelectMany(x=>x.Data.Search(query).Select(m=>(m.Rank,x.Data,m.Entry))).OrderBy(x=>x.Rank)
            .Skip(offset).Take(limit).Select(x=>new CommunityHit(x.Data,x.Entry)).ToArray();
}
