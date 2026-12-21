namespace TerrariaInGameWiki;

public sealed class WikiSearchEngine : IWikiSearchEngine
{
    private volatile WikiSearchEngine? display;
    private readonly Pinyin phonetics;
    private readonly IReadOnlyDictionary<string,string>? displayNames;
    internal void RefreshTerms(IEnumerable<WikiEntry> source)
        =>display=new WikiSearchEngine(source,phonetics,showModContent,displayNames,display??this);
    private record Indexed(WikiEntry Entry, string Id, string Title, string English, string[] Aliases,
        string[] Full, string[] Initials, string Summary, string[] Headings, string SortKey);
    internal ModSource? Source(string? id)=>(display?.mods??mods).Find(id);
    internal ModSource[] Sources(string filter)=>(display?.mods??mods).Directory(filter,showModContent());

    private static bool Description(string text)=>text.StartsWith('#') || text.StartsWith('＃');
    private static string? DescriptionLine(Indexed row,string phrase)
    {
        if (phrase.Length==0 || row.Entry.RuntimeData?.Item is not {} item) return null;
        return item.Tooltip.FirstOrDefault(s=>!string.IsNullOrEmpty(s) && s.Contains(phrase,StringComparison.OrdinalIgnoreCase))
            ?? row.Entry.Names?.RawTips.FirstOrDefault(s=>s.Contains(phrase,StringComparison.OrdinalIgnoreCase));
    }
    private readonly List<Indexed> rows;
    private readonly Dictionary<string, Indexed[]> bySource;
    private readonly Dictionary<int, Indexed> itemsById = [];
    private readonly Func<bool> showModContent;
    private readonly ModSearchCatalog mods;

    public WikiSearchEngine(IEnumerable<WikiEntry> entries,Pinyin pinyin) : this(entries,pinyin,()=>true) { }
    internal WikiSearchEngine(IEnumerable<WikiEntry> entries,Pinyin pinyin,Func<bool> showModContent,
        IReadOnlyDictionary<string,string>? displayNames = null,WikiSearchEngine? previous=null)
    {
        this.showModContent=showModContent;
        phonetics=pinyin;this.displayNames=displayNames;
        var prior=previous?.rows.ToDictionary(r=>r.Entry.Id);
        rows = entries.Select(e => {
            if(prior!=null&&prior.TryGetValue(e.Id,out var old)&&ReferenceEquals(old.Entry,e))return old;
            var forms = e.Aliases.Prepend(e.Title).SelectMany(pinyin.Expand).ToArray();
            return new Indexed(e,Pinyin.Key(e.Id),Pinyin.Key(e.Title),Pinyin.Key(e.EnglishTitle),
                e.Aliases.Select(Pinyin.Key).ToArray(),forms.Select(f=>f.Full).Distinct().ToArray(),
                forms.Select(f=>f.Initials).Distinct().ToArray(),Pinyin.Key(e.Summary),
                e.Sections.Where(s=>s.Id!="wiki-source").Select(s=>Pinyin.Key(s.Heading)).Distinct().ToArray(),
                pinyin.SortKey(e.Title));
        }).OrderBy(r=>r.SortKey,StringComparer.Ordinal)
            .ThenBy(r=>r.Entry.Title,StringComparer.Ordinal).ThenBy(r=>r.Entry.Id,StringComparer.Ordinal).ToList();
        mods = new ModSearchCatalog(rows.Select(r => r.Entry), pinyin, displayNames);
        bySource = rows.GroupBy(row => row.Entry.SourceMod, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            mods.ReserveEntryName(row.Title);
            mods.ReserveEntryName(row.English);
            mods.ReserveEntryName(row.Id);
            foreach (string alias in row.Aliases) mods.ReserveEntryName(alias);
            if (row.Entry.Kind == WikiEntryKind.Item && row.Entry.PrimaryIcon is { Kind: WikiIconKind.Item, ResolvedId: int id })
                itemsById.TryAdd(id, row);
        }
    }

    internal HashSet<int> MatchItemIds(string query, IEnumerable<int> itemIds)
    {
        if(display is {} newer)return newer.MatchItemIds(query,itemIds);
        var matches = new HashSet<int>();
        var parsed = mods.Parse(query);
        var phrase = Pinyin.Key(parsed.Text);
        if (phrase.Length == 0 && (parsed.Sources is null || parsed.Text.Length != 0))
            return matches;
        var terms = Terms(parsed.Text);
        bool showMods = showModContent();
        foreach (int id in itemIds)
            if (itemsById.TryGetValue(id, out var row) && (showMods || row.Entry.SourceMod == "Terraria") &&
                parsed.Matches(row.Entry.SourceMod) && (Description(parsed.Text)
                    ? DescriptionLine(row,parsed.Text[1..].Trim())!=null : RankTerms(row, terms, phrase).Item1 > 0))
                matches.Add(id);
        return matches;
    }

