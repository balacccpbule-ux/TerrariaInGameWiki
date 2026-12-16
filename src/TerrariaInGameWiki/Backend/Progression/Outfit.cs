using System.Text.Json;

namespace TerrariaInGameWiki;

internal enum OutfitSlot { Main, Backup, Head, Body, Legs, Accessory }
internal enum OutfitMode { Hint, Overview, Full }
internal enum OutfitStyle { Balanced, Easy, Ambitious }
internal sealed record OutfitPart(OutfitSlot Slot, GearChoice Choice, int Group, int Alternatives)
{
    internal int Id => Choice.Entry.RuntimeData!.Item!.ItemId;
    internal bool Owned => Choice.Equipped || Choice.Personal > 0 || Choice.Stored > 0;
    internal string State => Choice.Equipped ? "已装备" : Choice.Personal > 0 ? "随身持有"
        : Choice.Stored > 0 ? "在仓库" : Choice.IngredientsReady
            ? Choice.StationFound && Choice.Recipe!.Conditions.Count == 0 ? "材料已齐" : "核对条件"
        : Choice.Partial ? "库存未核实" : Choice.Missing is long n ? $"缺 {n} 件材料"
        : Choice.DropNpc.HasValue ? "可查掉落" : "查看来源";
    internal WikiLinkTarget Target => new(EntryId: Choice.Entry.Id, ItemId: Id);
}

