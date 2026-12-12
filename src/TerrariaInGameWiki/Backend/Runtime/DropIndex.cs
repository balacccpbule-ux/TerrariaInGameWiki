using System.Reflection;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;

namespace TerrariaInGameWiki;

internal sealed class DropIndex
{
    internal readonly Dictionary<int,List<WikiDrop>> ByNpc = [], ByItem = [];
    internal readonly Dictionary<int,List<WikiContainerDrop>> OpenedFrom = [], ContainsLoot = [];
    private readonly Dictionary<Type,FieldInfo[]> nestedFields = [];

    // ReportDroprates recursively visits both chains and nested choices. Inspect the graph
    // before calling it, without rolling loot or changing third-party rule instances.
    private bool SafeGraph(IItemDropRule root)
    {
        var path=new HashSet<IItemDropRule>(ReferenceEqualityComparer.Instance);
        int visits=0;
        bool Visit(IItemDropRule rule)
        {
            if(++visits>8192 || path.Count>=96 || !path.Add(rule)) return false;
            if(!nestedFields.TryGetValue(rule.GetType(),out var fields))
            {
                fields=rule.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                    .Where(f=>typeof(IItemDropRule).IsAssignableFrom(f.FieldType)
                        || typeof(IEnumerable<IItemDropRule>).IsAssignableFrom(f.FieldType)).ToArray();
                nestedFields[rule.GetType()]=fields;
            }
            foreach(var field in fields)
            {
                var value=field.GetValue(rule);
                if(value is IItemDropRule child && !Visit(child)) return false;
                if(value is IEnumerable<IItemDropRule> children && children.Any(c=>c!=null && !Visit(c))) return false;
            }
            foreach(var link in rule.ChainedRules)
                if(link.RuleToChain is {} child && !Visit(child)) return false;
            path.Remove(rule);
            return true;
        }
        return Visit(root);
    }

