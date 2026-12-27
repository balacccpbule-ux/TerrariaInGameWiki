namespace TerrariaInGameWiki;

internal sealed partial class AgentWorkspace
{
    internal bool BackpackScopeOnly {get;set;}
    private WorkstationStorage? workshop;
    private IReadOnlyDictionary<int,int>? personal;
    private WorkstationStorage Workshop=>workshop??=host.GetWorkstationStorage?.Invoke()??WorkstationStorage.Unavailable;
    private IReadOnlyDictionary<int,int> Personal=>personal??=workshop?.PersonalAtCapture??host.Todos.PersonalMaterials();
    internal async System.Threading.Tasks.Task CaptureWorkshopInputs(System.Threading.CancellationToken token)
    {
        if(workshop!=null && personal!=null)return;
        var pending=await host.Dispatcher.Run(()=>host.GetWorkshopAsync?.Invoke(token)??System.Threading.Tasks.Task.FromResult(Workshop),token).ConfigureAwait(false);
        workshop=await pending.ConfigureAwait(false);
        if(workshop.PersonalAtCapture is {} captured)personal=captured;
        else await host.Dispatcher.Run(()=>Personal,token).ConfigureAwait(false);
    }

    internal (long Count,string Source,bool Partial)? CountForClaim(WikiEntry item,bool chest,bool bag,bool magic=false,string? source=null)
    {
        if(item.PrimaryIcon?.ResolvedId is not int id)return null;
        if(BackpackScopeOnly && chest)return null;
        if((bag || BackpackScopeOnly) && !chest)return backpack==null?null:(backpack.Where(i=>i.ItemId==id && (source==null || i.Source==source)).Sum(i=>(long)i.Stack),source==null?"背包":CarriedStock.Label(source),false);
        if(personal==null || workshop==null)return null;
        if(magic)
        {
            if(!workshop.ModStock.TryGetValue("MagicStorage",out var counts))return (0,"魔法存储",true);
            return (counts.GetValueOrDefault(id),"魔法存储",workshop.Scope!=ChestCoverage.Complete);
        }
        long stored=workshop.Items.GetValueOrDefault(id)?.Count??0;
        bool partial=workshop.Scope!=ChestCoverage.Complete;
        return chest?(stored,"工作区箱子",partial):((long)personal.GetValueOrDefault(id)+stored,"个人与工作区库存",partial);
    }
    internal async System.Threading.Tasks.Task CaptureFactInputs(bool bag,System.Threading.CancellationToken token)
    {
        if(!BackpackScopeOnly)await CaptureWorkshopInputs(token).ConfigureAwait(false);
        if((bag || BackpackScopeOnly) && backpack==null)backpack=await host.Dispatcher.Run(()=>host.GetBackpack()?.ToArray(),token).ConfigureAwait(false);
    }

    // Check only data already captured for this turn. Verification must not trigger live game reads on the worker.
    internal bool ObservedOwnership(WikiEntry item,bool chest)
    {
        if(item.PrimaryIcon?.ResolvedId is not int id)return false;
        if(BackpackScopeOnly)return !chest && backpack?.Any(s=>s.ItemId==id && s.Stack>0)==true;
        bool stored=workshop?.Items.TryGetValue(id,out var stock)==true && stock!.Count>0;
        return chest?stored:stored || personal?.GetValueOrDefault(id)>0 || backpack?.Any(s=>s.ItemId==id && s.Stack>0)==true;
    }
    internal static bool NeedsWorkshop(string question,string? previousAnswer=null)
    {
        string key=Pinyin.Key(question);
        string[] topics=["存储","储存","容器","存春","magicstorage","storage","配装","先换","装备和","家里","箱","储物","仓库","合成","制作","能做","能造","做什么","材料","缺什么","够不够","库存","缺多少","工作台","工作站","熔炉","装备建议","打造","备战","下一步",
            "xiangzi","xiangli","hecheng","zhizuo","cailiao","gongzuotai","ronglu","chest","craft"];
        if(topics.Any(key.Contains))return true;
        return previousAnswer!=null && (key is "可以" or "好" or "看看" or "帮我看看" or "查一下" or "继续" or "好啊" or "keyi" or "hao") &&
            topics.Any(previousAnswer.Contains);
    }