// Each row is a set of interchangeable choices. The three armor pieces always move together.
internal sealed record OutfitGroup(OutfitSlot Slot, string[][] Options);
internal sealed record OutfitPreset(string Name, string Role, ProgressionStageId Stage, string Mod,
    OutfitGroup[] Groups, string Advice, string Difficulty = "", string MinimumVersion = "")
{
    internal bool Matches(ProgressionStageId stage, string role, string difficulty, Func<string,Version?> version) =>
        stage == Stage && Role == role && (Difficulty.Length == 0 || Difficulty == difficulty) &&
        (Mod == "Terraria" || version(Mod) is {} active && (MinimumVersion.Length == 0 ||
            Version.TryParse(MinimumVersion,out var min) && active >= min)) &&
        // An imported pack may omit "mod" or mix sources. Each slot needs one
        // usable alternative, including all three items of a single armor set.
        Groups.All(group=>group.Options.Any(row=>row.All(key=>{
            int slash=key.IndexOf('/');
            return slash>0 && (key[..slash]=="Terraria" || version(key[..slash])!=null);
        })));

    internal static OutfitGroup Single(OutfitSlot slot, params string[] keys) =>
        new(slot,keys.Select(k=>new[]{k}).ToArray());

    // Local data only. A broken file cannot disable built-in sets or trigger code or network access.
    internal static OutfitPreset Parse(string json)
    {
        using var doc=JsonDocument.Parse(json,new(){MaxDepth=8});
        JsonElement root=doc.RootElement;
        string Value(string key,string fallback="")=>root.TryGetProperty(key,out var x)?x.GetString()??"":fallback;
        static bool Key(string s)=>s.Length is >0 and <=128 && s.Split('/').Length==2 &&
            s.Split('/').All(a=>a.Length>0 && a.All(ch=>char.IsLetterOrDigit(ch)||ch=='_'));
        string[] Items(JsonElement row,int count=0)
        {
            var keys=row.EnumerateArray().Select(e=>e.GetString()??"").ToArray();
            if(keys.Length is <1 or >10 || count!=0 && keys.Length!=count || !keys.All(Key) ||
                keys.Distinct().Count()!=keys.Length)throw new InvalidDataException("物品或部位数量无效");
            return keys;
        }
        string name=Value("name"),role=Value("role"),difficulty=Value("difficulty"),mod=Value("mod","Terraria"),
            min=Value("minimumVersion"),advice=Value("advice");
        if(string.IsNullOrWhiteSpace(name)||name.Length>32 || advice.Length>90 || (name+advice).Any(char.IsControl) ||
            !Enum.GetNames<ProgressionStageId>().Contains(Value("stage")) ||
            !(Enum.GetNames<PlayerClassRole>().Contains(role)||OutfitCatalog.SpecialRole(role)) ||
            difficulty is not ("" or "Classic" or "Expert" or "Master" or "Journey") ||
            !Key(mod+"/_") || min!="" && !Version.TryParse(min,out _))throw new InvalidDataException("配装条件无效");
        var armor=root.GetProperty("armor").EnumerateArray().Select(a=>Items(a,3)).ToArray();
        var acc=root.GetProperty("accessories").EnumerateArray().Select(a=>Single(OutfitSlot.Accessory,Items(a))).ToArray();
        if(armor.Length is <1 or >6 || acc.Length is <1 or >5)throw new InvalidDataException("护甲或饰品组数量无效");
        return new(name,role,Enum.Parse<ProgressionStageId>(Value("stage")),mod,
            [Single(OutfitSlot.Main,Items(root.GetProperty("main"))),Single(OutfitSlot.Backup,Items(root.GetProperty("backup"))),
             new(OutfitSlot.Head,armor),..acc],advice,difficulty,min);
    }

    internal static List<OutfitPreset> ReadFolder(string folder,Action<string> invalid)
    {
        List<OutfitPreset> sets=[];
        try
        {
            if(!Directory.Exists(folder))return sets;
            foreach(string file in Directory.EnumerateFiles(folder,"*.json").Order(StringComparer.Ordinal).Take(64))
            {
                try
                {
                    if(new FileInfo(file).Length>32768)throw new InvalidDataException("预设过大");
                    sets.Add(Parse(File.ReadAllText(file)));
                }
                catch(Exception ex) when(ex is IOException or JsonException or InvalidOperationException or
                    KeyNotFoundException or UnauthorizedAccessException or InvalidDataException)
                {invalid(Path.GetFileName(file));}
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){invalid("Loadouts");}
        return sets;
    }
}

internal sealed record Outfit(OutfitPreset Preset,OutfitPart[] Parts,int Skipped)
{
    internal int Owned => Parts.Count(p=>p.Owned);
    internal int Total => Parts.Length+Skipped;
    internal OutfitPart? Priority => Parts.Where(p=>!p.Owned)
        .OrderBy(p=>p.Choice.IngredientsReady?0:1)
        .ThenBy(p=>p.Slot is OutfitSlot.Head or OutfitSlot.Body or OutfitSlot.Legs &&
            Parts.Count(x=>x.Group==p.Group && x.Owned)==2?0:1).ThenBy(p=>p.Choice.Missing??long.MaxValue).FirstOrDefault();

    internal static Outfit Build(OutfitPreset preset,OutfitStyle style,IReadOnlyDictionary<int,int> overrides,
        Func<string,OutfitSlot,WikiEntry?> resolve,WorldProgressSnapshot world,IReadOnlySet<int> equipped,WorkstationStorage stock)
    {
        List<OutfitPart> parts=[];
        int skipped=0;
        var used=new HashSet<int>();
        // Build the inventory and station index once per refresh, even for large storage networks.
        var resolved=new Dictionary<(string Key,OutfitSlot Slot),WikiEntry?>();
        foreach(var group in preset.Groups)
            foreach(var option in group.Options)
                for(int i=0;i<option.Length;i++)
                {
                    var slot=group.Slot==OutfitSlot.Head?(OutfitSlot)((int)OutfitSlot.Head+i):group.Slot;
                    if(!resolved.ContainsKey((option[i],slot)))resolved[(option[i],slot)]=resolve(option[i],slot);
                }
        var available=LoadoutAdvisor.Suggest(resolved.Values.OfType<WikiEntry>(),false,PlayerClassRole.Mixed,world,
            equipped,stock,false,curated:true).ToDictionary(c=>c.Entry.Id);
        for(int g=0;g<preset.Groups.Length;g++)
        {
            var group=preset.Groups[g];
            var slots=group.Slot==OutfitSlot.Head?new[]{OutfitSlot.Head,OutfitSlot.Body,OutfitSlot.Legs}:[group.Slot];
            var options=new List<GearChoice[]>();
            foreach(var keys in group.Options)
            {
                if(keys.Length!=slots.Length)continue;
                var row=keys.Select((k,i)=>resolved[(k,slots[i])]).OfType<WikiEntry>()
                    .Select(e=>available.GetValueOrDefault(e.Id)).OfType<GearChoice>().ToArray();
                if(row.Length!=keys.Length || row.Any(c=>used.Contains(c.Entry.RuntimeData!.Item!.ItemId)) ||
                    row.Select(c=>c.Entry.Id).Distinct().Count()!=row.Length)continue;
                options.Add(row);
            }
            if(options.Count==0){skipped+=slots.Length;continue;}
            static int Cost(GearChoice c)=>c.Equipped?0:c.Personal>0?1:c.Stored>0?2:c.IngredientsReady?
                c.StationFound && c.Recipe!.Conditions.Count==0?4:6:c.DropNpc.HasValue?9:10;
            if(style==OutfitStyle.Easy)options=options.OrderBy(r=>r.Sum(Cost))
                .ThenBy(r=>r.Sum(c=>Math.Min(10000,c.Missing??10000))).ToList();
            else if(style==OutfitStyle.Balanced)options=options.OrderBy(r=>r.All(c=>Cost(c)<=2)?0:1).ToList();
            var chosen=options[Math.Max(0,overrides.GetValueOrDefault(g))%options.Count];
            for(int i=0;i<slots.Length;i++)
            {
                var part=new OutfitPart(slots[i],chosen[i],g,options.Count);
                parts.Add(part);used.Add(part.Id);
            }
        }
        return new(preset,parts.ToArray(),skipped);
    }

    internal int AddMissing(IPlannerService planner)
    {
        var board=planner.CurrentBoard;
        var seen=board.Nodes.Select(n=>n.ItemId??n.LinkTarget?.ItemId??0).ToHashSet();
        var nodes=Parts.Where(p=>!p.Owned && seen.Add(p.Id))
            .Select((p,i)=>new PlannerImportNode("slot"+i,p.Choice.Entry.Title,p.Choice.Entry.PrimaryIcon,p.Target,p.Id)
                {OffsetX=i%3*260,OffsetY=i/3*116}).ToArray();
        if(nodes.Length==0)return 0;
        float top=board.Nodes.Count==0?80:board.Nodes.Max(n=>n.Y+112*n.Scale)+40;
        return planner.PasteSubgraph(nodes,[],80,top).Count;
    }

    internal string Ask(string stage,string role,OutfitMode mode)
    {
        string route=Preset.Mod=="Terraria"?"":"，按"+Preset.Name+"路线";
        string lead=$"我在{stage}玩{role}{route}，请结合世界难度、装备和库存，";
        if(mode==OutfitMode.Hint)return lead+"仅提示下一个提升方向，不点名后续装备或首领。只给建议，不改画板和待办。";
        string list=string.Join("、",Parts.Select(p=>p.Choice.Entry.Title+"（"+p.State+"）"));
        return lead+"核实这套候选的获取条件："+list+"。"+
            (mode==OutfitMode.Full?"列出优先升级顺序、替代品与材料来源。":"先说最值得换的一件，给个省事替代。")+
            "只给建议，不改画板和待办。";
    }
}
