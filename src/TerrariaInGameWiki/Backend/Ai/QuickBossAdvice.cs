using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// For a current summoning check plus a specific movement question, let the model
// select applicable advice. Render the selected mechanics from verified text.
internal sealed record QuickBossAdvice(string Header,string[] Moves,int Limit=2)
{
    internal static QuickBossAdvice? For(string q,AiSummonStatus[] facts)
    {
        if(facts.Length!=1 || !Regex.IsMatch(q,"躲|跑位|走位|怎么走|应对|避开") ||
            Regex.IsMatch(q,"装备|掉落|配装|武器|饰品|制作|规划|待办|药水|队友|专家|大师|传奇|多少|为什么"))return null;
        var s=facts[0];
        string[]? moves=s.Dodge switch{
            AiDodgePattern.EyeCharge when Regex.IsMatch(q,"二阶段|第二阶段|第二形态|冲刺|冲撞")=>[
                "二阶段注意连续冲撞。它朝你直冲时，向冲线侧面移动，或跳到另一层平台。",
                "两个阶段都能穿过物块。留一段能横移、换层的跑道，冲过后再转身输出。",
                "变身时会原地旋转。趁这段时间拉开距离，给下一轮冲撞留出走位空间。"],
            AiDodgePattern.SlimeTeleport when Regex.IsMatch(q,"传送|瞬移|消失|传到|传过来")=>[
                "它消失准备传送时，继续横移，给重现的位置留出空间；看清它出现在哪一侧再决定是否折返。",
                "用开阔地或分层平台留一条退路，避免被本体和小史莱姆挤在墙边。",
                "先躲开本体的接触伤害，再找空隙输出；有穿透武器时可以顺带清掉小史莱姆。"],
            _=>null};
        return moves==null?null:new(s.Current+(Regex.IsMatch(q,"再战|再打|打过|再用|还能")?"之前击败过也可再次手动召唤。":""),moves);
    }
    internal static QuickBossAdvice? Archery(string q,AiContextSnapshot context,IReadOnlyList<BackpackSlot> slots)
    {
        if(!Regex.IsMatch(q,"弓|箭") || !Regex.IsMatch(q,"准备|建议|贴身|跑位") ||
            Regex.IsMatch(q,"掉落|合成|配装|伤害|几发|多少箭能|怎么获得|比较|对比"))return null;
        var boss=context.CarriedSummons.FirstOrDefault(s=>q.Contains(s.Boss,StringComparison.Ordinal));
        if(boss?.Dodge is not (AiDodgePattern.EyeCharge or AiDodgePattern.SlimeTeleport))return null;
        string Counts(IEnumerable<BackpackSlot> items)=>string.Join("、",items.GroupBy(s=>s.ItemId).Select(g=>$"{g.First().Title} ×{g.Sum(s=>(long)s.Stack)}"));
        string bow=Counts(slots.Where(s=>s.ShootsArrows)),arrows=Counts(slots.Where(s=>s.IsArrow));
        if(bow.Length==0)return null;
        string header=$"当前背包：{bow}；"+(arrows.Length==0?"没有查到可配用的箭。":arrows+"。");
        string firing=boss.Dodge==AiDodgePattern.SlimeTeleport?
            "史莱姆王消失时先横移，等它重现、拉开距离后再回身射击，别为了多射一箭停在落点旁。":
            "克苏鲁之眼冲撞时先错开冲线，等它冲过后再回身射击。用长跑道或分层平台给自己留退路。";
        string[] moves=arrows.Length==0?["先在背包或弹药栏装入能供这把弓使用的箭，再开始战斗。",firing]:
            [firing,"开战前留些备用箭。能打多久取决于命中和实际消耗，背包数量只能确定起手弹药。"];
        return new(header,moves,Regex.IsMatch(q,"一条|一个|只给一")?1:2);
    }
    internal string Instruction=>"根据玩家问题选一至两条最合适的已核实走位建议，在最后的 JSON 对象中填写 tactic_ids（从 1 开始的整数数组）。召唤状态及建议由本地显示。"+
        string.Join(" ",Moves.Select((s,i)=>$"{i+1}. {s}"));
    internal string Answer(string? raw)
    {
        var selected=new List<int>();
        string payload=AiPlanParser.SplitPayload(raw??"").Payload;
        if(payload.Length>0)try
        {
            using var doc=JsonDocument.Parse(payload);
            if(doc.RootElement.ValueKind==JsonValueKind.Object && doc.RootElement.TryGetProperty("tactic_ids",out var ids) && ids.ValueKind==JsonValueKind.Array)
                foreach(var id in ids.EnumerateArray())
                    if(id.ValueKind==JsonValueKind.Number && id.TryGetInt32(out int n) && n>=1 && n<=Moves.Length && !selected.Contains(n) && selected.Count<Limit)selected.Add(n);
        }
        catch(JsonException){ /* An invalid choice uses the first two verified suggestions. */ }
        if(selected.Count==0)selected.AddRange(Enumerable.Range(1,Math.Min(Limit,Moves.Length)));
        return Header+"\n"+string.Join("\n",selected.Select(i=>"• "+Moves[i-1]));
    }
}
