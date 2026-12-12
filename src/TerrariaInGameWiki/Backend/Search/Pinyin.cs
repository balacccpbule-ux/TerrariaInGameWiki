using System.Text;

namespace TerrariaInGameWiki;

public sealed class Pinyin
{
    private readonly Dictionary<char,string[]> readings = [];
    public Pinyin(TextReader dictionary)
    {
        string? line;
        while ((line = dictionary.ReadLine()) is not null)
        {
            if (line.Length > 2 && line[1] == '\t')
                readings[line[0]] = line[2..].Split(' ',StringSplitOptions.RemoveEmptyEntries);
        }
        foreach (var row in "重 chong zhong;长 chang zhang;血 xue xie;秘 mi bi;行 xing hang;乐 le yue;调 tiao diao;降 jiang xiang;弹 dan tan;绿 lv lu;叶 ye xie".Split(';'))
            readings[row[0]] = row[2..].Split(' ');
    }
    public static string Key(string text) => string.Concat(text.ToLowerInvariant().Where(char.IsLetterOrDigit));
    public string SortKey(string title)
    {
        string text=title.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var key=new StringBuilder(text.Length);
        foreach(char c in text)
        {
            if(readings.TryGetValue(c,out var syllables) && syllables.Length>0) key.Append(syllables[0]);
            else key.Append(c);
        }
        // Ordinal '{' follows z, so numeric, punctuation and unknown initials browse last.
        return key.Length>0 && key[0] is >= 'a' and <= 'z' ? key.ToString() : "{"+key;
    }
    public char InitialLetter(string title)=>GroupLetter(SortKey(title));
    internal static char GroupLetter(string key)=>key[0] is >= 'a' and <= 'z' ? char.ToUpperInvariant(key[0]) : '#';
    public IEnumerable<(string Full,string Initials)> Expand(string text)
    {
        var key = Key(text);
        if (!key.Any(readings.ContainsKey)) return [];
        var forms = new List<(string Full,string Initials)> { ("","") };
        foreach (char ch in key)
        {
            if (!readings.TryGetValue(ch,out var options)) options = [ch.ToString()];
            forms = (from prefix in forms from value in options
                     select (prefix.Full+value,prefix.Initials+value[0])).Take(64).ToList();
        }
        return forms;
    }
}
