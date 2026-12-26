namespace TerrariaInGameWiki;

internal static class ModDossier
{
    internal static bool HasSource(ItemRuntimeInfo i)=>i.CraftedFrom.Count+i.DroppedBy.Count+i.SoldBy.Count+i.OpenedFrom.Count+i.ShimmerFrom.Count>0;
    internal static string Facts(WikiEntry e,IWikiRepository repo,IReadOnlyDictionary<int,int>? stock=null)
    {
        var t=WikiL10n.T;
        if(e.RuntimeData?.Item is {} item){
            var sources=new List<string>();
            if(item.CraftedFrom.Count>0)sources.Add(t($"合成 {item.CraftedFrom.Count}",$"Recipes {item.CraftedFrom.Count}"));
            if(item.DroppedBy.Count>0)sources.Add(t($"掉落 {item.DroppedBy.Count}",$"Drops {item.DroppedBy.Count}"));
            if(item.SoldBy.Count>0)sources.Add(t($"商店 {item.SoldBy.Count}",$"Shops {item.SoldBy.Count}"));
            if(item.OpenedFrom.Count>0)sources.Add(t("开箱","Containers"));
            if(item.ShimmerFrom.Count>0)sources.Add(t("微光","Shimmer"));
            if(sources.Count==0)sources.Add(t("获取方式待确认","Source unknown"));
            int uses=item.UsedIn.Select(r=>r.ResultId).Distinct().Count();
            if(uses>0)sources.Add(t($"可制作 {uses} 种物品",$"Used in {uses} items"));
            if(stock!=null){
                int count=stock.GetValueOrDefault(item.ItemId);
                sources.Add(t($"已查到库存 {count}",$"Known stock {count}"));
                if(KnownMaterialCounts.Scope(stock)!=ChestCoverage.Complete)sources.Add(t("部分仓储未知","Storage incomplete"));
            }
            string summary=string.Join("  ·  ",sources);
            if(RecipeRoute.Default(item,automaticBranch:true) is {} recipe){
                var ingredients=recipe.Ingredients.Take(4).Select(i=>
                    (repo.ResolveLink(new(ItemId:i.ItemId))?.Title??t("未识别材料","Unknown ingredient"))+
                    (i.Alternatives.Any(a=>a!=i.ItemId)?t("等"," etc."):"")+" ×"+i.Stack);
                summary+="\n"+t("配方示例  ","Recipe  ")+string.Join(" + ",ingredients)+(recipe.Ingredients.Count>4?" …":"");
                if(recipe.Stations.Count>0)summary+="  ·  "+string.Join(" / ",recipe.Stations.Select(i=>repo.ResolveLink(new(TileId:i))?.Title??t("特殊制作站","Special station")));
            }
            void Names(string label,IEnumerable<WikiLinkTarget> links)
            {
                var names=links.Select(x=>repo.ResolveLink(x)?.Title).OfType<string>().Distinct().Take(4).ToArray();
                if(names.Length>0)summary+="\n"+label+" · "+string.Join(" / ",names);
            }
            Names(t("掉落自","Dropped by"),item.DroppedBy.Where(x=>x.Rate>0).Select(x=>new WikiLinkTarget(NpcId:x.NpcId)));
            Names(t("出售者","Vendors"),item.SoldBy.Select(x=>new WikiLinkTarget(NpcId:x.NpcId)));
            Names(t("开箱来源","Containers"),item.OpenedFrom.Select(x=>new WikiLinkTarget(ItemId:x.ContainerItemId)));
            Names(t("微光原物","Shimmer inputs"),item.ShimmerFrom.Select(x=>new WikiLinkTarget(ItemId:x)));
            Names(t("用途","Used for"),item.UsedIn.Select(x=>new WikiLinkTarget(ItemId:x.ResultId)));
            if(!HasSource(item))summary+="\n"+t("可能来自世界生成、任务或脚本，未登记不代表无法获得。","Check world generation, quests or scripts. No registered source does not mean unobtainable.");
            return summary;
        }
        if(e.RuntimeData?.Npc is {} npc)return t($"生命 {npc.LifeMax}  ·  防御 {npc.Defense}  ·  已登记掉落 {npc.Drops.Count}  ·  特殊行为待确认",
            $"Life {npc.LifeMax} · Defense {npc.Defense} · Registered drops {npc.Drops.Count} · Special behavior unknown");
        if(e.RuntimeData?.Buff is {} buff)return buff.IsDebuff?t("减益效果 · 持续时间由来源决定","Debuff · Duration depends on source"):t("增益效果 · 持续时间由来源决定","Buff · Duration depends on source");
        if(e.RuntimeData?.Tile is {} tile)return t($"可放置此物块的物品 {tile.PlacedBy.Count} 种",$"Placed by {tile.PlacedBy.Count} items");
        return t("特殊机制待确认","Special mechanics not confirmed");
    }
    internal static string Research(string mod,int mode,WikiEntry? entry=null)
    {
        string goal=mode switch{
            1=>WikiL10n.T("结合当前进度、已装备物品和已核实库存，找一件现在值得换的装备，列出材料和限制。","Suggest one upgrade based on progress, equipped items and known stock. Include requirements."),
            2=>WikiL10n.T("选择一个当前可达的制作目标，查实际配方并为它新建规划板，展开材料。","Choose one achievable goal, verify its recipe, then create a board and expand it."),
            3=>WikiL10n.T($"查词条 {entry?.Id} 的来源、用途和使用限制。哪些能核实，哪些还不清楚？",$"Check the sources, uses and restrictions of {entry?.Id}. What is unknown?"),
            4=>WikiL10n.T("列出已登记的 Boss 及可核实的掉落。没有资料时不要猜测召唤条件。","List known bosses and drops. Never invent summon requirements."),
            _=>WikiL10n.T("用本地数据介绍该模组增加了哪些内容，推荐两个可查的物品作为起点。","Summarize this mod's additions with two concrete items to start with.")
        };
        return WikiL10n.T("【模组研究】","[Mod research] ")+"@"+mod+"  "+goal+
            WikiL10n.T(" 请分清游戏数据、Wiki 资料、AI 推断和待确认内容。"," Distinguish game data, Wiki sources, inference and unknowns.");
    }
}
