namespace TerrariaInGameWiki;

internal sealed record ModSource(string Id, string Name, int Count);

// A directory row is a filter choice, never a synthetic wiki entry or an AI search hit.
internal sealed record PlayerSearchResults(IReadOnlyList<SearchHit> Hits, ModSource[] Choices,
    ModSource? Source, string Keywords, bool IsModQuery)
{
    internal const int PageSize=48;
    internal static readonly PlayerSearchResults Empty = new([], [], null, "", false);
    internal int MatchCount {get;init;} = -1;
    internal int Count => Choices.Length > 0 ? Choices.Length : Hits.Count;
    internal string Select(ModSource mod) => "@" + mod.Id + " " + Keywords;
    internal string EmptyHint => Keywords.Trim() is "#" or "＃"
        ? WikiL10n.T("输入 #加效果文字，如 #移动速度 或 @灾厄 #移动速度。","Try #speed or @mod #speed.")
        : IsModQuery
        ? WikiL10n.T("未匹配到词条。输入 @ 查看可浏览的模组，或切回全部分类。",
            "No matches. Type @ to list mods or select All.")
        : WikiL10n.T("没有找到词条。试试拼音首字母、空格多词或 @模组名。",
            "No results. Try initials, keywords or @mod.");
}

internal readonly record struct ModQuery(string Text, ModSource[]? Sources)
{
    internal bool Matches(string id)
    {
        if (Sources is null) return true;
        foreach (var source in Sources)
            if (source.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

// Names are captured once on the game thread. Background searches never access ModLoader.
internal sealed class ModSearchCatalog
{
    private sealed record SourceKeys(ModSource Mod, string[] Names, string[] Phonetic);
    private readonly SourceKeys[] sources;
    private readonly Dictionary<string,ModSource> ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModSource[]> bareNames;
    private readonly Dictionary<string, ModSource[]> allNames;
    private readonly int maxWords;

    internal ModSearchCatalog(IEnumerable<WikiEntry> entries, Pinyin pinyin, IReadOnlyDictionary<string,string>? displayNames)
    {
        var counts = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
            counts[entry.SourceMod] = counts.GetValueOrDefault(entry.SourceMod) + 1;
        sources = counts.Select(pair =>
        {
            string id = pair.Key;
            string name = displayNames?.GetValueOrDefault(id) ?? id;
            var mod = new ModSource(id, string.IsNullOrWhiteSpace(name) ? id : name, pair.Value);
            ids.Add(id, mod);
            var labels = new List<string> { id, mod.Name };
            if (id.EndsWith("Mod", StringComparison.OrdinalIgnoreCase) && id.Length > 3) labels.Add(id[..^3]);
            // Only register localized shorthand when that source actually contributes entries.
            switch (id)
            {
                case "Terraria": labels.AddRange(["原版", "泰拉瑞亚", "Vanilla"]); break;
                case "CalamityOverhaul": labels.AddRange(["灾厄大修","大修"]); break;
                case "CalamityMod": labels.AddRange(["灾厄", "灾厄Mod"]); break;
                case "CalRD":
                    labels.AddRange(["旧灾厄","老灾厄","旧版灾厄","灾厄经典版","经典灾厄","灾厄1457","1457","1.4.5.7","1.4.5.007","Calamity Classic"]);
                    if(!counts.ContainsKey("CalamityMod"))labels.Add("灾厄");
                    break;
                case "ThoriumMod": labels.Add("瑟银"); break;
                case "MagicStorage": labels.Add("魔法存储"); break;
                case "AlchemistNPCLite": labels.AddRange(["炼金术士", "炼金术士轻量版"]); break;
                case "Fargowiltas": labels.AddRange(["法狗", "法狗突变"]); break;
                case "FargowiltasSouls": labels.AddRange(["法狗", "法狗魂"]); break;
            }
            var names = labels.Select(Pinyin.Key).Where(s => s.Length > 0).Distinct().ToArray();
            var phonetic = names.SelectMany(pinyin.Expand).SelectMany(f => new[] { f.Full, f.Initials }).Distinct().ToArray();
            return new SourceKeys(mod, names, phonetic);
        }).OrderBy(s => s.Mod.Id == "Terraria").ThenBy(s => pinyin.SortKey(s.Mod.Name), StringComparer.Ordinal)
            .ThenBy(s => s.Mod.Id, StringComparer.OrdinalIgnoreCase).ToArray();

        Dictionary<string, ModSource[]> Index(bool phonetic) => sources
            .SelectMany(s => (phonetic ? s.Names.Concat(s.Phonetic) : s.Names).Select(key => (key, s.Mod)))
            .GroupBy(x => x.key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Mod).Distinct().ToArray(), StringComparer.Ordinal);
        allNames = Index(true);
        bareNames = Index(false);
        maxWords = sources.Select(s => s.Mod.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length)
            .Append(2).Max();
    }

    // The existing index already normalized these strings. Keep only the small set of unambiguous mod names.
    internal void ReserveEntryName(string key) => bareNames.Remove(key);

    internal ModSource? Find(string? id) => id == null ? null : ids.GetValueOrDefault(id);

    internal ModSource[] Directory(string fragment,bool includeMods)
    {
        string key=Pinyin.Key(fragment);
        return sources.Where(s=>(includeMods || s.Mod.Id=="Terraria") && (key.Length==0 ||
            s.Names.Any(n=>n.Contains(key,StringComparison.Ordinal)) ||
            s.Phonetic.Any(n=>n.StartsWith(key,StringComparison.Ordinal)))).Select(s=>s.Mod).ToArray();
    }

    internal ModQuery Parse(string input)
    {
        string text = input.Trim();
        if (text.Length == 0) return new("", null);
        if (text[0] is '#' or '＃') return new(text,null);
        if (text[0] is not ('@' or '＠'))
        {
            // Bare names are opt-in by exact spelling. Don't steal item names or short pinyin queries.
            return bareNames.TryGetValue(Pinyin.Key(text), out var matches) ? new("", matches) : new(text, null);
        }
        string rest = text[1..].TrimStart();
        if (rest.Length == 0) return new("", sources.Select(s => s.Mod).ToArray());
        // Prefer the longest complete name, including spaces, before interpreting the remaining words.
        var words = rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (int length = Math.Min(words.Length, maxWords); length > 0; length--)
        {
            string value = string.Join(" ", words, 0, length);
            if (ids.TryGetValue(value, out var exact))
                return new(string.Join(" ", words[length..]), [exact]);
            string key = Pinyin.Key(value);
            if (key.Length == 0) continue;
            if (allNames.TryGetValue(key, out var found)) return new(string.Join(" ", words[length..]), found);
        }
        string fragment = Pinyin.Key(words[0]);
        if (fragment.Length == 0) return new("", []);
        var partial = sources.Where(s => s.Names.Any(n => n.Contains(fragment, StringComparison.Ordinal)) ||
            s.Phonetic.Any(n => n.StartsWith(fragment, StringComparison.Ordinal))).Select(s => s.Mod).ToArray();
        return new(string.Join(" ", words[1..]), partial);
    }
}
