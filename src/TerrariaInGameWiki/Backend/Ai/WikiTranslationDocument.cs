using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

/// <summary>Use the same walk to collect translation units and to rebuild each caller's article.</summary>
internal sealed class WikiTranslationDocument
{
    private readonly WikiEntry entry;
    private readonly ParagraphBlock? summarySource;
    private static readonly Regex ProperName = new(@"\b[A-Z][a-zA-Z']+(?: [A-Z][a-zA-Z']+){1,4}\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal readonly List<WikiTranslationUnit> Units = [];
    internal readonly Dictionary<string,string> Glossary = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<int,List<int>> Chapters = [];
    private readonly HashSet<int> headings = [];

    internal WikiTranslationDocument(WikiEntry entry, IWikiRepository? repository = null, string language = "zh-Hans")
    {
        this.entry = entry;
        // MediaWiki uses the first paragraph as its summary. Translate it once, including its links.
        if (!string.IsNullOrWhiteSpace(entry.Summary))
            summarySource = entry.Sections.Where(s => s.Id != "wiki-source").SelectMany(s => s.Blocks)
                .OfType<ParagraphBlock>().FirstOrDefault(p => Regex.Replace(WikiTranslationUnit.VisibleText(p.Inlines), @"\s+", " ").Trim() == entry.Summary);
        var links = new List<LinkInline>();
        Walk(text =>
        {
            Units.Add(new(text));
            return text;
        }, runs =>
        {
            Units.Add(new(runs));
            if (repository != null) links.AddRange(runs.OfType<LinkInline>());
            return runs;
        }, (section, heading) =>
        {
            if (!Chapters.TryGetValue(section,out var indices)) Chapters[section] = indices = [];
            if (heading) headings.Add(Units.Count);
            indices.Add(Units.Count);
        });
        bool chinese = language.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
        foreach (var (chapter,indices) in Chapters.ToArray())
        {
            indices.RemoveAll(i => !Units[i].HasWords);
            if (!indices.Any(i => WikiArticleLanguage.Foreign(Units[i].Plain,language)))
                Chapters.Remove(chapter);
        }
        if (repository != null && language is "zh-Hans" or "en-US" or "en" or "zh") BuildGlossary(repository, links, chinese);
    }

    internal bool Untranslated(int index, string text, string lang) =>
        WikiTranslationLanguage.Untranslated(Units[index], text, headings.Contains(index), lang, Glossary);

    private void BuildGlossary(IWikiRepository repo, List<LinkInline> links, bool chinese)
    {
        static bool Han(string value) => value.Any(c => c is >= '\u3400' and <= '\u9fff');
        void Add(WikiEntry item, string? label = null)
        {
            if (Glossary.Count >= 40) return;
            var english = WikiLookupTitles.Candidates(item,false).FirstOrDefault(s => !Han(s) && s.Any(char.IsAsciiLetter));
            var localized = item.Names is {Chinese.Length:>0} fields?fields.Chinese:Han(item.Title)?item.Title:item.Aliases.FirstOrDefault(Han);
            var target = chinese ? localized : english;
            if (string.IsNullOrEmpty(target) || target.Length > 100) return;
            void Pair(string? key)
            {
                if (key is { Length: > 0 and <= 100 } && key != target && Han(key) != chinese && Glossary.Count < 40)
                    Glossary.TryAdd(key,target);
            }
            if(chinese)Pair(item.Names?.Original);
            Pair(chinese ? english : localized);
            Pair(label);
        }
        Add(entry);
        foreach (var link in links)
        {
            if (Glossary.Count >= 40) break;
            var item = repo.ResolveLink(link.Target);
            string? pageTitle = link.Target.Title?.Split('/').Last().Replace('_',' ');
            // Mod Wiki paths may include a subwiki prefix and a longer title than the entity's
            // internal name. Prefer exact matches within the current mod over another mod's alias.
            if (entry.SourceMod != "Terraria" && link.Target is { EntryId: null, ModFullName: null, ItemId: null, NpcId: null, BuffId: null, TileId: null })
            {
                string name = pageTitle ?? link.DisplayText;
                WikiEntry? Local(string title)
                {
                    string id = entry.SourceMod + "/" + title.Replace(" ", "");
                    return repo.ResolveLink(new(ModFullName:id)) ?? repo.ResolveLink(new(ModFullName:id+"Boss"));
                }
                var local = Local(name);
                int suffix = name.LastIndexOf(" of ",StringComparison.OrdinalIgnoreCase);
                if (local == null && suffix > 0 && name[..suffix].Contains(' '))
                    local = Local(name[..suffix]);
                if (local != null) item = local;
                else if (item?.SourceMod != entry.SourceMod && item?.SourceMod != "Terraria") item = null;
            }
            // A label such as "1 required" may point at Journey Mode without naming it.
            if (item != null) Add(item, pageTitle);
        }

        // The article may also mention an item with no hyperlink. Only consult exact
        // identifiers from this mod, with a bounded number of lookups per document.
        if (!chinese || entry.SourceMod == "Terraria") return;
        var candidates = Units.SelectMany(u => ProperName.Matches(u.Plain).Select(m => m.Value))
            .Where(s => s.Length <= 100).Distinct(StringComparer.OrdinalIgnoreCase).Take(64);
        foreach (string phrase in candidates)
        {
            if (Glossary.Count >= 40) break;
            foreach (string name in CandidateNames(phrase))
            {
                if (Glossary.ContainsKey(name)) break;
                var match = repo.ResolveLink(new(ModFullName:entry.SourceMod + "/" + name.Replace(" ","")));
                if (match == null || match.SourceMod != entry.SourceMod) continue;
                if (Han(match.Title)||match.Names?.Chinese.Length>0) Add(match, name);
                else if (match.Title == name) Glossary.TryAdd(name, name);
                break;
            }
        }
    }

    // A capitalized verb at the start of a sentence can be part of the regex match.
    private static IEnumerable<string> CandidateNames(string phrase)
    {
        string[] words = phrase.Split(' ');
        for (int length = words.Length; length >= 2; length--)
            for (int start = 0; start + length <= words.Length; start++)
                yield return string.Join(" ", words, start, length);
    }

    internal WikiEntry Apply(string[] translations)
    {
        int index = 0;
        return Walk(_ => translations[index++], runs =>
        {
            int i = index++;
            if (!Units[i].TryRestore(translations[i],out var result))
                throw new InvalidDataException("Translation does not match its source paragraph.");
            return result;
        });
    }

    private WikiEntry Walk(Func<string,string> text, Func<List<WikiInline>,List<WikiInline>> rich,
        Action<int,bool>? collect = null)
    {
        // An independent summary belongs to the opening section. A summary-only page uses -1.
        int chapter = entry.Sections.FindIndex(s => s.Id != "wiki-source");
        string Plain(string value, bool heading = false)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;
            collect?.Invoke(chapter,heading);
            return text(value);
        }
        string summary = summarySource == null ? Plain(entry.Summary) : entry.Summary;
        List<WikiInline> Runs(List<WikiInline> runs)
        {
            if (runs.Count == 0) return runs;
            collect?.Invoke(chapter,false);
            return rich(runs);
        }
        WikiBlock Block(WikiBlock block)
        {
            if (block is ParagraphBlock p)
            {
                var runs = Runs(p.Inlines);
                if (ReferenceEquals(p,summarySource)) summary = WikiTranslationUnit.VisibleText(runs).Trim();
                return p with { Inlines = runs };
            }
            return block switch
            {
                ListBlock l => l with { Items = l.Items.Select(Runs).ToList() },
                CalloutBlock c => c with { Title = Plain(c.Title), Body = c.Body.Select(Block).ToList() },
                InfoboxBlock b => b with { Rows = b.Rows.Select(row => new InfoboxRow(Plain(row.Key),Runs(row.Value))).ToList() },
                TableBlock t => t with { Headers = t.Headers.Select(h => Plain(h,true)).ToList(),
                    Rows = t.Rows.Select(row => row.Select(Runs).ToList()).ToList() },
                _ => block
            };
        }
        var sections = new List<WikiSection>(entry.Sections.Count);
        for (chapter = 0; chapter < entry.Sections.Count; chapter++)
        {
            var s = entry.Sections[chapter];
            sections.Add(s.Id == "wiki-source" ? s :
                s with { Heading = Plain(s.Heading,true), Blocks = s.Blocks.Select(Block).ToList() });
        }
        return entry with { Summary = summary, Sections = sections };
    }
}
