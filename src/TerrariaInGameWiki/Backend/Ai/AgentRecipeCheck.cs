using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal sealed record AiRouteOptions(AiVerifiedRecipe[] Choices,string? Notice)
{
    // The model sees observed quantities and exact shortages separately. A zero allocation
    // from an unsynchronized chest would otherwise look identical to a synchronized empty slot.
    internal object ProviderFacts()=>new{notice=Notice,choices=Choices.Select(r=>new {
        recipe_key=r.Key,r.Name,r.Owner,r.Yield,r.RequestedOutput,r.Stations,r.Conditions,
        storage_scope=r.Partial?(KnownMaterialCounts.Label(r.Scope)+"；仅统计本人及已同步箱子"):"已核实工作区",
        synced_chests=r.SyncedChestCount,materials=r.Materials.Select(m=>new{m.Name,m.Needed,known_allocated=m.Credited,
            exact_shortfall=r.Partial && m.Credited<m.Needed?(int?)null:m.Needed-m.Credited,m.Alternatives}),
        steps=r.Steps?.Select(s=>new{s.Index,s.Parent,s.Name,s.Crafts,s.Output,s.Stations,s.Conditions,
            materials=s.Materials.Select(m=>new{m.Name,m.Needed,personal=m.Personal,
                station_chests=r.Scope==ChestCoverage.Unobserved?null:m.ObservedChestStock,chest_allocated=r.Scope==ChestCoverage.Unobserved?(int?)null:m.Storage,known_allocated=m.Credited,
                planned=m.Planned,exact_shortfall=r.Partial && m.Missing>0?(int?)null:m.Missing,unconfirmed=m.Missing,m.Alternatives})}),
        r.TreeIncomplete})};
    internal AiVerifiedRecipe? Select(string? response)
    {
        if(Choices.Length==0)return null;
        // A model can select only an offered stable key; it never supplies ingredients or counts.
        if(Choices.Length>1 && !string.IsNullOrWhiteSpace(response))
        {
            string payload=AiPlanParser.SplitPayload(response).Payload;
            if(payload.Length>0)
            {
                try
                {
                    using var doc=JsonDocument.Parse(payload);
                    if(doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty("recipe_key",out var key) &&
                        key.ValueKind==JsonValueKind.String && Choices.FirstOrDefault(c=>string.Equals(c.Key,key.GetString(),StringComparison.OrdinalIgnoreCase)) is {} selected)
                        return selected;
                }
                catch(JsonException) { /* An incomplete choice falls back to the best locally verified route. */ }
            }
        }
        return Choices[0];
    }
    internal string Answer(AiVerifiedRecipe? recipe,string question)
    {
        if(recipe==null)return Notice??WikiL10n.T("未找到已注册的匹配配方。","No matching recipe is registered.");
        if(recipe.Steps is {Length:0})return WikiL10n.T($"已核实库存中已有足够的{recipe.Name}，本次目标已满足。",$"You already have enough {recipe.Name} for this goal.");
        string summary=recipe.Summary();
        if(WikiL10n.IsChinese && Regex.IsMatch(question,"在哪|哪里|哪儿|哪做|制作站|工作站|什么站"))
            summary=summary.TrimEnd('。')+"，"+(recipe.Stations.Length==0?"可以徒手制作":"制作站是"+string.Join("、",recipe.Stations))+"。";
        string instruction=recipe.BatchLine() is {} batch?
            batch+"\n"+summary:summary+"\n"+recipe.Instructions();
        return instruction+(Notice==null?"":"\n"+Notice)+(recipe.Steps==null?"":"\n"+recipe.RouteText());
    }
}

