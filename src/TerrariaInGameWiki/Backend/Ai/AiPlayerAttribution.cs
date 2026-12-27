using System.Text;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

// A question about the guide's imagined gear supplies an item name, not evidence of player ownership.
internal static class AiPlayerAttribution
{
    private static readonly Regex GuideGear=new(@"你(?:自己)?的?(?:手上|手里|左手|右手|脚上|头上|头戴|身穿|手持|手握|身上|腰上|背包|物品栏|装备栏|穿着|戴着|拿着|还有几|有几)|(?:借我|借给我|送你|送给你|给你戴|给你穿)",RegexOptions.CultureInvariant);
    private static readonly Regex Uncertain=new(@"如果|要是|假设|假如|可能|也许|可以|建议|是否|还没|没(?:有|查|说|提|确认)|不(?:知道|确定|清楚|代表)|未(?:知|核实)|无法|不能确认|有没有|[?？]",RegexOptions.CultureInvariant);
    private static readonly Regex Acquisition=new(@"你(?:自己)?(?:已经|刚|曾|亲手|是|在|从).{0,22}(?:翻出来|开出来|捡到|捡回来|拿到|买到|买的|打到|获得|做出来)",RegexOptions.CultureInvariant);
    private static readonly Regex Owns=new(@"(?:在|是|就在)(?:你自己|你|玩家)(?:的)?(?:箱子|箱|仓库|魔法存储|魔法储存|(?i:magic\s*storage)|身上|手里|背包|装备栏|物品栏|东西|装备)|(?:都是|也属于)你(?:自己)?的|你(?:自己)?(?:已经|还|也|早就|现在)?(?:有了?|拿着|戴着|穿着|拥有|带着|装备着)|你(?:的)?(?:手上|手里|主背包|大背包|万象背包|万象行囊|行囊|背包|物品栏|装备栏|身上|箱子|仓库|魔法存储|魔法储存|(?i:magic\s*storage))(?:里|中)?(?:目前|现在|已经)?(?:有|是|拿着|戴着|放着|装着)|你(?:手持|手握|正穿着|正戴着)",RegexOptions.CultureInvariant);
    private static readonly Regex PlayerReport=new(@"我(?:的)?(?:手里|背包|箱子|身上|装备栏|仓库)(?:拿着|放着|有|里|中|的)|我(?:已经|刚|刚刚|现在)?(?:有|穿着|戴着|拿着|捡到|买了|获得|装备了)",RegexOptions.CultureInvariant);

    private static readonly Regex NegativeStock=new(@"你(?:现在|还|已经)?(?:没有|没带|没有拿到)|(?:不在|没在)你(?:的)?(?:箱|仓库|魔法存储|魔法储存|(?i:magic\s*storage)|背包)",RegexOptions.CultureInvariant);
    internal static bool NeedsInventory(string text)=>Owns.IsMatch(text) || Acquisition.IsMatch(text) || NegativeStock.IsMatch(text);
    private static bool RefersToLoadout(string text)=>text.Contains("那身行头") || text.Contains("这套装备") ||
        text.Contains("这两件") || text.Contains("那两件");

