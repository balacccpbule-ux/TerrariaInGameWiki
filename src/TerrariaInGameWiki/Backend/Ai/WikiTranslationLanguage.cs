using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

/// <summary>Detect prose left in the source language without treating every English item name as a failure.</summary>
internal static class WikiTranslationLanguage
{
    private static readonly Regex Ignored = new(
        @"https?://\S+|</?w[0-9]+/?>|&(?:amp|gt|lt|quot|apos);|\b[A-Za-z0-9_-]+\.[A-Za-z0-9]{1,8}\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Words = new(@"[A-Za-z]+(?:'[A-Za-z]+)?",RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex EnglishRun = new(@"[A-Za-z][A-Za-z' ,\-]+",RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly HashSet<string> Labels = new(StringComparer.OrdinalIgnoreCase) {
        "type","tool","tooltip","tooltips","rarity","sell","research","entity","qty","rate","content",
        "notes","tips","trivia","history","overview","usage","recipes","crafting","drops","source",
        "placeable","value","damage","defense","knockback","material","duration","effects","behavior",
        "statistics","information","description","obtain","yes","no","required","inventory","explosive"
    };
    private static bool Han(char c) => c is >= '\u3400' and <= '\u9fff';

    internal static bool Untranslated(WikiTranslationUnit unit, string translation, bool heading,
        string language, Dictionary<string,string> glossary)
    {
        bool chinese = language.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
        if (!WikiArticleLanguage.Foreign(unit.Plain,language)) return false;
        if (unit.Plain.Count(char.IsLetter)>=12 && translation.Trim().Equals(unit.Plain.Trim(),StringComparison.OrdinalIgnoreCase)
            && unit.Plain.Any(c=>c>127 && char.IsLetter(c)))return true;
        if(!chinese && !language.StartsWith("en",StringComparison.OrdinalIgnoreCase))
            return unit.Plain.Count(char.IsLetter)>=12 && translation.Trim().Equals(unit.Plain.Trim(),StringComparison.OrdinalIgnoreCase);
        string text = Ignored.Replace(translation," ");
        if (!chinese)
            return text.Count(Han) >= 5 || (text.Any(Han) && !text.Any(char.IsAsciiLetter));

        foreach (var (name,target) in glossary)
            if (target.Equals(name,StringComparison.OrdinalIgnoreCase))
                text = text.Replace(name," ",StringComparison.OrdinalIgnoreCase);
        if (!text.Any(char.IsAsciiLetter)) return false;

        // Also catch an untranslated sentence after a correctly translated title or first sentence.
        foreach (Match run in EnglishRun.Matches(text))
            if (Words.Count(run.Value) >= 6) return true;
        if (text.Any(Han)) return false;

        var words = Words.Matches(text).Select(m=>m.Value).ToArray();
        if (words.Length == 0) return false;
        if (words.Any(Labels.Contains)) return true;
        if (words.All(w => w.Length <= 6 && w.All(char.IsAsciiLetterUpper))) return false;
        if (heading || glossary.TryGetValue(unit.Plain.Trim(),out var local) && local.Any(Han)) return true;
        // Short proper nouns and API abbreviations often have no localized equivalent.
        return words.Length >= 4 || words.Any(w=>char.IsAsciiLetterLower(w[0]) && w.Length > 1);
    }
}