internal sealed partial class AgentWorkspace
{
    internal static bool WantsRecipe(string q)=>Regex.IsMatch(q,@"合成|配方|多级路线|制作路线|怎么做|怎样做|如何制作|能做什么|可以做什么|能做哪些|做得出|做得了|升级成|制作.{1,32}(?:要|用|需要|缺|材料)|hecheng|\b(?:craft|recipe|recipes|crafting (?:tree|recipe)|how (?:do I|can I|to) make|need to make)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool RefersToRecipe(string q)=>Regex.IsMatch(q,"这条|那条|刚才的|刚才那|这个做法|上一条|还缺|现在够|现在齐|重新核对");
    internal static bool FormulaClaim(string s)=>Regex.IsMatch(s,"合成(?:为|出|成)|(?:能|可|继续|就|来)合成|(?:升级|制作)成|配方是|合成需要|用.+(?:做出|制作)|[=＝]");
    internal bool ApplyBoundRecipe(AiVerifiedRecipe route,bool board,bool todo)
    {
        if(host.Repo.GetById(route.ProductId)?.RuntimeData?.Item is not {} item || RecipeRoute.Find(item,route.Key)==null)return false;
        if(board){P.GenerateSelectedRecipeTree(item.ItemId,route.Key,route.GoalCount);Actions.Add("按已核验配方规划");}
        if(todo){T.AddSelectedRecipeTask(item.ItemId,route.Key,route.GoalCount);Actions.Add("按已核验配方创建待办");}
        return board || todo;
    }
    private AiVerifiedRecipe WithTree(AiVerifiedRecipe verified,WikiEntry root,WikiRecipe recipe,IReadOnlyDictionary<int,int> stock,bool allSteps)
    {
        var tree=new RecipeTree(host.Repo,root,recipe,verified.GoalCount);
        var states=tree.Allocate(stock);
        var personalLeft=new Dictionary<int,int>(Personal);
        var amounts=new AiStepMaterial[states.Length];
        for(int i=0;i<states.Length;i++)
        {
            var s=states[i];int personal=0;
            foreach(var (id,qty) in s.Used)
            {
                int take=Math.Min(personalLeft.GetValueOrDefault(id),qty);
                personal+=take;personalLeft[id]=personalLeft.GetValueOrDefault(id)-take;
            }
            var n=tree.Nodes[i];
            int? chestStock=null;
            if(Workshop.Scope!=ChestCoverage.Unobserved && n.Ingredient is {} slot)
            {
                long qty=Workshop.Items.GetValueOrDefault(slot.ItemId)?.Count??0;
                foreach(int id in slot.Alternatives)qty+=Workshop.Items.GetValueOrDefault(id)?.Count??0;
                chestStock=(int)Math.Min(int.MaxValue,qty);
            }
            amounts[i]=new(n.Item.Title,s.Needed,personal,s.Owned-personal,s.FromPlanned){EntryId=n.Item.Id,ObservedChestStock=chestStock,
                Alternatives=n.Ingredient?.Alternatives.Select(id=>Item(id)?.Title??$"物品 #{id}").ToArray()??[]};
        }
        var children=Enumerable.Range(1,states.Length-1).ToLookup(i=>tree.Nodes[i].Parent);
        bool incomplete=tree.Limited;
        var steps=new List<AiRecipeStep>();var visibleParents=new HashSet<int>{-1};
        for(int i=0;i<states.Length;i++)
        {
            if(!allSteps && i!=0)break;
            var n=tree.Nodes[i];var s=states[i];
            if(!visibleParents.Contains(n.Parent) || n.Recipe is not {} r)continue;
            if(!VisibleRecipe(r)){incomplete|=s.Crafts>0;continue;}
            visibleParents.Add(i);
            if(s.Crafts==0)continue;
            steps.Add(new(i,n.Parent,n.Item.Id,RecipeRoute.Key(r),n.Item.Title,s.Crafts,
                (int)Math.Min(int.MaxValue,(long)s.Crafts*r.Stack),r.Stations.Select(host.StationName).ToArray(),
                r.Conditions.ToArray(),children[i].Select(j=>amounts[j]).ToArray()));
        }
        return verified with {Steps=steps.ToArray(),TreeSignature=tree.Signature,TreeIncomplete=incomplete};
    }

    private static bool Uses(WikiRecipe recipe,int id)=>recipe.Ingredients.Any(i=>i.ItemId==id || i.Alternatives.Contains(id));

    internal AiRouteOptions? VerifyRecipes(string q,IReadOnlyList<WikiEntry> mentioned,AiVerifiedRecipe? previous,bool incidental=false)
    {
        bool follow=previous!=null && RefersToRecipe(q);
        if(!incidental && !WantsRecipe(q) && !follow)return null;
        var items=mentioned.Where(e=>e.Kind==WikiEntryKind.Item && e.RuntimeData?.Item!=null && !guard.Blocks(e)).ToArray();
        WikiEntry? target=null;
        bool preferMod=Regex.IsMatch(q,"模组(?:新增|添加|替代|路线|配方)|替代配方|新增配方|新增的做法");
        bool preferVanilla=q.Contains("原版配方") || q.Contains("原版路线");
        foreach(var e in items.Reverse())
        {
            string title=Regex.Escape(e.Title);
            if(Regex.IsMatch(q,@"\b(?:craft|make|build|recipe for)\s+(?:(?:the|a|an|some|[0-9]+)\s+)?"+title+
                @"(?:es|s)?\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant) ||
                Regex.IsMatch(q,@"(?:合成|制作|做出|升级成|核对|查一下|查)\s*"+RecipeOutputCount.OutputPrefix+@"[「【*\[]*"+title) ||
                Regex.IsMatch(q,title+@"[」】*\]]*(?:的.{0,8}配方|.{0,5}(?:怎么|如何|怎样)(?:做|合成|制作)|.{0,3}配方)"))
            {target=e;break;}
        }
        if(target==null && follow)target=host.Repo.GetById(previous!.ProductId);
        if(target==null && items.Length==1 && !Regex.IsMatch(q,"能做什么|能做哪些|用来做|用于合成"))target=items[0];
        if(target==null && items.Length>1)
            target=items.LastOrDefault(e=>e.RuntimeData!.Item!.CraftedFrom.Any(r=>items.Any(m=>m!=e && Uses(r,m.RuntimeData!.Item!.ItemId))));
        if(incidental && target==null)return new([],"未核实这条合成路线。");
        bool broad=target==null && items.Length==0;
        if(broad && !Regex.IsMatch(q,"能(?:合成|做|制作)(?:什么|哪些)|材料可以做什么|能做哪些"))
            return Regex.IsMatch(q,"配方|合成") && !q.Contains("规划")?
                new([],WikiL10n.T("没有定位到可核实的成品，请告诉我准确的物品名称。","Which item do you want to craft? Please use its exact name.")):null;
        if(target!=null && guard.Blocks(target))return new([],AgentSpoilers.Hidden);
        var stock=new Dictionary<int,int>(Personal);
        foreach(var m in Workshop.Items.Values.Where(VisibleMaterial))
            stock[m.Id]=(int)Math.Min(int.MaxValue,(long)stock.GetValueOrDefault(m.Id)+m.Count);
        bool multi=!incidental && target!=null && (Regex.IsMatch(q,"多级|逐层|每一步|每步|各步|整条|全路线|完整路线|分支|各层|合成路线|制作路线") ||
            follow && previous?.Steps!=null);
        int? requested=target==null || incidental?null:RecipeOutputCount.Read(q,target,items.Length==1 || follow);
        bool reuse=follow && previous!.ProductId==target?.Id && requested==null;
        requested??=reuse?previous!.RequestedOutput:null;
        int wanted=requested??1;
        int goal=reuse?previous!.GoalCount:requested!=null && target?.RuntimeData?.Item is {} product?
            (int)Math.Min(int.MaxValue,(long)stock.GetValueOrDefault(product.ItemId)+wanted):wanted;
        if(reuse && requested!=null && target?.RuntimeData?.Item is {} continued)
            wanted=Math.Max(0,goal-stock.GetValueOrDefault(continued.ItemId));
        var inputs=items.Where(e=>e!=target).Select(e=>e.RuntimeData!.Item!.ItemId).Distinct().ToArray();
        IEnumerable<WikiRecipe> possible=target!=null?target.RuntimeData?.Item?.CraftedFrom??[]:
            (inputs.Length>0?inputs.AsEnumerable():stock.Keys).SelectMany(id=>Item(id)?.RuntimeData?.Item?.UsedIn??[]);
        bool pinned=follow && previous!.ProductId==target?.Id && !preferMod && !preferVanilla &&
            !Regex.IsMatch(q,"换|改用|另一|别的|其他");
        var pool=possible.DistinctBy(r=>r.Index).ToArray();
        var namedOwners=pool.Select(r=>r.Owner).Where(s=>s!="Terraria" && q.Contains(s,StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates=pool.Where(r=>r.Ingredients.Count>0 && r.Stack>0 &&
            (namedOwners.Count==0 || namedOwners.Contains(r.Owner)) && (!preferMod || r.Owner!="Terraria") && (!preferVanilla || r.Owner=="Terraria") &&
            (!pinned || namedOwners.Count>0 || RecipeRoute.Key(r)==previous!.Key) && (target!=null || inputs.All(id=>Uses(r,id))));
        // Start from registered reverse indices. Evaluate cheap material predicates before checking large spoiler sets.
        var ranked=candidates.Select(r=>(Recipe:r,Matches:inputs.Count(id=>Uses(r,id)),Ready:wanted==0 || RecipeMaterials.Covers(r.Ingredients,stock,RecipeRoute.Crafts(wanted,r))))
            .Where(p=>(!broad || p.Ready) && VisibleRecipe(p.Recipe))
            .OrderByDescending(p=>p.Matches).ThenByDescending(p=>p.Ready)
            .ThenBy(p=>p.Recipe.Recovery).ThenBy(p=>p.Recipe.Conditions.Count).ThenBy(p=>p.Recipe.Index);
        var choices=new List<AiVerifiedRecipe>();int bestMatches=-1;bool bestReady=false,recovery=false;
        foreach(var p in ranked)
        {
            if(choices.Count!=0 && (p.Matches!=bestMatches || p.Ready!=bestReady || (target!=null && p.Recipe.Recovery!=recovery)))break;
            var r=p.Recipe;var result=Item(r.ResultId);if(result==null)continue;
            int crafts=RecipeRoute.Crafts(wanted,r);
            var credit=RecipeMaterials.Allocate(r.Ingredients,stock,crafts);
            var material=r.Ingredients.Select((i,n)=>new AiRecipeMaterial(Item(i.ItemId)?.Title??$"物品 #{i.ItemId}",RecipeRoute.Needed(i,crafts),(int)credit[n],
                i.Alternatives.Select(id=>Item(id)?.Title??$"物品 #{id}").ToArray())).ToArray();
            bestMatches=p.Matches;bestReady=p.Ready;recovery=r.Recovery;
            var verified=new AiVerifiedRecipe(result.Id,RecipeRoute.Key(r),result.Title,r.Owner,(int)Math.Min(int.MaxValue,(long)r.Stack*crafts),material,r.Stations.Select(host.StationName).ToArray(),
                r.Conditions.ToArray(),Workshop.Scope!=ChestCoverage.Complete){SyncedChestCount=Workshop.Scope==ChestCoverage.Complete?null:Workshop.ChestCount,
                    RequestedOutput=requested,PlanTarget=requested.HasValue?goal:null};
            if(multi || requested.HasValue)verified=WithTree(verified,result,r,stock,multi);
            choices.Add(verified);
            if(choices.Count==4)break;
        }
        if(choices.Count==0 && !WikiL10n.IsChinese)return new([],pinned?"The previous recipe is no longer available.":
            target!=null?$"I could not verify a matching recipe for {target.Title}.":inputs.Length>0?
            "No registered recipe uses all those materials together.":"No available recipe matches the verified inventory.");
        if(choices.Count==0)return new([],pinned?"上次选定的配方在当前游戏中已不可用。":target!=null?
            $"当前注册配方中未找到「{target.Title}」符合要求的做法。":inputs.Length>0?"当前注册配方中未找到同时使用所列材料的单步做法。":"已核实的库存中未找到材料齐备的可见配方。");
        string? notice=!multi && target!=null && bestMatches<inputs.Length?WikiL10n.T("所列材料不能全部用于这条配方。","Some of those materials are not used in this recipe."):null;
        if(notice!=null && choices.Count==1 && target!.RuntimeData?.Item is {} chosenItem && RecipeRoute.Find(chosenItem,choices[0].Key) is {} chosen)
        {
            var unused=items.Where(e=>e.Id!=target.Id && !Uses(chosen,e.RuntimeData!.Item!.ItemId)).Select(e=>e.Title);
            notice=WikiL10n.IsChinese?string.Join("、",unused)+"不用于这条配方。":"Not used in this recipe — "+string.Join(", ",unused)+".";
        }
        return new(choices.ToArray(),notice);
    }
}
