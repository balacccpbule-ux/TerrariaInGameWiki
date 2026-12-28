namespace TerrariaInGameWiki;

// Build on demand. Keep derived text out of the search index, source articles and translations.
internal static class ModArticle
{
    internal static string Describe(WikiEntry entry,IWikiRepository repo,Func<int,string> station)
    {
        if(entry.SourceMod=="Terraria" || entry.RuntimeData is not {} data)return "";
        var t=WikiL10n.T;
        var parts=new List<string>();
        string Item(int id)=>repo.ResolveLink(new(ItemId:id))?.Title??t("物品 ","Item ")+id;
        string Npc(int id)=>repo.ResolveLink(new(NpcId:id))?.Title??t("生物 ","NPC ")+id;
        string Few(IEnumerable<string> names)
        {
            var list=names.Distinct().Take(4).ToArray();
            return string.Join(t("、",", "),list.Take(3))+(list.Length>3?"…":"");
        }
        string Conditions(List<string> terms)=>terms.Count==0?"":t("（"," (")+Few(terms)+t("）",")");
        if(data.Item is {} i)
        {
            if(i.Damage>0)parts.Add(t($"基础伤害 {i.Damage}","Base damage "+i.Damage));
            if(i.Defense>0)parts.Add(t($"防御 +{i.Defense}","Defense +"+i.Defense));
            if(i.Accessory)parts.Add(t("饰品","Accessory"));
            if(i.Station)parts.Add(t("制作站","Crafting station"));
            var stats=string.Join("  ·  ",parts);
            parts.Clear();
            if(stats.Length>0)parts.Add(stats);
            if(RecipeRoute.Default(i,automaticBranch:true) is {} r)
            {
                string where=r.Stations.Count==0?t("徒手","By hand"):string.Join(" + ",r.Stations.Select(station));
                var materials=string.Join(" + ",r.Ingredients.Take(4).Select(x=>Item(x.ItemId)+
                    (x.Alternatives.Any(id=>id!=x.ItemId)?t("等"," or similar"):"")+" ×"+x.Stack));
                if(r.Ingredients.Count>4)materials+=t($" 等 {r.Ingredients.Count} 项",$" … ({r.Ingredients.Count} total)");
                if(materials.Length>0)parts.Add(t($"合成 ×{r.Stack}  ·  {where}\n材料　{materials}",$"{where} · Makes {r.Stack}\nMaterials  {materials}")+Conditions(r.Conditions));
            }
            if(i.DroppedBy.FirstOrDefault(d=>d.Rate>0) is {} drop)
                parts.Add(t("掉落来源 · ","Can drop from ")+Npc(drop.NpcId)+Conditions(drop.Conditions));
            if(i.SoldBy.FirstOrDefault() is {} offer)
                parts.Add(t("出售者 · ","Sold by ")+Npc(offer.NpcId)+Conditions(offer.Conditions));
            if(i.OpenedFrom.FirstOrDefault(x=>x.Rate>0) is {} box)
                parts.Add(t("开箱可得 · ","Found in ")+Item(box.ContainerItemId)+Conditions(box.Conditions));
            if(i.ShimmerFrom.Count>0)parts.Add(t("微光转化自 ","Shimmer from ")+Few(i.ShimmerFrom.Select(Item)));
            if(!ModDossier.HasSource(i))parts.Add(t("未查到常规来源。可在游戏内说明中找宝箱、事件或任务线索。","No registered source. Check the tooltip for chest, event or quest clues."));
            if(i.UsedIn.Count>0)parts.Add(t("可用于制作 ","Used to craft ")+Few(i.UsedIn.Select(x=>Item(x.ResultId))));
            if(i.ShimmerTo is int target)parts.Add(t("微光转化为 ","Shimmers into ")+Item(target));
            if(i.ContainsLoot.Any(x=>x.Rate>0))parts.Add(t("可能开出 ","Possible contents ")+Few(i.ContainsLoot.Where(x=>x.Rate>0).Select(x=>Item(x.ItemId))));
            if(parts.Count==0)parts.Add(t("具体获取条件见下方记录。","See source conditions below."));
        }
        else if(data.Npc is {} npc)
        {
            parts.Add(t($"生命 {npc.LifeMax}  ·  防御 {npc.Defense}  ·  伤害 {npc.Damage}",$"Life {npc.LifeMax} · Defense {npc.Defense} · Damage {npc.Damage}"));
            if(npc.Sells.Count>0)parts.Add(t("出售 ","Sells ")+Few(npc.Sells.Select(x=>Item(x.ItemId))));
            var drops=npc.Drops.Where(d=>d.Rate>0).Select(d=>Item(d.ItemId));
            if(drops.Any())parts.Add(t("可能掉落 ","Possible drops ")+Few(drops));
            else if(npc.Sells.Count==0)parts.Add(t("没有查到常规掉落。","No registered drops found."));
        }
        else if(data.Tile is {} tile && tile.PlacedBy.Count>0)
            parts.Add(t("用这些物品放置 ","Place using ")+Few(tile.PlacedBy.Select(Item)));
        else if(data.Buff is {} buff && !string.IsNullOrWhiteSpace(buff.Description))
            parts.Add(t(buff.IsDebuff?"减益 · ":"增益 · ",buff.IsDebuff?"Debuff · ":"Buff · ")+buff.Description);
        else parts.Add(ModDossier.Facts(entry,repo));
        return string.Join("\n",parts);
    }
}
