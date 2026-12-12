using System.Text;
using System.Text.RegularExpressions;

namespace TerrariaInGameWiki;

internal static class AiGuideVoice
{
    internal const string NoEquipment="我是百科向导，没有游戏角色的装备栏。";
    internal readonly record struct Part(string Text,bool Action=false);
    private static readonly string[] Possessives=["我的","本喵的","巴卡的","向导的","我自己的","my "];
    private const string Actor=@"(?:我|本喵|本向导|人家|咱|巴卡|猫娘向导|向导)";
    private const string Modifiers=@"(?>(?:自己|身上|头上|脸上|手中|手里|背上|现在|正在|刚刚|刚|已经|早就|也|还|正|就|可|一直|可正|可是|平时|刚才|特意|会|能|又偷偷|顺手|轻轻|习惯性地|又|最喜欢|喜欢)*)";
    private const string Wear=@"(?:穿着|穿上|穿了|穿的是|穿戴|佩戴|戴着|戴上|戴了|戴的|戴一|戴这|戴那|戴|装备着|装备上|装备了|装备的是|装备的|头戴|身穿)";
    private const string Handle=@"(?:推了推|扶了扶|擦了擦|摸了摸|推推|扶正|推起|推高|戴好|摘下|摘掉|调整|掏出|拿着|拿出|举起|提起|握着|挥动|掂了掂|扛着|背着|抱着|手持|拥有|随身带着|带着|架了架|架回|取出|戴回|用手扶住)";
    private static readonly Regex SelfWear=new(Actor+Modifiers+Wear,RegexOptions.CultureInvariant);
    private static readonly Regex SelfUse=new(Actor+Modifiers+Handle,RegexOptions.CultureInvariant);
    private static readonly Regex Possession=new(Actor+@"(?:自己)?的(?:背包|物品栏|装备栏|饰品栏|装备|配饰|头盔|眼镜|背囊)(?:里|中|上)?(?:现有|装有|放着|有|是|就是|还有|藏着|装着|放了|[：:])",RegexOptions.CultureInvariant);
    private static readonly Regex Directed=new(@"(?:建议|推荐|提醒|帮|告诉|教|给)(?:你|玩家|旅人)|(?:你|玩家|旅人)(?:自己|可以|应该|能|要|先|正|的|去|把|戴|穿|装备|带)",RegexOptions.CultureInvariant);
    private static readonly Regex Denial=new(Actor+@"(?:并|当然|其实|本来|现在)?(?:没|并未|并非|不能|不会|不穿|不戴|不具备)",RegexOptions.CultureInvariant);
    private static readonly Regex ImpliedProp=new(@"(?:护目镜|头盔|面罩|镜片)(?:后面|后|下)(?:面|的)?(?:那双|一双)?(?:眼睛|眼神|眼眸|目光)|(?:鼻梁上|头顶上|我脸上)的护目镜",RegexOptions.CultureInvariant);
    private static readonly Regex Gesture=new(Handle+"|"+Wear,RegexOptions.CultureInvariant);
    private static readonly Regex PutOnSelf=new(Actor+@"(?:自己)?(?:把|将).{1,32}(?:戴|穿|系|装备)(?:在自己|在头|在身|上|好)",RegexOptions.CultureInvariant);
    private static readonly Regex LooksLike=new(@"亮得像|好似|宛如|(?:眼睛|眼神|耳朵|尾巴|心情|心里).{0,12}(?:就像|好像|仿佛|像)|像.{1,24}(?:一样|似的|一般)",RegexOptions.CultureInvariant);
    private static readonly Regex StageLead=new(@"^\s*(?:[（(]|动作[：:]|旁白[：:])?\s*(?>(?:轻轻|随手|顺手|又|悄悄|下意识地)*)(?:推了推|扶了扶|擦了擦|摸了摸|扶正|掏出|架了架|将.{1,24}架回鼻梁)",RegexOptions.CultureInvariant);
    private static readonly Regex StoredByGuide=new(Actor+@"(?:自己)?(?:的)?(?:头上|脸上|手里|身上|包里|背包里|物品栏里)(?:的|有|装着|放着)|(?:是|属于)(?:本喵|巴卡|向导|我)(?:自己)?的?(?:装备|东西|饰品)?[。！!，,；;\s]*$",RegexOptions.CultureInvariant);
    private static readonly Regex HaveItem=new(Actor+Modifiers+@"有(?:了|着)?(?:一[副把个件顶柄]|这[副把个件顶柄])?(?:小小的|自己的)?",RegexOptions.CultureInvariant);
    private static readonly Regex EnglishClaim=new(@"\b(?:I(?:['’]m| am| was) (?:wearing|holding|carrying)|I (?:wear|wore|equipped|put on|own)|my (?:equipment|inventory) (?:is|contains))\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static readonly Regex AdviceTail=new(@"(?:建议你|推荐你|你可以|你应该|玩家可以|旅人可以)",RegexOptions.CultureInvariant);
    private static readonly Regex Gameplay=new(@"(?:可以|需要|建议|推荐|获得|掉落|掉率|制作|合成|配方|装备后|提供|能够|出售|购买|击败|召唤|放置|入住|传送|伤害|防御|前置|用于|→)",RegexOptions.CultureInvariant);
    internal static bool GameplayAside(string text,AiEntityNames names)
    {
        string body=Unmark(text).Trim();
        return Gameplay.IsMatch(body) || names.Match(body,0,body.Length,null,out _,out _)==body.Length && body.Length>0;
    }
    // Carrying stage props is still a physical claim even when the noun has no wiki entry.
    private static readonly Regex CarriedProp=new(Actor+@"(?:自己|现在|能|会|还|也|正)*(?:能带上的是|带上的是|扛着|攥着|揣着|挎着|抱在怀里)|"+Actor+@"(?:把|将).{1,24}(?:抱在胸口|塞进.{0,5}口袋|揣进怀里)|"+Actor+@"把手里的.{1,12}(?:一放|放下|收起)",RegexOptions.CultureInvariant);
    private static readonly Regex OwnNotebook=new(Actor+@"(?:自己的|的|手里的|怀里的)?(?:小本子|笔记本|手账)(?:上|里|中|空着|夹着|写满)",RegexOptions.CultureInvariant);
    private static readonly Regex NotebookLookup=new(@"(帮你|替你|为你)翻(?:看)?(?:小?本子|笔记本)查资料",RegexOptions.CultureInvariant);
    private static readonly Regex WritingProp=new(@"(?:小本子|笔记本|小册子|手账|围裙口袋|笔尖|纸笔|铅笔|羽毛笔|(?:把|拿起|放下|握紧)笔)",RegexOptions.CultureInvariant);
    private static readonly Regex PropMotion=new(@"摊开|翻开|合上|塞进|抱在|掏出|拿起|摆正|圈了|落纸|放下|收起|夹在|攥着|放回|握紧",RegexOptions.CultureInvariant);
    private static readonly Regex RoleDescription=new(@"(?:我(?:这边)?|本喵|巴卡)(?:只?是|就是|作为)[^。！？；，,]{0,16}的$",RegexOptions.CultureInvariant);
    private static readonly Regex SceneDetail=new(@"(?:剑尖|刀尖|帽檐|耳尖|尾尖|发梢|眼底|肩头).{0,12}(?:挂着|缀着|闪着|映着|摇曳|一闪一闪)",RegexOptions.CultureInvariant);
    internal static bool Decorative(string clause)=>IsFigurative(clause) || SceneDetail.IsMatch(clause);
    internal static bool IsSceneRequest(string? text)=>text!=null &&
        (text.Contains("打个招呼") || text.Contains("营地重逢") || text.Contains("演一小段") || text.Contains("演一段") ||
         text.Contains("日常闲聊") || text.Contains("纯闲聊") || text.Contains("只聊日常")) && !Gameplay.IsMatch(text);
    internal static bool GivesAdvice(string text)=>Gameplay.IsMatch(text);
    private static bool SingleStar(string s,int i)=>s[i]=='*' && (i==0 || s[i-1]!='*') && (i+1==s.Length || s[i+1]!='*');
    internal static IEnumerable<Part> Parts(string text)
    {
        int start=0;
        for(int i=0;i<text.Length;i++)
        {
            if(text[i] is '(' or '（')
            {
                int end=text.IndexOf(text[i]=='('?')':'）',i+1,Math.Min(256,text.Length-i-1));
                if(end>i && !text.AsSpan(i,end-i).Contains('\n'))
                {
                    string inner=text[(i+1)..end];
                    if(StageLead.IsMatch(inner) || ImpliedProp.IsMatch(inner) || SelfWear.IsMatch(inner) || SelfUse.IsMatch(inner))
                    {
                        if(i>start)yield return new(text[start..i]);
                        yield return new(text[i..(end+1)],true);start=end+1;i=end;continue;
                    }
                }
            }
            if(SingleStar(text,i) && i+1<text.Length && !char.IsWhiteSpace(text[i+1]))
            {
                int end=i+1;
                while(end<text.Length && text[end]!='\n' && !SingleStar(text,end))end++;
                if(end<text.Length && text[end]=='*' && end>i+1 && !char.IsWhiteSpace(text[end-1]))
                {
                    if(i>start)yield return new(text[start..i]);
                    yield return new(text[i..(end+1)],true);start=end+1;i=end;continue;
                }
            }
            if("，,。！？!?；;\n".Contains(text[i]))
            {
                yield return new(text[start..(i+1)]);start=i+1;
            }
        }
        if(start<text.Length)yield return new(text[start..]);
    }
    private static string Unmark(string s)=>s.Replace("[[","").Replace("]]","").Replace("*","").Replace("「","").Replace("」","");
    private static bool MentionsSpeaker(string s)=>s.Contains('我') || s.Contains('咱') || s.Contains("本喵") ||
        s.Contains("巴卡") || s.Contains("向导") || s.Contains("人家") || s.Contains("my ",StringComparison.OrdinalIgnoreCase) ||
        s.Contains("I ",StringComparison.OrdinalIgnoreCase) || s.Contains("I'",StringComparison.OrdinalIgnoreCase) || s.Contains("I’",StringComparison.OrdinalIgnoreCase);
    internal static bool SpeakerLabel(WikiEntry e,string clause,int index)
    {
        if(e.Title!="向导" && !e.EnglishTitle.Equals("Guide",StringComparison.OrdinalIgnoreCase))return false;
        var prefix=clause[..index].TrimEnd('*','[','「',' ');
        return RoleDescription.IsMatch(prefix) || prefix.EndsWith("本") || prefix.EndsWith("百科") || prefix.EndsWith("你的") || prefix.EndsWith("作为") ||
            prefix.EndsWith("我这个") || prefix.EndsWith("我是") || prefix.EndsWith("我是个");
    }
    private static bool FalseClaim(Part part,AiEntityNames names)
    {
        if(!part.Action && !MentionsSpeaker(part.Text) && !StageLead.IsMatch(part.Text) && !ImpliedProp.IsMatch(part.Text))return false;
        var body=Unmark(part.Action?part.Text[1..^1]:part.Text);
        // These subjects explicitly identify somebody other than the assistant.
        body=body.Replace("NPC 向导","NPC",StringComparison.OrdinalIgnoreCase).Replace("NPC向导","NPC",StringComparison.OrdinalIgnoreCase)
            .Replace("游戏里的向导","NPC").Replace("城镇向导","NPC");
        // A later recommendation must not grant permission to an earlier self-claim.
        var direct=Directed.Match(body);
        string self=direct.Success?body[..direct.Index]:body;
        if(SelfWear.IsMatch(body) || PutOnSelf.IsMatch(body) || Possession.IsMatch(body) || EnglishClaim.IsMatch(body))return true;
        if(SelfUse.IsMatch(body) && names.ContainsItem(body))return true;
        if(Denial.IsMatch(self))return false;
        if(OwnNotebook.IsMatch(body) || CarriedProp.IsMatch(self) || WritingProp.IsMatch(self) && PropMotion.IsMatch(self) && (part.Action || MentionsSpeaker(self)))return true;
        var have=HaveItem.Match(self);
        if(have.Success)
        {
            int at=have.Index+have.Length;
            int count=names.Match(self,at,self.Length,null,out _,out bool item);
            var tail=self.AsSpan(at+count);
            if(item && !tail.StartsWith("的配方") && !tail.StartsWith("的资料") && !tail.StartsWith("的攻略"))return true;
        }
        if((ImpliedProp.IsMatch(self) || StageLead.IsMatch(self) || StoredByGuide.IsMatch(self) ||
            part.Action && !GameplayAside(body,names) && Gesture.IsMatch(self)) && names.ContainsItem(self))return true;
        // Bind the possessive to the actual catalog noun, not to an unrelated phrase such as 我的建议.
        foreach(var marker in Possessives)
        {
            int pos=self.IndexOf(marker,StringComparison.OrdinalIgnoreCase);
            if(pos>=0 && names.Match(self,pos+marker.Length,self.Length,null,out _,out bool item)>0 && item)return true;
        }
        return false;
    }
    internal static bool IsFigurative(string s)=>(s.Contains('像') || s.Contains("好似") || s.Contains("宛如") || s.Contains("仿佛")) && LooksLike.IsMatch(s);
    internal static bool IsDeniedSelfStatement(string s)=>MentionsSpeaker(s) && Denial.IsMatch(s) && !Directed.IsMatch(s);
    internal static string Clean(string text,AiEntityNames names)
    {
        if(text.Contains("本子查资料") || text.Contains("笔记本查资料"))text=NotebookLookup.Replace(text,"$1查资料");
        StringBuilder? edited=null;int offset=0;
        foreach(var part in Parts(text))
        {
            if(FalseClaim(part,names))
            {
                edited??=new StringBuilder(text[..offset]);
                if(!part.Action && AdviceTail.Match(part.Text) is {Success:true,Index:>0} advice)
                {
                    string tail=part.Text[advice.Index..];
                    if(!FalseClaim(new Part(tail),names))edited.Append(tail);
                }
            }
            else edited?.Append(part.Text);
            offset+=part.Text.Length;
        }
        if(edited==null)return text;
        var safe=edited.ToString().Trim().TrimStart('，',',','。','；',';').TrimStart();
        return string.IsNullOrWhiteSpace(safe)?NoEquipment:safe;
    }
}