    public IReadOnlyList<SearchHit> Search(string query, WikiEntryKind? kind = null,string? sourceMod = null,int limit = 50) =>
        display?.Search(query,kind,sourceMod,limit)??Query(mods.Parse(query),WikiBrowseCategory.All,kind,sourceMod,limit);

    public IReadOnlyList<SearchHit> Browse(string query, WikiBrowseCategory category,string? sourceMod=null,int limit=120)
        =>BrowseSnapshot(query,category,sourceMod,limit,showModContent());

    internal IReadOnlyList<SearchHit> BrowseSnapshot(string query,WikiBrowseCategory category,string? sourceMod,int limit,bool includeMods)
    {
        if(display is {} newer)return newer.BrowseSnapshot(query,category,sourceMod,limit,includeMods);
        if(!includeMods)
        {
            if(sourceMod is not null && !string.Equals(sourceMod,"Terraria",StringComparison.OrdinalIgnoreCase)) return [];
            sourceMod="Terraria";
        }
        return Query(mods.Parse(query),category,null,sourceMod,limit);
    }

    internal PlayerSearchResults BrowseForPlayer(string text, WikiBrowseCategory category,
        string? sourceMod = null, IReadOnlyList<string>? bookmarks = null)
    {
        if(display is {} newer)return newer.BrowseForPlayer(text,category,sourceMod,bookmarks);
        bool includeMods = showModContent();
        var parsed = mods.Parse(text);
        if (parsed.Sources is { } sourceOptions)
        {
            // The typed filter is temporary. Clearing the search restores the sidebar's source.
            sourceMod = null;
            var choices = includeMods ? sourceOptions : sourceOptions.Where(s => s.Id == "Terraria").ToArray();
            if (choices.Length != 1 || text.Trim() is "@" or "＠")
                return new([], choices, null, parsed.Text, true);
            parsed = new(parsed.Text, choices);
        }
        if (!includeMods)
        {
            if (sourceMod is not null && sourceMod != "Terraria") return PlayerSearchResults.Empty;
            sourceMod = "Terraria";
        }
        var hits = Query(parsed, category, null, sourceMod, int.MaxValue, bookmarks);
        return new(hits, [], parsed.Sources?.Single(), parsed.Text, parsed.Sources != null);
    }

    private static bool EquipmentOverview(WikiEntry e) =>
        (e.Kind is WikiEntryKind.Other or WikiEntryKind.Guide) &&
        !e.Title.StartsWith("指南:",StringComparison.Ordinal) && !e.Title.StartsWith("Guide:",StringComparison.OrdinalIgnoreCase) &&
        (e.Title.Contains("盔甲") || e.Title.Contains("套装") || e.Title is "翅膀" or "配饰");

