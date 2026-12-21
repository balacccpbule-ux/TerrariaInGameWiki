using System.Globalization;

namespace TerrariaInGameWiki;

// Interface language is independent of world data, article translation and saved identifiers.
// Only literal labels at the call site can be looked up. No interception of player input.
internal static class WikiUi
{
    internal static readonly (string Code,string Name)[] Native = [
        ("zh","简体中文"),("en","English"),("de","Deutsch"),("es","Español"),
        ("fr","Français"),("it","Italiano"),("pt","Português"),("pl","Polski"),("ru","Русский")];
    // Use Latin or Cyrillic scripts which can be drawn by the game's bundled fonts.
    internal static readonly (string Code,string Name)[] Additional = [
        ("nl","Nederlands"),("tr","Türkçe"),("uk","Українська"),("cs","Čeština"),("id","Bahasa Indonesia"),
        ("sv","Svenska"),("da","Dansk"),("fi","Suomi"),("nb","Norsk"),("hu","Magyar"),
        ("ro","Română"),("sk","Slovenčina"),("hr","Hrvatski"),("bg","Български"),("ca","Català"),
        ("ms","Bahasa Melayu"),("tl","Filipino"),("et","Eesti"),("lv","Latviešu"),("lt","Lietuvių")];

    internal static bool Known(string code) => Native.Any(x=>x.Code==code) || Additional.Any(x=>x.Code==code);
    internal static string Normalize(string? culture)
    {
        string code=(culture??"").Split('-','_')[0].ToLowerInvariant();
        return Known(code)?code:"en";
    }

    internal static readonly Dictionary<string,string[]> Labels = Parse();
    private static Dictionary<string,string[]> Parse()
    {
        var table=new Dictionary<string,string[]>(StringComparer.Ordinal);
        foreach(var line in UiPhrases.Rows.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            var values=line.TrimEnd('\r').Split('|');
            if(values.Length!=Native.Length-1 || values.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Malformed UI row: "+values[0]);
            table.Add(values[0],values);
        }
        return table;
    }

    internal static string Language {get;private set;}="";
    private static int column;
    private static IReadOnlyDictionary<string,string> supplement=new Dictionary<string,string>();
    internal static bool Chinese => Language=="" ? WikiL10n.IsChinese : Language=="zh";
    internal static void Apply(string code,IReadOnlyDictionary<string,string>? cache=null)
    {
        Language=code;
        column=Array.FindIndex(Native,x=>x.Code==code)-1;
        supplement=cache??new Dictionary<string,string>();
    }

    internal static string T(string zh,string en)
    {
        if(Chinese)return zh;
        if(column==0)return en;
        if(column>0 && Labels.TryGetValue(en,out var row))return row[column];
        return supplement.GetValueOrDefault(en)??en;
    }

    internal static string BundledHint(string source)=>Chinese?source:supplement.GetValueOrDefault(source)??source;

    internal static string Format(string zh,string en,params object[] values) =>
        string.Format(CultureInfo.CurrentCulture,T(zh,en),values);
}