    private bool VisibleMaterial(ChestMaterial item)=>!guard.Mentions(item.Name) && !guard.Mentions("item:"+item.Id) && !guard.Blocks(Item(item.Id));
    private object MaterialTotals(ToolArgs args,ExchangeBudget energy)
    {
        var item=Require(args.Id("entry"));
        if(item.Kind!=WikiEntryKind.Item || item.PrimaryIcon?.ResolvedId is not int id)throw new ArgumentException();
        int required=args.Int("count",1,1,9999999),carried=Personal.GetValueOrDefault(id);
        int stored=Workshop.Items.TryGetValue(id,out var stock) && VisibleMaterial(stock)?stock.Count:0;
        long owned=(long)carried+stored;
        bool partial=Workshop.Scope!=ChestCoverage.Complete;
        var table=Workshop.Table;
        int proposed=energy.Reserve(id,(int)Math.Max(0,required-owned));
        return new {entry=Reference(item),required,personal=carried,
            backpack_included=Workshop.Backpack?.GetValueOrDefault(id),
            portable_bags_included=Workshop.Carried?.Sources(id),backpack_offered_for_crafting=Workshop.Carried?.Available(id),
            table_storage_included=Workshop.TablePhysical?.GetValueOrDefault(id),
            exchange_not_owned=table==null?null:new {table.Synced,balance=table.Synced?(ulong?)table.Balance:null,learned=table.Synced?(bool?)table.Prices.ContainsKey(id):null,
                unit_energy=table.Prices.TryGetValue(id,out var price)?(ulong?)price:null,planned_units=proposed,
                estimated_cost=(ulong)proposed*price,remaining_energy=table.Synced?(ulong?)energy.Remaining:null},
            station_chests=Workshop.Scope==ChestCoverage.Unobserved?(int?)null:stored,
            known_owned=owned,mod_storage_included=Workshop.SourcesFor(id),owned=partial?(long?)null:owned,missing=partial && owned<required?(long?)null:Math.Max(0,required-owned),
            unconfirmed=Math.Max(0,required-owned),storage_scope=Workshop.Coverage};
    }
    private bool VisibleRecipe(WikiRecipe recipe)=>!guard.Gated || !(guard.Blocks(Item(recipe.ResultId)) ||
        recipe.Ingredients.Any(i=>guard.Blocks(Item(i.ItemId)) || i.Alternatives.Any(id=>guard.Blocks(Item(id)))) ||
        recipe.Stations.Any(id=>guard.Mentions(host.StationName(id)) || guard.Blocks(host.Repo.ResolveLink(new(TileId:id)))) ||
        recipe.Conditions.Any(guard.Mentions));

    private object[]? suggested;
    private object[] Suggestions(IReadOnlyList<ChestMaterial> stock)
    {
        if(suggested!=null)return suggested;
        var owned=new Dictionary<int,int>(Personal);
        foreach(var item in stock)owned[item.Id]=(int)Math.Min(int.MaxValue,(long)owned.GetValueOrDefault(item.Id)+item.Count);
        var stations=Workshop.Stations.SelectMany(s=>s.CraftsAt).ToHashSet();
        var recipes=stock.SelectMany(s=>Item(s.Id)?.RuntimeData?.Item?.UsedIn??[]).DistinctBy(r=>r.Index)
            .Where(r=>r.Stations.All(stations.Contains) && r.Ingredients.Count>0)
            .Select(r=>(Recipe:r,Result:Item(r.ResultId))).Where(p=>p.Result!=null)
            .OrderByDescending(p=>p.Result!.RuntimeData?.Item?.Category is WikiItemCategory.Weapon or WikiItemCategory.Equipment or WikiItemCategory.Tool)
            .ThenBy(p=>p.Recipe.Conditions.Count).ThenBy(p=>p.Recipe.Index);
        var found=new List<object>();var results=new HashSet<int>();
        foreach(var (r,result) in recipes)
        {
            if(results.Contains(r.ResultId) || !RecipeMaterials.Covers(r.Ingredients,owned) || !VisibleRecipe(r))continue;
            results.Add(r.ResultId);
            found.Add(new {result=Reference(result),quantity=r.Stack,stations=r.Stations.Select(host.StationName).ToArray(),
                conditions=r.Conditions,recipe_index=r.Index,ingredient_kinds=r.Ingredients.Count,
                ingredients=r.Ingredients.Take(8).Select(i=>new {entry=Reference(Item(i.ItemId)),required=i.Stack,
                    available_alternatives=i.Alternatives.Where(id=>owned.GetValueOrDefault(id)>0).Take(4).Select(id=>Reference(Item(id))).ToArray()}).ToArray()});
            if(found.Count==12)break;
        }
        return suggested=found.ToArray();
    }

    internal object WorkshopReport(ToolArgs args)
    {
        var area=Workshop;
        var items=area.Items.Values.Where(VisibleMaterial).OrderByDescending(i=>i.Count).ThenBy(i=>i.Id).ToArray();
        return new {coverage=area.Coverage,magic_hearts_read=area.MagicHearts,table_synced=area.Table?.Synced,table_energy=area.Table is {Synced:true} table?(ulong?)table.Balance:null,storage_mods=area.ModStock.Keys,chest_count=area.ChestCount,
            stations=area.Stations.Select(s=>s.Type).Distinct().Where(id=>!guard.Mentions(host.StationName(id)) && !guard.Blocks(host.Repo.ResolveLink(new(TileId:id))))
                .Select(host.StationName).ToArray(),material_kinds=items.Length,
            materials=args.Page(items.Select(i=>new {title=i.Name,entry_id=Item(i.Id)?.Id,chest_count=i.Count,mod_storage_included=area.SourcesFor(i.Id),personal=Personal.GetValueOrDefault(i.Id)})),
            recipe_scope="最多 12 个使用箱中物品的单步配方示例；personal 包含背包、随身仓和已识别的随身模组储物，额外条件仍需满足。",
            material_ready_recipes=Suggestions(items)};
    }
}
