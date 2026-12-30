namespace TerrariaInGameWiki;

public sealed class WikiRepository : IWikiRepository
{
    private readonly Dictionary<string,WikiEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> runtimeIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> formerIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,WikiEntry> names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,WikiEntry> normalizedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,WikiEntry> modNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(WikiIconKind,string),WikiEntry> modEntities = [];
    private readonly Dictionary<(WikiIconKind,int),WikiEntry> numbers = [];

    public WikiRepository(IEnumerable<WikiEntry> offline, IEnumerable<WikiEntry>? runtime = null,
        IEnumerable<WikiEntry>? cached = null)
    {
        foreach (var doc in cached ?? []) entries[doc.Id] = doc;
        foreach (var source in offline)
        {
            var doc = WikiL10n.IsChinese ? source : EnglishFieldNotes.WithTitle(source);
            if (!WikiL10n.IsChinese && !string.IsNullOrWhiteSpace(doc.EnglishTitle) &&
                !string.Equals(doc.Title, doc.EnglishTitle, StringComparison.OrdinalIgnoreCase))
            {
                entries[doc.Id] = doc with {
                    Title = doc.EnglishTitle,
                    Aliases = doc.Aliases.Append(doc.Title)
                        .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, doc.EnglishTitle, StringComparison.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                };
            }
            else entries[doc.Id] = doc;
        }
        Index();
        foreach (var live in runtime ?? [])
        {
            var icon = live.PrimaryIcon!;
            WikiEntry? doc = entries.GetValueOrDefault(live.Id);
            if (doc is null && icon.ModFullName is not null)
                doc = modEntities.GetValueOrDefault((icon.Kind,icon.ModFullName));
            if (doc is null && icon.VanillaId is int id)
                doc = numbers.GetValueOrDefault((icon.Kind,id));
            if (doc is null) entries[live.Id] = live;
            else
            {
                runtimeIds[live.Id] = doc.Id;
                // Prefer live in-game localized title so cards & vanilla tooltips never disagree (e.g. 阿比盖尔之花 vs 阿比盖尔的花),
                // except known legacy Terraria 1.4.4 zh-Hans mistranslations (e.g. 原版断钢剑 -> 真断钢剑).
                // Both titles remain searchable via Aliases.
                bool keepCanonicalTitle = WikiL10n.IsChinese
                    && string.Equals(doc.SourceMod, "Terraria", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(live.SourceMod, "Terraria", StringComparison.OrdinalIgnoreCase)
                    && icon.VanillaId is int vanillaId
                    && VanillaLegacyChineseTitles.IsLegacyTitle(icon.Kind, vanillaId, live.Title);
                string preferredTitle = !keepCanonicalTitle && !string.IsNullOrWhiteSpace(live.Title) && live.Kind is WikiEntryKind.Item or WikiEntryKind.Npc or WikiEntryKind.Boss or WikiEntryKind.Buff
                    ? live.Title
                    : doc.Title;
                var runtimeData = keepCanonicalTitle && live.RuntimeData?.Buff is {} buff
                    ? live.RuntimeData with { Buff = buff with { Name = preferredTitle } }
                    : live.RuntimeData;
                entries[doc.Id] = doc with {
                    Title = preferredTitle,
                    RuntimeData = runtimeData, PrimaryIcon = icon,
                    Aliases = doc.Aliases.Concat(live.Aliases).Append(doc.Title).Append(live.Title).Append(live.EnglishTitle)
                        .Where(s => !string.IsNullOrWhiteSpace(s) && s!=preferredTitle && s!=doc.EnglishTitle)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                };
            }
        }
        Index();
    }

    // Never mutate dictionaries that a background AI lookup may still be reading.
    private volatile WikiRepository? display;
    internal void RefreshTerms(IEnumerable<WikiEntry> values)=>PrepareTerms(values)();
    internal Action PrepareTerms(IEnumerable<WikiEntry> values)
    {
        var updated=new WikiRepository([]);
        foreach(var entry in values) updated.entries[entry.Id]=entry;
        foreach(var pair in runtimeIds)updated.runtimeIds[pair.Key]=pair.Value;
        updated.Index();
        return ()=>display=updated;
    }
    private void Index()
    {
        names.Clear(); normalizedNames.Clear(); modNames.Clear(); modEntities.Clear(); numbers.Clear();
        formerIds.Clear();
        foreach (var doc in entries.Values)
        {
            foreach(var old in doc.FormerEntryIds) formerIds.TryAdd(old,doc.Id);
            names.TryAdd(doc.Names?.Original??doc.Title, doc);
            if (doc.EnglishTitle.Length != 0) names.TryAdd(doc.EnglishTitle, doc);
            var icon = doc.PrimaryIcon;
            if (icon is null) continue;
            bool identity = (doc.Kind,icon.Kind) is (WikiEntryKind.Item,WikiIconKind.Item)
                or (WikiEntryKind.Boss or WikiEntryKind.Npc,WikiIconKind.Npc)
                or (WikiEntryKind.Tile,WikiIconKind.Tile) or (WikiEntryKind.Buff,WikiIconKind.Buff)
                or (WikiEntryKind.ModContent,_);
            if (!identity) continue;
            if (icon.ResolvedId is int n) numbers[(icon.Kind,n)] = doc;
            if (icon.ModFullName is not null)
            {
                modNames.TryAdd(icon.ModFullName,doc);
                modEntities[(icon.Kind,icon.ModFullName)] = doc;
            }
        }
        foreach (var doc in entries.Values)
            foreach (var alias in doc.Aliases)
                if(doc.Names?.ExtraNames.Contains(alias,StringComparer.OrdinalIgnoreCase)!=true)names.TryAdd(alias,doc);
        // User vocabulary may be ambiguous. Keep all search hits, but never resolve a
        // bare alias to a random mod, or let a nickname shadow a canonical game name.
        var extras=new Dictionary<string,WikiEntry?>(StringComparer.OrdinalIgnoreCase);
        foreach(var doc in entries.Values)
            foreach(var alias in doc.Names?.ExtraNames??[]){
                string normalized=NormalizeTitle(alias);
                if(!extras.TryAdd(normalized,doc)&&extras[normalized]?.Id!=doc.Id)extras[normalized]=null;
            }
        foreach (var (name,doc) in names)
            normalizedNames.TryAdd(NormalizeTitle(name),doc);
        foreach(var (name,doc) in extras)
            if(doc!=null)normalizedNames.TryAdd(name,doc);
    }
    private static string NormalizeTitle(string title)
    {
        var key=string.Concat(title.Normalize(System.Text.NormalizationForm.FormKC)
            .Where(c=>!char.IsWhiteSpace(c) && c!='_')).ToLowerInvariant();
        if(key.StartsWith("guide:",StringComparison.Ordinal)) key=key[6..];
        else if(key.StartsWith("指南:",StringComparison.Ordinal)) key=key[3..];
        return key switch { "住房"=>"房屋", "护甲"=>"盔甲", "buff"=>"增益", "debuff"=>"减益",
            "制作站"=>"合成站", _=>key };
    }
    public WikiEntry? GetById(string entryId) => display is {} active ? active.GetById(entryId) : entries.GetValueOrDefault(runtimeIds.GetValueOrDefault(entryId,entryId))
        ?? (formerIds.TryGetValue(entryId,out var id)?entries.GetValueOrDefault(id):null);
    public WikiEntry? ResolveLink(WikiLinkTarget t) => display is {} active ? active.ResolveLink(t) :
        (t.EntryId is null ? null : GetById(t.EntryId))
        ?? (t.ItemId is int i ? numbers.GetValueOrDefault((WikiIconKind.Item,i)) : null)
        ?? (t.NpcId is int n ? numbers.GetValueOrDefault((WikiIconKind.Npc,n)) : null)
        ?? (t.BuffId is int b ? numbers.GetValueOrDefault((WikiIconKind.Buff,b)) : null)
        ?? (t.TileId is int tile ? numbers.GetValueOrDefault((WikiIconKind.Tile,tile)) : null)
        ?? (t.ModFullName is null ? null : modNames.GetValueOrDefault(t.ModFullName))
        ?? (t.Title is null ? null : names.GetValueOrDefault(t.Title) ?? normalizedNames.GetValueOrDefault(NormalizeTitle(t.Title)));
    public IEnumerable<WikiEntry> GetAllSummaries() => display?.GetAllSummaries()??entries.Values;
    public IEnumerable<WikiEntry> GetByKind(WikiEntryKind kind) => GetAllSummaries().Where(e=>e.Kind==kind);
    public IEnumerable<string> GetAvailableMods() => entries.Values.Select(e=>e.SourceMod).Distinct(StringComparer.OrdinalIgnoreCase).Order();
}
