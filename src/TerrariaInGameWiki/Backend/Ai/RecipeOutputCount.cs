using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal static class RecipeOutputCount
{
    private const string Number=@"(?<n>[0-9]+|[一二两三四五六七八九十百千零〇万]+)";
    internal const string OutputPrefix=@"(?:[0-9一二两三四五六七八九十百千零〇万]+\s*(?:个|把|件|块|份|瓶|支|枚|条|根|台|双|张|颗|发)?\s*)?";
    private const string Unit=@"(?:个|把|件|块|份|瓶|支|枚|条|根|锭|台|双|张|颗|发)";
    internal static int? Read(string question,WikiEntry product,bool implicitTarget)
    {
        string text=question.Normalize(NormalizationForm.FormKC);
        var names=product.Aliases.Append(product.Title).Append(product.EnglishTitle).Where(n=>!string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n=>n.Length).Select(Regex.Escape);
        string name="(?:"+string.Join("|",names)+")";
        // Require a production verb or a clearly named output. A count in "背包有4个" describes stock.
        var match=Regex.Match(text,@"(?:合成|制作|做出|做|造|目标|我要|需要|给我|\b(?:craft|make|build|produce|recipe for)\s+)\s*"+
            Number+@"\s*"+Unit+@"?\s*"+name,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!match.Success)match=Regex.Match(text,name+@"\s*[x×*]\s*"+Number,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!match.Success && implicitTarget)match=Regex.Match(text,@"(?:合成|制作|想做|要做|做出)\s*"+Number+@"\s*"+Unit+@"(?=$|[\s，,、。.?？！!])");
        if(!match.Success)return null;
        string n=match.Groups["n"].Value;
        const int max=9999999;
        if(char.IsAsciiDigit(n[0]))return int.TryParse(n,NumberStyles.None,CultureInfo.InvariantCulture,out int digits) && digits is >0 and <=max?digits:
            throw new InvalidOperationException(WikiL10n.T("请提供 1–9999999 之间的成品数量。","Choose a quantity between 1 and 9,999,999."));
        if(n.Length>12)throw new InvalidOperationException("请用数字说明成品数量。");
        long total=0,section=0,digit=0;
        foreach(char ch in n)
        {
            int unit=ch switch{'十'=>10,'百'=>100,'千'=>1000,'万'=>10000,_=>0};
            if(unit==10000){total+=(section+digit)*unit;section=digit=0;}
            else if(unit>0){section+=Math.Max(1,digit)*unit;digit=0;}
            else digit=ch=='两'?2:Math.Max(0,"零一二三四五六七八九".IndexOf(ch));
        }
        long count=total+section+digit;
        return count is >0 and <=max?(int)count:throw new InvalidOperationException(WikiL10n.T("请提供 1–9999999 之间的成品数量。","Choose a quantity between 1 and 9,999,999."));
    }
}
