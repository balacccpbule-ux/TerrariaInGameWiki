using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal static class AiToolText
{
    // Endpoints can put their serialized tool syntax in message.content, sometimes ending mid-argument.
    // Only tool_calls is executable. Leave ordinary prose mentioning DSML alone.
    private static readonly Regex Marker=new(@"<\s*/?\s*[｜|]{1,2}DSML[｜|]{1,2}\s*(?:function_calls|tool_calls|calls|invoke|parameter)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static int Find(string? text)=>text!=null && Marker.Match(text) is {Success:true} match?match.Index:-1;
    internal const string Invalid="模型返回了不完整的工具调用，没有生成可用答复。本轮未提交改动。";
    internal static string Historical(string text)
    {
        int at=Find(text);if(at<0)return text;
        const string note="这条旧回复含有内部工具文本，未给出完整答复。";
        var prefix=text[..at].TrimEnd();return prefix.Length==0?note:prefix+"\n"+note;
    }
}
