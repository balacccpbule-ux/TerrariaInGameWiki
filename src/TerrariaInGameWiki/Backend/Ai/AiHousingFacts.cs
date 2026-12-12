using System.Text;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal static class AiHousingFacts
{
    private static readonly Regex Claim=new(@"(?:已经|已|早就|早已|还没|尚未|未|没有|不再)(?:有住房|入住|住进|搬进|搬来)|(?:住在|住进|住)(?:了)?你(?:的)?(?:家|基地)|(?:入住了|搬来了)|你(?:的)?(?:家里|基地里)(?:已经)?有",RegexOptions.CultureInvariant);
    internal static string Verify(string text,string question,AiEntityNames names,AiContextSnapshot context)
    {
        string[] Npcs(string s)=>names.Mentions(s,WikiEntryKind.Npc).Where(e=>e.Kind==WikiEntryKind.Npc).Select(e=>e.Title).Distinct().ToArray();
        string Fact(string npc)=>context.HousedNpcs==null?$"{npc}的入住状态尚未核实。":context.HousedNpcs.Contains(npc)?
            $"当前世界已为{npc}分配住房。":$"当前世界没有查到{npc}已分配的住房。";
        var questionNpcs=Npcs(question);
        if(questionNpcs.Length==1 && Regex.IsMatch(question,"(?:入住|搬来|搬进来|住进来)(?:了)?[没吗][有呢啊]?[？?。，、\\s]*(?:(?:请|用|只要|只用)*(?:一句话|简短)(?:回答|说明|告诉我)?[。！!\\s]*)?$") &&
            !Regex.IsMatch(question,"如果|假设|怎么|怎样|条件|为什么|之后|以后|卖|还有|顺便|以及|该|如何|详细"))
            return Fact(questionNpcs[0]);
        if(!Claim.IsMatch(text) || !Regex.IsMatch(text,"入住|搬|住|家里|基地"))return text;
        string? last=null;bool conditional=false;
        var output=new StringBuilder();bool changed=false;
        foreach(var part in AiGuideVoice.Parts(text))
        {
            string clause=part.Text;var npcs=Npcs(clause);
            conditional|=Regex.IsMatch(clause,"如果|假如|假设|要是|只要");
            bool hypothetical=conditional;
            if(Regex.IsMatch(clause,@"[。！？!?；;\n]$"))conditional=false;
            if(npcs.Length==1)last=npcs[0];
            if(!part.Action && !hypothetical && Claim.IsMatch(clause) && Regex.IsMatch(clause,"入住|搬来|搬进|住进|住在|住你|住房|家里|基地") &&
                !Regex.IsMatch(clause,"如果|只要|才能|条件|可能|可以|是否|想让|尚未核实|还没核实|[?？]"))
            {
                var npc=npcs.Length==1?npcs[0]:npcs.Length==0 && Regex.IsMatch(clause,@"^\s*[她他]")?last??questionNpcs.SingleOrDefaultIfOne():null;
                if(npc!=null)
                {
                    string fact=Fact(npc);
                    int note=clause.IndexOfAny(['（','(']);
                    if(note>0 && !Claim.IsMatch(clause[..note]))output.Append(clause[..note]).Append('。');
                    output.Append(fact);changed=true;continue;
                }
            }
            output.Append(clause);
            if(clause.TrimEnd().EndsWith('。'))last=null;
        }
        return changed?output.ToString():text;
    }
    private static string? SingleOrDefaultIfOne(this string[] items)=>items.Length==1?items[0]:null;
}
