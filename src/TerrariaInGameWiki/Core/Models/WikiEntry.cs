using System.Text.Json.Serialization;

namespace TerrariaInGameWiki;

public enum WikiEntryKind { Item, Npc, Boss, Buff, Tile, Biome, Event, Guide, Mechanic, ModContent, Other }
public enum WikiItemCategory { None, Weapon, Equipment, Consumable, Tool, Material, Other }
public enum WikiBrowseCategory { All, Guides, Weapons, Equipment, Items, Bosses, Npcs, WorldAndMechanics }
public enum WikiIconKind { None, Item, Npc, Buff, Tile, Coin, Heart, Mana, Custom }
public enum WikiOrigin { Offline, RuntimeOnly, OnlineCache }
public enum CalloutKind { Tip, Note, Warning, Spoiler }
public record WikiSource(WikiOrigin Origin = WikiOrigin.Offline, string? WikiUrl = null, string? Version = null);
public record WikiIconRef(WikiIconKind Kind, int? VanillaId = null, string? ModFullName = null, int? RuntimeId = null)
{
    public int? ResolvedId => RuntimeId ?? VanillaId;
}
public record WikiLinkTarget(string? EntryId = null, string? Title = null, int? ItemId = null,
    int? NpcId = null, int? BuffId = null, string? ModFullName = null, int? TileId = null);

public sealed record WikiEntry
{
    [JsonIgnore] internal FieldNames? Names { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string EnglishTitle { get; init; } = "";
    public WikiEntryKind Kind { get; init; }
    public string SourceMod { get; init; } = "Terraria";
    public List<string> Aliases { get; init; } = [];
    public List<string> FormerEntryIds { get; init; } = [];
    public WikiIconRef? PrimaryIcon { get; init; }
    public string Summary { get; init; } = "";
    public List<WikiSection> Sections { get; init; } = [];
    public RuntimeEntitySnapshot? RuntimeData { get; init; }
    public WikiSource Source { get; init; } = new();
}

public record WikiSection(string Id, string Heading, List<WikiBlock> Blocks, int Level = 2, bool DefaultCollapsed = false);
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ParagraphBlock), "paragraph")]
[JsonDerivedType(typeof(ListBlock), "list")]
[JsonDerivedType(typeof(TableBlock), "table")]
[JsonDerivedType(typeof(CalloutBlock), "callout")]
[JsonDerivedType(typeof(InfoboxBlock), "infobox")]
[JsonDerivedType(typeof(DividerBlock), "divider")]
public abstract record WikiBlock;
public record ParagraphBlock(List<WikiInline> Inlines) : WikiBlock;
public record ListBlock(bool Ordered, List<List<WikiInline>> Items) : WikiBlock;
public record TableBlock(List<string> Headers, List<List<List<WikiInline>>> Rows) : WikiBlock;
public record CalloutBlock(CalloutKind Kind, string Title, List<WikiBlock> Body) : WikiBlock;
public record InfoboxRow(string Key, List<WikiInline> Value);
public record InfoboxBlock(List<InfoboxRow> Rows) : WikiBlock;
public record DividerBlock : WikiBlock;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextInline), "text")]
[JsonDerivedType(typeof(LinkInline), "link")]
[JsonDerivedType(typeof(IconInline), "icon")]
[JsonDerivedType(typeof(BadgeInline), "badge")]
public abstract record WikiInline;
public record TextInline(string Text, bool Bold = false, bool Italic = false, string? HexColor = null) : WikiInline;
public record LinkInline(string DisplayText, WikiLinkTarget Target, WikiIconRef? LeadingIcon = null) : WikiInline
{
    public bool Bold { get; init; }
    public string? HexColor { get; init; }
}
public record IconInline(WikiIconRef Icon, string? FallbackText = null) : WikiInline;
public record BadgeInline(string Label, string? HexColor = null) : WikiInline;

public record SearchHit(string EntryId, string Title, string EnglishTitle, WikiEntryKind Kind, string SourceMod,
    WikiIconRef? PrimaryIcon, int Score, string MatchedReason)
{
    internal int TileVariants {get;init;}
    internal bool Expanded {get;init;}
    internal bool Suggested {get;init;}
    public string? DescriptionMatch {get;init;}
    public char InitialLetter { get; init; } = '#';
}
public record ContextResolveResult(WikiLinkTarget Target, WikiIconRef? Icon, string Origin);
public sealed class WikiBundleFile
{
    public int SchemaVersion { get; init; } = 1;
    public List<WikiEntry> Entries { get; init; } = [];
}