    internal DropIndex(Action<string> warn)
    {
        var reported=new Dictionary<IItemDropRule,List<DropRateInfo>>(ReferenceEqualityComparer.Instance);
        var descriptions=new Dictionary<IItemDropRuleCondition,string>(ReferenceEqualityComparer.Instance);
        string Describe(IItemDropRuleCondition condition)
        {
            if(descriptions.TryGetValue(condition,out var text)) return text;
            string? vanilla=condition.GetType().DeclaringType==typeof(Conditions)?condition.GetType().Name:null;
            try { text=LocalizedLabels.Condition(condition.GetConditionDescription(),vanilla,RuntimeNames.Chinese,"特殊掉落条件"); }
            catch(Exception ex)
            {
                text=LocalizedLabels.Condition(null,vanilla,RuntimeNames.Chinese,"特殊掉落条件");
                warn($"Missing loot description for {condition.GetType().Name}: {ex.Message}");
            }
            descriptions[condition]=text;
            return text;
        }
        List<DropRateInfo> CollectRule(IItemDropRule rule)
        {
            if(!reported.TryGetValue(rule,out var drops))
            {
                reported[rule]=drops=[];
                try
                {
                    if(SafeGraph(rule)) rule.ReportDroprates(drops,new DropRateInfoChainFeed(1f));
                    else warn($"Skipped cyclic or oversized loot rule {rule.GetType().Name}");
                }
                catch(Exception ex) { drops.Clear(); warn($"Skipped loot rule {rule.GetType().Name}: {ex.Message}"); }
            }
            return drops;
        }

        foreach(var npcId in ContentSamples.NpcsByNetId.Keys.Where(id=>id>0))
        {
            var specificRules=Main.ItemDropsDB.GetRulesForNPCID(npcId,includeGlobalDrops:false);
            var specificSet=new HashSet<IItemDropRule>(specificRules,ReferenceEqualityComparer.Instance);
            var allRules=Main.ItemDropsDB.GetRulesForNPCID(npcId,includeGlobalDrops:true);

            var primary=new List<WikiDrop>();
            var bagDrops=new List<WikiDrop>();
            var globalDrops=new List<WikiDrop>();
            var seenSpecificItems=new HashSet<int>();
            var seenBagIds=new HashSet<int>();

            foreach(var rule in specificRules)
            {
                foreach(var d in CollectRule(rule))
                {
                    var conditions=d.conditions?.Select(Describe).Distinct().ToList() ?? [];
                    var drop=new WikiDrop(npcId,d.itemId,d.stackMin,d.stackMax,d.dropRate,conditions);
                    primary.Add(drop);
                    seenSpecificItems.Add(d.itemId);
                    RecipeIndex.Add(ByItem,d.itemId,drop);

                    // Expand Boss Treasure Bag contents so Expert/Master exclusive drops (e.g. Shield of Cthulhu) are visible!
                    if(d.itemId>0 && d.itemId<ItemID.Sets.BossBag.Length && ItemID.Sets.BossBag[d.itemId] && seenBagIds.Add(d.itemId))
                    {
                        foreach(var bagRule in Main.ItemDropsDB.GetRulesForItemID(d.itemId))
                        {
                            foreach(var bd in CollectRule(bagRule))
                            {
                                if(bd.itemId==d.itemId) continue;
                                var bConds=bd.conditions?.Select(Describe).Distinct().ToList() ?? [];
                                if(!bConds.Contains("宝藏袋")) bConds.Insert(0,"宝藏袋");
                                var bDrop=new WikiDrop(npcId,bd.itemId,bd.stackMin,bd.stackMax,bd.dropRate,bConds);
                                bagDrops.Add(bDrop);
                                RecipeIndex.Add(ByItem,bd.itemId,bDrop);
                            }
                        }
                    }
                }
            }

            foreach(var rule in allRules)
            {
                if(specificSet.Contains(rule)) continue;
                foreach(var d in CollectRule(rule))
                {
                    var conditions=d.conditions?.Select(Describe).Distinct().ToList() ?? [];
                    if(!conditions.Contains("全局掉落")) conditions.Add("全局掉落");
                    var drop=new WikiDrop(npcId,d.itemId,d.stackMin,d.stackMax,d.dropRate,conditions);
                    globalDrops.Add(drop);
                    RecipeIndex.Add(ByItem,d.itemId,drop);
                }
            }

            primary.Sort((a,b)=>b.Rate.CompareTo(a.Rate));
            bagDrops.Sort((a,b)=>b.Rate.CompareTo(a.Rate));
            globalDrops.Sort((a,b)=>b.Rate.CompareTo(a.Rate));

            var ordered=new List<WikiDrop>(primary.Count+bagDrops.Count+globalDrops.Count);
            ordered.AddRange(primary);
            foreach(var bd in bagDrops)
            {
                if(!seenSpecificItems.Contains(bd.ItemId))
                    ordered.Add(bd);
            }
            ordered.AddRange(globalDrops);
            if(ordered.Count>0) ByNpc[npcId]=ordered;
        }

        foreach(var list in ByItem.Values)
            list.Sort((a,b)=>b.Rate.CompareTo(a.Rate));

        // Index Grab Bags, Fishing Crates, Lock Boxes, Presents, etc. so chest/crate items (e.g. Muramasa <- Golden Lock Box) show obtaining sources!
        foreach(var containerId in ContentSamples.ItemsByType.Keys.Where(id=>id>0))
        {
            if(containerId<ItemID.Sets.BossBag.Length && ItemID.Sets.BossBag[containerId]) continue;
            var rules=Main.ItemDropsDB.GetRulesForItemID(containerId);
            if(rules.Count==0) continue;
            foreach(var rule in rules)
            {
                foreach(var d in CollectRule(rule))
                {
                    if(d.itemId<=0 || d.itemId==containerId) continue;
                    var conditions=d.conditions?.Select(Describe).Distinct().ToList() ?? [];
                    var entry=new WikiContainerDrop(containerId,d.itemId,d.stackMin,d.stackMax,d.dropRate,conditions);
                    RecipeIndex.Add(OpenedFrom,d.itemId,entry);
                    RecipeIndex.Add(ContainsLoot,containerId,entry);
                }
            }
        }
        foreach(var list in OpenedFrom.Values)
            list.Sort((a,b)=>b.Rate.CompareTo(a.Rate));
        foreach(var list in ContainsLoot.Values)
            list.Sort((a,b)=>b.Rate.CompareTo(a.Rate));
    }
}
