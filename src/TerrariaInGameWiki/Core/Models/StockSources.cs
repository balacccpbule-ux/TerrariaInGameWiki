namespace TerrariaInGameWiki;

// Only physical items enter recipe reservations. A quote spends a hypothetical shared budget.
internal sealed record ExchangeStock(ulong Balance,IReadOnlyDictionary<int,ulong> Prices,bool Synced=true)
{
    internal int Affordable(int id,ulong available)=>Prices.TryGetValue(id,out var price) && price>0 && Synced
        ?(int)Math.Min((ulong)int.MaxValue,available/price):0;
    internal string Hint(int id)
    {
        if(!Synced)return WikiUi.T("转化桌未同步","Table not synced");
        if(!Prices.TryGetValue(id,out var price))return "";
        if(price==0)return WikiUi.T("转化桌已学 · 暂不可兑","Learned · unavailable");
        return WikiUi.T($"转化桌 · 单价 {price} 能量 · 余额 {Balance} · 单项预算可兑 {Affordable(id,Balance)}",
            $"Table · {price} energy each · balance {Balance} · up to {Affordable(id,Balance)} alone");
    }
}
internal sealed class ExchangeBudget(ExchangeStock? table)
{
    internal ulong Remaining {get;private set;}=table?.Balance??0;
    internal int Reserve(int id,int missing)
    {
        if(table==null || missing<=0)return 0;
        int count=Math.Min(missing,table.Affordable(id,Remaining));
        if(count>0)Remaining-=(ulong)count*table.Prices[id];
        return count;
    }
}

internal sealed partial record WorkstationStorage
{
    internal ExchangeStock? Table {get;init;}
    internal IReadOnlyDictionary<int,int>? Backpack {get;init;}
    internal CarriedStock? Carried {get;init;}
    internal IReadOnlyDictionary<int,int>? TablePhysical {get;init;}
    internal int? MagicHearts {get;init;}
    internal bool MagicTerminal {get;init;}
    internal bool SameOrigins(WorkstationStorage other)
    {
        static bool Equal<T>(IReadOnlyDictionary<int,T>? a,IReadOnlyDictionary<int,T>? b) where T:struct =>
            ReferenceEquals(a,b) || a!=null && b!=null && a.Count==b.Count &&
            a.All(kv=>b.TryGetValue(kv.Key,out var n) && n.Equals(kv.Value));
        return MagicHearts==other.MagicHearts && MagicTerminal==other.MagicTerminal &&
            Table?.Balance==other.Table?.Balance && Table?.Synced==other.Table?.Synced &&
            Equal(Table?.Prices,other.Table?.Prices) && Equal(Backpack,other.Backpack) && Equal(TablePhysical,other.TablePhysical) &&
            (Carried?.SameBags(other.Carried)??other.Carried==null) &&
            ModStock.Count==other.ModStock.Count && ModStock.All(k=>Equal(k.Value,other.ModStock.GetValueOrDefault(k.Key)));
    }
    internal string Describe(int id,bool showCoverage=true)
    {
        List<string> parts=[];
        void Add(string zh,string en,int count){if(count>0)parts.Add(WikiUi.T(zh,en)+" ×"+count);}
        int pack=Backpack?.GetValueOrDefault(id)??0,table=TablePhysical?.GetValueOrDefault(id)??0;
        if(Carried?.Sources(id) is {} bags){
            Add("主背包","Inventory",Carried.InventoryOnly(id));
            foreach(var (mod,qty) in bags){
                string extra=qty.Unknown>0?WikiUi.T("（供料未知）"," (availability unknown)"):
                    qty.Offered<qty.Owned?WikiUi.T($"（参与合成 {qty.Offered}）",$" ({qty.Offered} for crafting)"):"";
                parts.Add(CarriedStock.Label(mod)+" ×"+qty.Owned+extra);
            }
        }
        else Add("背包","Bag",pack);
        Add("随身仓","Personal",Math.Max(0,(PersonalAtCapture?.GetValueOrDefault(id)??0)-pack-table));
        Add("转化桌实物","Table storage",table);
        var sources=SourcesFor(id);
        Add("家园箱","Chests",Math.Max(0,(Items.GetValueOrDefault(id)?.Count??0)-sources.Values.Sum()));
        foreach(var (mod,n) in sources)Add(mod=="MagicStorage"?"魔法存储":mod,mod=="MagicStorage"?"Magic Storage":mod,n);
        if(showCoverage && Scope!=ChestCoverage.Complete)parts.Add(WikiUi.T("其余未核实","Other storage unverified"));
        if(Table?.Hint(id) is {Length:>0} quote)parts.Add(quote);
        return string.Join("  ·  ",parts);
    }
    internal string RangeLabel(bool all,bool multi)
    {
        if(multi && MagicHearts is int count)
        {
            if(count==0)return MagicTerminal?
                WikiUi.T("联机 · 当前终端未同步或无权访问","Multiplayer · This terminal is not synced or access is restricted."):
                WikiUi.T("联机 · 请靠近魔法存储核心或打开有权限的终端","Multiplayer · Move closer to a Magic Storage heart or open an accessible terminal.");
            return MagicTerminal?WikiUi.T("联机 · 魔法存储仅计当前终端已同步的物品","Multiplayer · Magic Storage counts synced items from the open terminal only."):
                WikiUi.T($"联机 · 附近 60×60 格内已同步的魔法存储核心 ×{count}",$"Multiplayer · Synced Magic Storage hearts within 60×60 tiles: {count}");
        }
        string range=multi?WikiUi.T("联机 · 仅已同步且有权访问","Multiplayer · synced and accessible only"):
            all?WikiUi.T("跨基地工作区","All workshops"):WikiUi.T("当前工作区 · 玩家或工作站周围 60×60 格，含已打开的核心","Current workshop · nearby 60×60 or open heart");
        if(MagicHearts is int hearts)range+=hearts==0?WikiUi.T(" · 未读到魔法存储核心"," · No Magic Storage heart read"):
            WikiUi.T($" · 已读魔法存储核心 {hearts}",$" · Magic Storage hearts read: {hearts}");
        if(Scope!=ChestCoverage.Complete)range+=WikiUi.T(" · 总量未知"," · Partial totals");
        return range;
    }
}