    internal static string Verify(string answer,string question,AiEntityNames names,AiContextSnapshot context,AgentWorkspace? work,IEnumerable<string> history)
    {
        bool borrowed=GuideGear.IsMatch(question);
        if(!borrowed && !NeedsInventory(answer))return answer;
        var disputed=(borrowed?names.Mentions(question):names.Mentions(answer)).Where(e=>e.Kind==WikiEntryKind.Item).Select(e=>e.Id).ToHashSet();
        if(disputed.Count==0)return answer;
        var equipped=context.EquippedArmor.Concat(context.EquippedAccessories).SelectMany(names.Mentions).Select(e=>e.Id).ToHashSet();
        var carried=context.TopWeapons.SelectMany(names.Mentions).Select(e=>e.Id).ToHashSet();
        var reported=new HashSet<string>();var worn=new HashSet<string>();var inChests=new HashSet<string>();
        foreach(string turn in history.Append(question))
        foreach(var part in AiGuideVoice.Parts(turn))
        {
            if(Uncertain.IsMatch(part.Text) || !PlayerReport.IsMatch(part.Text))continue;
            foreach(var e in names.Mentions(part.Text))
            {
                reported.Add(e.Id);
                if(part.Text.Contains("戴着") || part.Text.Contains("穿着") || part.Text.Contains("装备了"))worn.Add(e.Id);
                if(part.Text.Contains("箱") || part.Text.Contains("仓库"))inChests.Add(e.Id);
            }
        }

        StringBuilder? clean=null;int offset=0;bool indicated=false;
        var parts=AiGuideVoice.Parts(answer).ToArray();
        bool conditional=false;
        for(int i=0;i<parts.Length;i++)
        {
            string text=parts[i].Text;
            // Keep a named subject with its following ownership predicate across a comma.
            if((text.EndsWith('，') || text.EndsWith(',')) && text.Length<=64 && i+1<parts.Length &&
                !parts[i].Action && !parts[i+1].Action && !Uncertain.IsMatch(text) &&
                (RefersToLoadout(text) || names.Mentions(text).Any(e=>disputed.Contains(e.Id))) &&
                !names.Mentions(parts[i+1].Text).Any(e=>e.Kind==WikiEntryKind.Item) && Owns.IsMatch(parts[i+1].Text))
                text+=parts[++i].Text;
            conditional|=Regex.IsMatch(text,"如果|假如|假设|要是|只要");
            bool hypothetical=conditional;
            if(Regex.IsMatch(text,@"[。！？!?；;\n]$"))conditional=false;
            bool magic=AgentWorkspace.HasMagicStorage(text) && !Regex.IsMatch(text,"合计|一共|加上|背包|箱子");
            bool origin=Acquisition.IsMatch(text),chest=magic || text.Contains("箱") || text.Contains("仓库");
            bool wearing=text.Contains("戴着") || text.Contains("穿着") || text.Contains("装备着");
            bool negative=NegativeStock.IsMatch(text) && !Regex.IsMatch(text,"如果|假如|要是|可能|是否|不确定|[?？]");
            bool inBag=text.Contains("背包") || text.Contains("物品栏") || text.Contains("行囊");
            bool held=text.Contains("手里") || text.Contains("手上") || text.Contains("手持") || text.Contains("手握") || text.Contains("拿着");
            string? correction=null;
            bool unsupported=false;
            if(!hypothetical && ((origin || Owns.IsMatch(text)) && !Uncertain.IsMatch(text) || negative))
            {
                var subjects=names.Mentions(text).Where(e=>disputed.Contains(e.Id));
                if(RefersToLoadout(text))
                    subjects=subjects.Concat(names.Mentions(question).Where(e=>disputed.Contains(e.Id))).DistinctBy(e=>e.Id);
                foreach(var e in subjects)
                {
                    // A current inventory snapshot cannot establish how an item was acquired.
                    bool known=!origin && (chest?inChests.Contains(e.Id) || work?.ObservedOwnership(e,true)==true:
                        wearing?equipped.Contains(e.Id) || worn.Contains(e.Id):equipped.Contains(e.Id) || carried.Contains(e.Id) || reported.Contains(e.Id) || work?.ObservedOwnership(e,false)==true);
                    if(borrowed && !negative)
                    {
                        if(!known){unsupported=true;break;}
                        continue;
                    }
                    var observed=work?.CountForClaim(e,chest,inBag,magic,AgentWorkspace.BagFilter(text));
                    bool haveHeld=names.Mentions(context.HeldItem).Any(v=>v.Id==e.Id);
                    bool supported=wearing?equipped.Contains(e.Id):held?haveHeld:observed?.Count>0 || !chest && !inBag &&
                        (equipped.Contains(e.Id) || carried.Contains(e.Id));
                    if(negative || origin || !supported || Regex.IsMatch(text,@"(?:\d+|[一二两三四五六七八九十百]+)\s*(?:个|把|件|份|块|锭|双|瓶|组)|[×x]\s*\d+"))
                    {
                        unsupported=true;
                        if(!origin && held)
                            correction=string.IsNullOrWhiteSpace(context.HeldItem)?"未查到手持物品。":$"当前手持的是{context.HeldItem}。";
                        else if(!origin && wearing)
                            correction=equipped.Contains(e.Id)?$"当前已装备{e.Title}。":$"当前装备栏中未查到{e.Title}。";
                        else if(!origin && observed is {} count)
                            correction=count.Partial && count.Count==0?$"尚未在已核实范围找到{e.Title}，未同步箱存未知。":$"已核实的{count.Source}中，{e.Title}有 {count.Count} 个。"+(count.Partial?"其他未同步仓储未知。":"");
                        break;
                    }
                }
            }
            if(unsupported)
            {
                clean??=new StringBuilder(answer[..offset]);
                if(!indicated){clean.Append(correction??"这件装备的持有或取得情况还没有核实。");indicated=true;}
            }
            else clean?.Append(text);
            offset+=text.Length;
        }
        return clean?.ToString()??answer;
    }
}
