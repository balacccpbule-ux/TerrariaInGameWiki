using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// A last resort for player searches only. The caller has already parsed the
// source, applied visibility filters and tried the complete original query.
internal static class PlayerQuery
{
    // Recognise a small set of question frames. Match the boundaries, never
    // search arbitrary fragments in a sentence or discard a literal title.
    private const RegexOptions Options=RegexOptions.NonBacktracking|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    private const string ActionZh=@"(?:制作|合成|获得|获取|拿到|得到|找到|弄到|刷到|做出|掉落|使用|做|找|买|刷|弄|搞|拿|用|有)";
    private const string QuestionZh=@"(?:(?:是)?(?:要|该|能|可以)?(?:怎么|如何|咋)(?:才能|才可以|可以|能)?"+ActionZh+
        @"(?:的)?|(?:从|在)?哪(?:里|儿)?(?:可以|能|才能)?"+ActionZh+")";
    private const string ActionEn=@"(?:craft|make|get|obtain|build|find|buy|use|mine|farm)";
    private const string Person=@"(?:i|we|you)";
    private const string QuestionEn=@"(?:(?:how|where) (?:to|(?:do|can|should) "+Person+@")|can "+Person+@") "+ActionEn+" ";
    private const string NeedsEn=@"(?:what(?: materials| ingredients)? do "+Person+@" need (?:for|to "+ActionEn+
        @")|(?:what(?: is|'s) the )?(?:crafting )?recipe for) ";
    private static readonly Regex ChinesePrefix=new("^"+QuestionZh,Options);
    private static readonly Regex EnglishPrefix=new("^"+QuestionEn,Options);
    private static readonly Regex Requirements=new("^"+NeedsEn,Options);
    private static readonly Regex Suffix=new("(?:"+QuestionZh+
        @"|(?:的)?(?:合成方法|合成配方|合成材料|合成表|配方|材料|用途)|(?:需)?要(?:什么|哪些|啥)(?:材料)?"+
        @"|怎么来|从哪(?:里|儿)?来|在哪(?:里|儿)?|有(?:什么|啥)用| (?:crafting recipe|recipe|ingredients))$",Options);
    private static readonly Regex TwoSided=new(@"^(?:what (?:is|are) (?<item>.+) used for|where (?:is|are) (?<item>.+) found|where (?:does|do) (?<item>.+) come from)$",Options);
    private static readonly Regex Production=new(@"^(?:我)?(?:想|想要|要)?(?:制作|合成|做)",Options);
    private static readonly Regex Quantity=new(@"^(?:一|\d{1,4})(?:个|把|根|件|块|张|瓶|套|支|座|台|盏|组)",Options);

    // Compile the bounded patterns with the rest of the client-side index,
    // rather than on the first mistyped key while playing.
    internal static void Prepare()
    {
        foreach(Regex pattern in new[]{ChinesePrefix,EnglishPrefix,Requirements,Suffix,TwoSided,Production,Quantity})
            _=pattern.IsMatch("");
    }

    internal static IEnumerable<string> Singulars(string key)
    {
        if(key.Length<5 || !key.EndsWith('s') || key.EndsWith("ss",StringComparison.Ordinal) || !key.All(char.IsAsciiLetter))yield break;
        yield return key[..^1];
        if(key.EndsWith("es",StringComparison.Ordinal))yield return key[..^2];
        if(key.EndsWith("ies",StringComparison.Ordinal))yield return key[..^3]+"y";
    }

    // Keep the intact candidate first (a title may start with "The" or a
    // numeral). Fuzzy matching is allowed only for the stripped subject.
    internal static string[] ItemNames(string input,out string? subject)
    {
        subject=null;
        if(input.Length>256)return [];
        string text=string.Join(" ",input.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries))
            .TrimEnd('?','？','。','!','！','.', '啊','呀','呢','嘛',' ','~','～');
        foreach(string opening in new[]{"请问一下","请问","我想知道","please "})
            if(text.StartsWith(opening,StringComparison.OrdinalIgnoreCase)){text=text[opening.Length..].TrimStart(' ','，',',');break;}
        foreach(string ending in new[]{" please"," in Terraria"})
            if(text.EndsWith(ending,StringComparison.OrdinalIgnoreCase))text=text[..^ending.Length].TrimEnd(' ', ',');
        var pair=TwoSided.Match(text);
        if(pair.Success)text=pair.Groups["item"].Value;
        else
        {
            var prefix=(text.Length>0 && char.IsAsciiLetter(text[0])?EnglishPrefix:ChinesePrefix).Match(text);
            if(!prefix.Success)prefix=Requirements.Match(text);
            if(prefix.Success)text=text[prefix.Length..].TrimStart();
            else
            {
                var suffix=Suffix.Match(text);
                if(!suffix.Success)return [];
                text=text[..suffix.Index].TrimEnd();
                if(suffix.Value.Contains('要'))
                    text=Production.Replace(text,"",1).TrimStart();
            }
        }
        var intact=Pinyin.Key(text);
        foreach(string article in new[]{"an ","a ","the ","some "})
            if(text.StartsWith(article,StringComparison.OrdinalIgnoreCase)){text=text[article.Length..];break;}
        var key=Pinyin.Key(text);
        var quantity=Quantity.Match(key);
        if(quantity.Success && key.Length>quantity.Length)key=key[quantity.Length..];
        // A one-character Chinese noun such as 床 must match exactly.
        if(key.Length==0 || key.Length==1 && key[0] is not (>= '\u4e00' and <= '\u9fff'))return [];
        subject=key;
        return intact==key ? [key,..Singulars(key)] : [intact,key,..Singulars(key)];
    }

    internal static bool CanSuggest(string key)=>key.Length is >=2 and <=40 &&
        (key.All(c=>c is >= '\u4e00' and <= '\u9fff') || key.Length>=5 && key.All(char.IsAsciiLetter));

    // One insertion, deletion, substitution or a key displaced by one or two positions.
    // Short Chinese words require an exact phonetic match instead.
    internal static bool Near(string a,string b)
    {
        if(a.Length<5 || !char.IsAsciiLetter(a[0]) || b.Length<4 || Math.Abs(a.Length-b.Length)>1)return false;
        ReadOnlySpan<char> left=a,right=b;
        if(left.Length>right.Length){left=b;right=a;}
        int i=0;
        while(i<left.Length && left[i]==right[i])i++;
        if(i==left.Length)return left.Length!=right.Length;
        if(left.Length!=right.Length)return left[i..].SequenceEqual(right[(i+1)..]);
        return left[(i+1)..].SequenceEqual(right[(i+1)..]) ||
            i+1<left.Length && left[i]==right[i+1] && left[i+1]==right[i] && left[(i+2)..].SequenceEqual(right[(i+2)..]) ||
            i+2<left.Length && left[(i+3)..].SequenceEqual(right[(i+3)..]) &&
            (left[i]==right[i+2] && left.Slice(i+1,2).SequenceEqual(right.Slice(i,2)) ||
             right[i]==left[i+2] && right.Slice(i+1,2).SequenceEqual(left.Slice(i,2)));
    }
}
