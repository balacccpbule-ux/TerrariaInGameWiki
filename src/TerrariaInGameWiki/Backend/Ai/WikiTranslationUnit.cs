using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TerrariaInGameWiki;

/// <summary>One complete paragraph, list item, heading or table cell. The model never owns link targets.</summary>
internal sealed class WikiTranslationUnit
{
    private readonly List<WikiInline> anchors = [];
    private readonly List<WikiInline>? original;
    internal string Source { get; }
    internal string Plain { get; }
    internal bool IsRich => anchors.Count != 0;
    internal bool HasWords => Plain.EnumerateRunes().Any(Rune.IsLetter);

    internal WikiTranslationUnit(string text) => Plain = Source = text;

    internal WikiTranslationUnit(List<WikiInline> runs)
    {
        Plain = VisibleText(runs);
        // HTML line breaks frequently produce standalone italic spaces. A uniform style
        // belongs to the whole translated cell, not to every individual source run.
        if (runs.Count > 1 && runs[0] is TextInline first && runs.All(run => run is TextInline t &&
            t.Bold == first.Bold && t.Italic == first.Italic && t.HexColor == first.HexColor))
            runs = [first with { Text = Plain }];
        original = runs;
        if (runs.Count <= 1 || !runs.Any(Protected))
        {
            Source = Plain;
            return;
        }

        var text = new StringBuilder();
        foreach (var run in runs)
        {
            var label = Label(run).Replace("&", "&amp;").Replace("<", "&lt;");
            if (!Protected(run)) { text.Append(label); continue; }
            string tag = "w" + anchors.Count.ToString(CultureInfo.InvariantCulture);
            anchors.Add(run);
            if (run is IconInline) text.Append($"<{tag}/>");
            else text.Append($"<{tag}>{label}</{tag}>");
        }
        Source = text.ToString();
    }

    private static bool Protected(WikiInline run) => run is not TextInline t ||
        (!string.IsNullOrWhiteSpace(t.Text) && (t.Bold || t.Italic || t.HexColor != null));

    private static string Label(WikiInline run) => run switch
    {
        TextInline t => t.Text, LinkInline l => l.DisplayText, BadgeInline b => b.Label, _ => ""
    };

    internal static string VisibleText(List<WikiInline> runs) => string.Concat(runs.Select(Label));

    private static WikiInline Relabel(WikiInline run, string text) => run switch
    {
        TextInline t => t with { Text = text },
        LinkInline l => l with { DisplayText = text },
        BadgeInline b => b with { Label = text },
        _ => run
    };

    // Ignore word order but keep both the value and multiplicity of gameplay data.
    private static readonly Regex Facts = new(
        @"[+−-]?[0-9]+(?:[.,][0-9]+)*(?:[ \t]*[%‰])?|[\p{So}\p{Sc}\uE000-\uF8FF]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static IEnumerable<string> Tokens(string text) =>
        Facts.Matches(text.Normalize(NormalizationForm.FormKC)).Select(m => m.Value.Replace(" ", "").Replace("\t", "")).Order(StringComparer.Ordinal);

    private static bool Matches(string source, string result) =>
        !string.IsNullOrWhiteSpace(result) && Tokens(source).SequenceEqual(Tokens(result));

    // Rebuild from the caller's own runs, including on a disk-cache hit. Reject unknown markup,
    // missing or repeated anchors, nested labels, and changed numbers in individual links.
    internal bool TryRestore(string text, out List<WikiInline> restored)
    {
        restored = [];
        if (text == Source)
        {
            if (original != null) restored = original;
            return true;
        }
        if (!HasWords || string.IsNullOrWhiteSpace(text)) return false;
        if (!IsRich)
        {
            if (text.Contains("<w", StringComparison.Ordinal) || text.Contains("</w", StringComparison.Ordinal)
                || !Matches(Plain, text)) return false;
            if (original != null)
                restored.Add(original.Count == 1 ? Relabel(original[0], text) : new TextInline(text));
            return true;
        }

        XElement container;
        try { container = XElement.Parse("<p>" + text + "</p>", LoadOptions.PreserveWhitespace); }
        catch (XmlException) { return false; }
        var seen = new string?[anchors.Count];
        var unstyled = original!.OfType<TextInline>().Where(t => !Protected(t)).Select(t => t.Text).ToList();
        foreach (var node in container.Nodes())
        {
            if (node.NodeType == XmlNodeType.Text) { restored.Add(new TextInline(((XText)node).Value)); continue; }
            if (node is not XElement element || element.HasAttributes || element.Name.Namespace != XNamespace.None)
                return false;
            string tag = element.Name.LocalName;
            if (!tag.StartsWith('w') || !int.TryParse(tag.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int i)
                || i >= anchors.Count || tag != "w" + i.ToString(CultureInfo.InvariantCulture)) return false;
            var anchor = anchors[i];
            if (seen[i] != null)
            {
                // Some models bold every occurrence of a title. An exact repeat can consume
                // one matching plain occurrence, never a link, badge, or icon.
                if (anchor is not TextInline style || seen[i] != element.Value || element.Nodes().Any(n => n.NodeType != XmlNodeType.Text))
                    return false;
                int run = unstyled.FindIndex(s => s.Contains(style.Text,StringComparison.Ordinal));
                if (run < 0) return false;
                string source = unstyled[run];
                unstyled[run] = source.Remove(source.IndexOf(style.Text,StringComparison.Ordinal),style.Text.Length);
                restored.Add(new TextInline(element.Value));
                continue;
            }
            seen[i] = element.Value;
            if (anchor is IconInline)
            {
                if (element.Nodes().Any()) return false;
                restored.Add(anchor);
            }
            else
            {
                if (element.Nodes().Any(n => n.NodeType != XmlNodeType.Text) || !Matches(Label(anchor),element.Value)) return false;
                restored.Add(Relabel(anchor,element.Value));
            }
        }
        return seen.All(v => v != null) && Matches(Plain, VisibleText(restored));
    }
}
