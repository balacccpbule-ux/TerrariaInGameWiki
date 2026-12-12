namespace TerrariaInGameWiki;

public sealed class WikiSearchEngine : IWikiSearchEngine
{
    private record Indexed(WikiEntry Entry, string Id, string Title, string English, string[] Aliases,
        string[] Full, string[] Initials, string Summary, string[] Headings, string SortKey);
    private readonly List<Indexed> rows;
    private readonly Dictionary<int, Indexed> itemsById = [];
    private readonly Func<bool> showModContent;

    public WikiSearchEngine(IEnumerable<WikiEntry> entries,Pinyin pinyin) : this(entries,pinyin,()=>true) { }
    internal WikiSearchEngine(IEnumerable<WikiEntry> entries,Pinyin pinyin,Func<bool> showModContent)
    {
        this.showModContent=showModContent;
        rows = entries.Select(e => {
            var forms = e.Aliases.Prepend(e.Title).SelectMany(pinyin.Expand).ToArray();
            return new Indexed(e,Pinyin.Key(e.Id),Pinyin.Key(e.Title),Pinyin.Key(e.EnglishTitle),
                e.Aliases.Select(Pinyin.Key).ToArray(),forms.Select(f=>f.Full).Distinct().ToArray(),
                forms.Select(f=>f.Initials).Distinct().ToArray(),Pinyin.Key(e.Summary),
                e.Sections.Where(s=>s.Id!="wiki-source").Select(s=>Pinyin.Key(s.Heading)).Distinct().ToArray(),
                pinyin.SortKey(e.Title));
        }).OrderBy(r=>r.SortKey,StringComparer.Ordinal)
            .ThenBy(r=>r.Entry.Title,StringComparer.Ordinal).ThenBy(r=>r.Entry.Id,StringComparer.Ordinal).ToList();
        foreach (var row in rows)
            if (row.Entry.Kind == WikiEntryKind.Item && row.Entry.PrimaryIcon is { Kind: WikiIconKind.Item, ResolvedId: int id })
                itemsById.TryAdd(id, row);
    }

    internal HashSet<int> MatchItemIds(string query, IEnumerable<int> itemIds)
    {
        var matches = new HashSet<int>();
        var phrase = Pinyin.Key(query);
        if (phrase.Length == 0)
            return matches;
        var terms = Terms(query);
        bool showMods = showModContent();
        foreach (int id in itemIds)
            if (itemsById.TryGetValue(id, out var row) && (showMods || row.Entry.SourceMod == "Terraria") &&
                RankTerms(row, terms, phrase).Item1 > 0)
                matches.Add(id);
        return matches;
    }

    public IReadOnlyList<SearchHit> Search(string query, WikiEntryKind? kind = null,string? sourceMod = null,int limit = 50) =>
        Query(query,WikiBrowseCategory.All,kind,sourceMod,limit);

    public IReadOnlyList<SearchHit> Browse(string query, WikiBrowseCategory category,string? sourceMod=null,int limit=120)
        =>BrowseSnapshot(query,category,sourceMod,limit,showModContent());

    internal IReadOnlyList<SearchHit> BrowseSnapshot(string query,WikiBrowseCategory category,string? sourceMod,int limit,bool includeMods)
    {
        if(!includeMods)
        {
            if(sourceMod is not null && !string.Equals(sourceMod,"Terraria",StringComparison.OrdinalIgnoreCase)) return [];
            sourceMod="Terraria";
        }
        return Query(query,category,null,sourceMod,limit);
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
    private IReadOnlyList<SearchHit> Query(string query,WikiBrowseCategory category,WikiEntryKind? kind,string? sourceMod,int limit)
    {
        if(limit<=0) return [];
        var candidates=rows.Where(r=>(!kind.HasValue || kind==r.Entry.Kind) && Matches(r.Entry,category) &&
            (sourceMod is null || string.Equals(sourceMod,r.Entry.SourceMod,StringComparison.OrdinalIgnoreCase)));
        if(string.IsNullOrWhiteSpace(query))
        {
            if(category==WikiBrowseCategory.Guides) candidates=candidates.OrderBy(GuideOrder);
            return candidates.Take(limit).Select(r=>Hit(r,1,"分类浏览")).ToArray();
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
