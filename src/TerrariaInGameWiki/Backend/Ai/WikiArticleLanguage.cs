using System.Globalization;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// Match language names locally. Neither a free-form prompt nor an arbitrary path
// segment is ever accepted as the translation target.
internal static class WikiArticleLanguage
{
    internal static readonly (string Code,string Zh,string En,string Native)[] Choices=[
        ("zh-Hans","简体中文","Simplified Chinese","中文"),("zh-Hant","繁体中文","Traditional Chinese","繁體中文"),
        ("en-US","英语","English","English"),("ja","日语","Japanese","日本語"),("ko","韩语","Korean","한국어"),
        ("de","德语","German","Deutsch"),("fr","法语","French","Français"),("es","西班牙语","Spanish","Español"),
        ("ru","俄语","Russian","Русский"),("pt","葡萄牙语","Portuguese","Português"),("it","意大利语","Italian","Italiano"),
        ("pl","波兰语","Polish","Polski"),("tr","土耳其语","Turkish","Türkçe"),("uk","乌克兰语","Ukrainian","Українська"),
        ("nl","荷兰语","Dutch","Nederlands"),("cs","捷克语","Czech","Čeština"),("id","印尼语","Indonesian","Bahasa Indonesia"),
        ("sv","瑞典语","Swedish","Svenska"),("da","丹麦语","Danish","Dansk"),("fi","芬兰语","Finnish","Suomi"),
        ("nb","挪威语","Norwegian","Norsk"),("hu","匈牙利语","Hungarian","Magyar"),("ro","罗马尼亚语","Romanian","Română"),
        ("sk","斯洛伐克语","Slovak","Slovenčina"),("hr","克罗地亚语","Croatian","Hrvatski"),("bg","保加利亚语","Bulgarian","Български"),
        ("ca","加泰罗尼亚语","Catalan","Català"),("ms","马来语","Malay","Bahasa Melayu"),("tl","菲律宾语","Filipino","Filipino"),
        ("et","爱沙尼亚语","Estonian","Eesti"),("lv","拉脱维亚语","Latvian","Latviešu"),("lt","立陶宛语","Lithuanian","Lietuvių"),
        ("vi","越南语","Vietnamese","Tiếng Việt"),("th","泰语","Thai","ไทย")
    ];
    private static readonly Dictionary<string,string> Aliases=BuildAliases();
    private static Dictionary<string,string> BuildAliases()
    {
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (code,zh,en,native) in Choices)
        {
            map[code]=map[zh]=map[en]=map[native]=code;
            if(zh.EndsWith('语'))map[zh[..^1]+"文"]=code;
        }
        foreach(string text in new[]{"zh","zh-CN","zh-SG","简中","简体","中文简体","汉语","汉字","Chinese","简体中文（中国）"})map[text]="zh-Hans";
        foreach(string text in new[]{"zh-TW","zh-HK","zh-MO","繁中","繁体","繁體","繁體字"})map[text]="zh-Hant";
        map["en"]=map["en-GB"]=map["en-AU"]="en-US";
        map["日文"]=map["日语"]="ja";map["韩文"]="ko";map["西语"]="es";map["葡语"]="pt";
        map["no"]="nb";map["jp"]="ja";map["kr"]="ko";
        return map;
    }
    internal static string? Parse(string? text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>48)return null;
        string name=text.Trim().Replace('_','-');
        if(Aliases.TryGetValue(name,out var code))return code;
        // Only allow region codes for supported languages.
        if(name.Length==5 && name[2]=='-' && name.All(c=>c=='-'||char.IsAsciiLetter(c)) &&
            Aliases.TryGetValue(name[..2],out code))
        {
            try{if(CultureInfo.GetCultures(CultureTypes.SpecificCultures)
                .Any(c=>c.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))return code;}
            catch(CultureNotFoundException){}
        }
        return null;
    }
    internal static string Resolve(string? preference)=>Parse(preference)??Parse(WikiUi.Language)??(WikiL10n.IsChinese?"zh-Hans":"en-US");
    internal static string Label(string code)
    {
        var choice=Choices.FirstOrDefault(x=>x.Code==code);
        return choice.Code==null?code:WikiUi.Chinese?choice.Zh:choice.En;
    }
    internal static string PromptName(string code)=>code switch
    {
        "zh-Hans"=>"Simplified Chinese (简体中文)",
        "zh-Hant"=>"Traditional Chinese (繁體中文)",
        "en-US"=>"natural English",
        _=>Choices.FirstOrDefault(x=>x.Code==code).En??code
    };

    // Wiki pages are commonly English or Chinese. Be conservative with isolated
    // item names and all-caps acronyms, especially on pages in Latin scripts.
    internal static bool Han(char c)=>c is >= '\u3400' and <= '\u9fff';
    private static bool Kana(char c)=>c is >= '\u3040' and <= '\u30ff';
    private static bool Hangul(char c)=>c is >= '\uac00' and <= '\ud7af';
    private static bool Cyrillic(char c)=>c is >= '\u0400' and <= '\u052f';
    private static bool Thai(char c)=>c is >= '\u0e00' and <= '\u0e7f';
    private static readonly Regex English=new(@"\b(?:the|this|that|with|from|which|when|into|dropped|crafted|item|weapon|material|player|used|deals|damage|and|can|has|will|for|while|is|by|to|of)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    private static readonly Regex OtherLatin=new(@"\b(?:der|die|das|einem|einer|eine|und|wird|des|mit|une|le|la|les|est|aux|avec|pour|dans|sur|el|las|los|del|con|por|una|para|este|que|uma|dos|com|como|della|gli|degli|per|nel)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    // Common, unambiguous variants in Terraria tooltips. Do not treat shared Han
    // characters or a lone item name as evidence that a script conversion is needed.
    internal static bool OtherChineseScript(string text,string code)
    {
        var variants=code=="zh-Hant"
            ? "这来个为与时发会体从装备获伤击敌开关战斗级矿锭铁术长远药剂转换层达数动弹蓝宝图块难强"
            : "這來個為與時發會體後從製裝備獲傷擊敵開關戰鬥級礦錠鐵術長遠藥劑轉換層達數動彈藍寶圖塊難強";
        int matches=0;
        foreach(char c in text)
            if(variants.Contains(c) && ++matches>=3)return true;
        return false;
    }
    internal static bool Foreign(string text,string code)
    {
        if(code.StartsWith("zh",StringComparison.OrdinalIgnoreCase))
            return text.Any(c=>char.IsAsciiLetter(c)||Kana(c)||Hangul(c)||Cyrillic(c)||Thai(c)) || OtherChineseScript(text,code);
        if(code=="ja" && text.Any(Kana))return text.Count(char.IsAsciiLetter)>=24;
        if(text.Any(Han))return true;
        if(code!="ja" && text.Any(Kana) || code!="ko" && text.Any(Hangul) || code!="th" && text.Any(Thai) ||
           code is not ("ru" or "uk" or "bg") && text.Any(Cyrillic))return true;
        if(code is "ru" or "uk" or "bg" or "ja" or "ko" or "th")return text.Any(char.IsAsciiLetter);
        bool looksEnglish=English.Count(text)>=2;
        if(code.StartsWith("en",StringComparison.OrdinalIgnoreCase))
            return !looksEnglish && (text.Count(c=>c>127 && char.IsLetter(c))>=3 || OtherLatin.Count(text)>=2);
        return looksEnglish || text.Count(char.IsAsciiLetter)>=24 && English.IsMatch(text);
    }
    internal static bool Needs(IReadOnlyList<WikiTranslationUnit> units,string code)
    {
        int count=0,totalHan=0;
        foreach(var unit in units)
        {
            string s=unit.Plain;
            if(!Foreign(s,code))continue;
            int han=s.Count(Han),letters=s.Count(char.IsLetter);
            if(code.StartsWith("zh",StringComparison.OrdinalIgnoreCase)){
                if(han>=8 && OtherChineseScript(s,code))return true;
                if(s.Count(c=>Kana(c)||Hangul(c)||Cyrillic(c)||Thai(c))>=8)return true;
                if(han*5>=letters-han)continue;
                count+=letters-han;
            }
            else if((totalHan+=han)>=10 || s.Count(c=>Kana(c)||Hangul(c)||Cyrillic(c)||Thai(c))>=10)return true;
            else if(han>0)count+=han*2;
            else count+=letters;
            if(count>=24)return true;
        }
        return false;
    }
}
