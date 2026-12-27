using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal sealed record BackpackSlot(int Slot,int ItemId,string Title,int Stack)
{
    internal string Source {get;init;}=CarriedStock.MainBag;
    internal bool? Offered {get;init;}=true;
    internal bool ShootsArrows {get;init;}
    internal bool IsArrow {get;init;}
}

internal sealed partial class AgentWorkspace
{
    // Accept bare inventory lookups only. Questions about crafting, advice or changes still use the model.
    private static readonly Regex JustList=new(@"^(?:(?:请|麻烦|帮我|再|重新|现在|给我|打开|查看|看看|看下|看一下|看|读取|列出|列一下|检查|盘点|显示|一下|一下子|我|的|身上|当前)*背包(?:里|中|内|里面|的|都|有|什么|哪些|东西|物品|内容|清单|有什么|一下)*|(?:chongxin|chongx|zai|qing|bangwo|chakan|kankan|kan|wode|wod|wo|de)*beibao(?:li|you|shenme|dongxi|wupin)*|(?:show|list|check)(?:my)?(?:backpack|inventory))$",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    internal static bool IsBackpackLookup(string text)=>JustList.IsMatch(Pinyin.Key(text));

    internal static bool HasMagicStorage(string text)=>
        text.Contains("魔法存储") || text.Contains("魔法储存") || text.Contains("魔法存春") ||
        Pinyin.Key(text).Contains("magicstorage",StringComparison.Ordinal);
    private static bool HasOtherStorage(string text)=>HasMagicStorage(text) ||
        Regex.IsMatch(text,"仓|箱|工作站|储物|容器|储存|存储|库存|storage",RegexOptions.IgnoreCase);

    internal static bool BackpackScope(string question)
    {
        if(!Regex.IsMatch(question,"背包|行囊|物品栏|快捷栏|我身上|我带"))return false;
        string requested=string.Join("，",Regex.Split(question,@"[。！？?；;，,：:]").Where(s=>
            !Regex.IsMatch(s,@"^(?:请)?(?:排除|不含|不算|别算|别把|不要算|不要把|不计)|(?:箱|仓).*(?:留着|除外|不算)")));
        return !HasOtherStorage(requested);
    }
    internal static string? CountedBackpackText(string question)
    {
        if(!Regex.IsMatch(question,"背包|行囊|物品栏|身上|快捷栏") || !Regex.IsMatch(question,"多少|几个|几支|几块|几瓶|数量|报数|合计|数一数|只数|加起来"))return null;
        var clauses=Regex.Split(question,@"[。！？?；;，,：:]").Where(s=>!Regex.IsMatch(s,@"^(?:请)?(?:排除|不含|别算|别把|不要算|不计|不算)|(?:箱|仓).*(?:留着|除外|不算)")).ToArray();
        string scope=string.Join("，",clauses);
        if(HasOtherStorage(scope) || Regex.IsMatch(scope,"仓|箱|装备栏|合成|配方|制作|建议|打法|怎么|能否|够不够|够吗|需要|还差|还缺|拿出|放进|移到|丢掉|消耗|相比|最多|最少|一半|还剩|如果|几种|多少种|空格|还能放|上限|伤害|用途|怎么用|卖给|能用|能召|召唤|适合|应该|为什么|解释|说明哪|推荐|攻略|准备|解释|依据|评价|评估|召谁|哪一|规划|画板|待办|标记|添加|创建|记到|记下|删除|换算|合并成|想做|要做|请问还|还有什么"))return null;
        return scope;
    }

    internal static string? BagFilter(string question)
    {
        if(Regex.IsMatch(question,"包括|算上|所有背包|全部背包|各个背包"))return null;
        var tags=new List<string>();
        if(Regex.IsMatch(question,"主背包|原版背包|物品栏"))tags.Add(CarriedStock.MainBag);
        if(Regex.IsMatch(question,"大背包|更好的体验"))tags.Add(CarriedStock.BigBag);
        if(Regex.IsMatch(question,"万象行囊|万象背包|行囊"))tags.Add(CarriedStock.Satchel);
        return tags.Count==1?tags[0]:null;
    }
    internal string DescribeBackpackCounts(IReadOnlyList<WikiEntry> targets,bool totalOnly,string question="")
    {
        var (slots,_)=ReadBackpack();
        var source=BagFilter(question);
        Actions.Add("按背包格核对数量");
        return string.Join("\n",targets.Select(e=>{
            if(guard.Blocks(e))return AgentSpoilers.Hidden;
            int id=e.RuntimeData!.Item!.ItemId;
            var stacks=slots.Where(s=>s.ItemId==id && (source==null||s.Source==source)).ToArray();
            long total=stacks.Sum(s=>(long)s.Stack);
            if(!totalOnly && (source!=null||stacks.Any(s=>s.Source!=CarriedStock.MainBag))){
                var groups=stacks.GroupBy(s=>s.Source).Select(g=>CarriedStock.Label(g.Key)+" ×"+g.Sum(s=>(long)s.Stack));
                return stacks.Length==0?$"{CarriedStock.Label(source!)}未读到{e.Title}。":$"{e.Title}：{string.Join(" + ",groups)}，合计 {total} 个。";
            }
            return !totalOnly && stacks.Length>1?$"{e.Title}：{string.Join(" + ",stacks.Select(s=>s.Stack))}，合计 {total} 个。":$"{e.Title} ×{total}。";
        }));
    }

    private BackpackSlot[]? backpack;
    private (BackpackSlot[] Items,int Hidden) ReadBackpack()
    {
        backpack??=host.GetBackpack()?.ToArray()??throw new InvalidOperationException("当前无法读取玩家背包，请进入世界后重试。");
        var visible=backpack.Where(s=>!guard.Mentions(s.Title) && !guard.Mentions("item:"+s.ItemId) && !guard.Blocks(Item(s.ItemId))).ToArray();
        return (visible,backpack.Length-visible.Length);
    }

    internal BackpackSlot[] VisibleBackpack()=>ReadBackpack().Items;

    internal string DescribeBackpack()
    {
        var (items,hidden)=ReadBackpack();
        Actions.Add("读取背包清单");
        var lines=items.GroupBy(s=>s.ItemId).Select(group=>$"{group.First().Title} ×{group.Sum(s=>(long)s.Stack)}").ToArray();
        string result=lines.Length==0?(hidden==0?"背包是空的。":"背包中没有当前可显示的物品。"):
            $"背包共有 {items.Length} 个可见的非空格，{lines.Length} 种物品。\n"+string.Join("、",lines);
        return result+(hidden>0?"\n部分物品按剧情设置隐藏。":"");
    }

    internal object BackpackTotals(ToolArgs args)
    {
        var (items,_)=ReadBackpack();
        return new{scope="主背包和扩展背包实有量，不含个人银行或工作区箱子。分项已计入总量。",items=args.Array("items",true).Select(j=>{
            var a=new ToolArgs(j);var e=Require(a.Id("entry"));if(e.RuntimeData?.Item==null)throw new ArgumentException("请输入物品名称。");
            int n=a.Int("count",1,1,9999999);
            var matching=items.Where(i=>i.ItemId==e.RuntimeData.Item.ItemId).ToArray();
            long held=matching.Sum(i=>(long)i.Stack);
            return new{entry=Reference(e),required=n,backpack=held,missing=Math.Max(0,n-held),
                sources=matching.GroupBy(i=>i.Source).Select(g=>new{source=g.Key,held=g.Sum(s=>(long)s.Stack),
                    offered_for_crafting=g.Any(s=>s.Offered==null)?(long?)null:g.Where(s=>s.Offered==true).Sum(s=>(long)s.Stack)}).ToArray()};
        }).ToArray()};
    }

    private object BackpackForModel()
    {
        var (items,hidden)=ReadBackpack();
        return new {scope="主背包和扩展背包。扩展背包按来源合并，使用前可能要先取出。",items=items.GroupBy(s=>(s.Source,s.Slot,s.ItemId))
            .Select(g=>new {source=g.Key.Source,slot=g.Key.Slot>0?(int?)g.Key.Slot:null,title=g.First().Title,
                stack=g.Sum(s=>(long)s.Stack),offered=g.Any(s=>s.Offered==null)?(long?)null:g.Where(s=>s.Offered==true).Sum(s=>(long)s.Stack),entry_id=Item(g.Key.ItemId)?.Id}).ToArray(),some_hidden=hidden>0};
    }
}