    private static bool Matches(WikiEntry e,WikiBrowseCategory category)=>category switch {
        WikiBrowseCategory.All=>true,
        WikiBrowseCategory.Guides=>e.Kind==WikiEntryKind.Guide,
        WikiBrowseCategory.Items=>e.Kind==WikiEntryKind.Item,
        WikiBrowseCategory.Weapons=>e.Kind==WikiEntryKind.Item && e.RuntimeData?.Item?.Category==WikiItemCategory.Weapon,
        WikiBrowseCategory.Equipment=>e.Kind==WikiEntryKind.Item && e.RuntimeData?.Item?.Category==WikiItemCategory.Equipment || EquipmentOverview(e),
        WikiBrowseCategory.Bosses=>e.Kind==WikiEntryKind.Boss,
        WikiBrowseCategory.Npcs=>e.Kind==WikiEntryKind.Npc,
        WikiBrowseCategory.WorldAndMechanics=>e.Kind is WikiEntryKind.Biome or WikiEntryKind.Event or WikiEntryKind.Mechanic or WikiEntryKind.Buff or WikiEntryKind.Tile or WikiEntryKind.Other,
        _=>false
    };
    private static int GuideOrder(Indexed row)=>row.Entry.Id switch {
        "wiki:指南:职业设置"=>0, "wiki:指南:游戏进程"=>1, "wiki:指南:盔甲进程"=>2, "happiness"=>3, _=>4
    };
    private static SearchHit Hit(Indexed row,int score,string reason)
    {
        var e=row.Entry;
        return new(e.Id,e.Title,e.EnglishTitle,e.Kind,e.SourceMod,e.PrimaryIcon,score,reason)
            { InitialLetter=Pinyin.GroupLetter(row.SortKey) };
    }
    private IReadOnlyList<SearchHit> Query(ModQuery parsed,WikiBrowseCategory category,WikiEntryKind? kind,string? sourceMod,int limit,
        IReadOnlyList<string>? bookmarks = null)
    {
        if(limit<=0 || parsed.Sources is { Length: 0 }) return [];
        if (parsed.Sources is [var selected])
        {
            if (sourceMod != null && !selected.Id.Equals(sourceMod, StringComparison.OrdinalIgnoreCase)) return [];
            sourceMod = selected.Id;
        }
        IEnumerable<Indexed> pool = rows;
        if (sourceMod != null)
        {
            if (!parsed.Matches(sourceMod) || !bySource.TryGetValue(sourceMod, out var filtered)) return [];
            pool = filtered;
        }
        else if (parsed.Sources != null) pool = rows.Where(r => parsed.Matches(r.Entry.SourceMod));
        string query = parsed.Text;
        var saved = bookmarks?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates=pool.Where(r=>(!kind.HasValue || kind==r.Entry.Kind) && Matches(r.Entry,category) &&
            (saved is null || saved.Contains(r.Entry.Id)));
        if(string.IsNullOrWhiteSpace(query))
        {
            if (bookmarks != null)
            {
                var byId = candidates.ToDictionary(r => r.Entry.Id, StringComparer.OrdinalIgnoreCase);
                return bookmarks.Where(byId.ContainsKey).Take(limit).Select(id => Hit(byId[id],1,"收藏")).ToArray();
            }
            if(category==WikiBrowseCategory.Guides) candidates=candidates.OrderBy(GuideOrder);
            return candidates.Take(limit).Select(r=>Hit(r,1,"分类浏览")).ToArray();
        }
        if(Description(query))
        {
            string term=query[1..].Trim();
            if(term.Length==0)return [];
            return candidates.Select(row=>(row,line:DescriptionLine(row,term)))
                .Where(r=>r.line!=null).Take(limit)
                .Select(r=>Hit(r.row,85,r.line!) with { DescriptionMatch=term }).ToArray();
        }
        var q=Pinyin.Key(query);
        if(q.Length==0) return [];
        var terms=Terms(query);
        // The final stable tie-breakers are the index's title and ID order.
        return candidates.Select(row=>(row,rank:RankTerms(row,terms,q)))
            .Where(hit=>hit.rank.Item1>0).OrderByDescending(hit=>hit.rank.Item1)
            .ThenBy(hit=>hit.row.SortKey,StringComparer.Ordinal).ThenBy(hit=>hit.row.Entry.Title.Length).Take(limit)
            .Select(hit=>Hit(hit.row,hit.rank.Item1,hit.rank.Item2)).ToArray();
    }
    private static string[] Terms(string query) => query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)
        .Select(Pinyin.Key).Where(t=>t.Length>0).Distinct(StringComparer.Ordinal).ToArray();

    private static (int,string) RankTerms(Indexed row,string[] terms,string phrase)
    {
        var whole=Rank(row,phrase);
        if(terms.Length<=1 || whole.Item1>=90) return whole;
        int sum=0;
        foreach(var term in terms)
        {
            var (score,_)=Rank(row,term);
            if(score==0) return (0,"");
            sum+=score;
        }
        return (Math.Max(sum/terms.Length,whole.Item1),"多词匹配");
    }
    private static (int,string) Rank(Indexed row,string q)
    {
        if(q.Length==0) return (1,"分类浏览");
        if(row.Title==q || row.Id==q || row.English==q) return (100,"标题或编号");
        if(row.Aliases.Contains(q)) return (90,"别名");
        if(row.Title.StartsWith(q,StringComparison.Ordinal) || row.English.StartsWith(q,StringComparison.Ordinal)) return (80,"标题前缀");
        if(row.Initials.Contains(q)) return (75,"首字母");
        if(row.Initials.Any(s=>s.StartsWith(q,StringComparison.Ordinal))) return (70,"首字母前缀");
        if(row.Full.Any(s=>s.StartsWith(q,StringComparison.Ordinal))) return (60,"拼音前缀");
        if(row.Title.Contains(q) || row.English.Contains(q) || row.Aliases.Any(s=>s.Contains(q))) return (50,"名称片段");
        if(row.Full.Any(s=>s.Contains(q))) return (40,"拼音片段");
        if(row.Headings.Any(s=>s.Contains(q,StringComparison.Ordinal))) return (30,"章节标题");
        return row.Summary.Contains(q) ? (20,"摘要") : (0,"");
    }
}
