namespace TerrariaInGameWiki;

internal sealed class AiReplyRichText(IWikiRepository repository,Func<string,WikiEntry?> resolveExact)
{
    private readonly AiEntityNames names=new(repository);
    internal string CleanNarration(string text)=>AiGuideVoice.Clean(text,names);

    internal WikiEntry[] EntitiesIn(string text,WikiEntryKind? kind=null)=>names.Mentions(text,kind).DistinctBy(e=>e.Id).ToArray();

    private static WikiEntryKind? Sense(string clause,int pos,bool pylonNpcColumn)
    {
        if(pylonNpcColumn)return WikiEntryKind.Npc;
        var before=clause[..pos].TrimEnd('*','[','「','《','【','“',' ');
        if(before.EndsWith("画作") || before.EndsWith("绘画") || before.EndsWith("挂画"))return WikiEntryKind.Item;
        if(before.EndsWith("NPC",StringComparison.OrdinalIgnoreCase) || before.EndsWith("找") || before.EndsWith("向") || before.EndsWith("从") ||
            clause.Contains("出售") || clause.Contains("入住") || clause.Contains("商店"))return WikiEntryKind.Npc;
        if(clause.Contains("Boss",StringComparison.OrdinalIgnoreCase) || clause.Contains("击败") || clause.Contains("打败") ||
            before.EndsWith("打") || before.EndsWith("挑战"))return WikiEntryKind.Boss;
        return null;
    }

    private static bool HealthUpgrade(string clause)=>clause.Contains("血") || clause.Contains("生命上限") ||
        clause.Contains("颗生命水晶") || clause.Contains("生命水晶补到");

    internal string VerifyAttribution(string text,string question,AiContextSnapshot context,AgentWorkspace? work,IEnumerable<string> previousPlayerTurns)=>
        AiHousingFacts.Verify(AiPlayerAttribution.Verify(text,question,names,context,work,previousPlayerTurns),question,names,context);

    internal IReadOnlyList<WikiInline> Parse(string text,string? question=null)
    {
        text=CleanNarration(text);
        if(text==AiGuideVoice.NoEquipment)return [new TextInline(text)];
        var sceneEntities=AiGuideVoice.IsSceneRequest(question)?names.Mentions(question!).Select(e=>e.Id).ToHashSet(StringComparer.Ordinal):null;
        var runs=new List<WikiInline>();bool bold=false;
        void Plain(string value){if(value.Length>0)runs.Add(new TextInline(value,Bold:bold,HexColor:bold?"#FFE745":null));}
        void Link(string label,WikiEntry e)=>runs.Add(new LinkInline(label,GoalEntities.Link(e),e.PrimaryIcon){Bold=bold});
        foreach(var part in AiGuideVoice.Parts(text))
        {
            string clause=part.Action?part.Text[1..^1]:part.Text;
            bool allow=(!part.Action || AiGuideVoice.GameplayAside(clause,names)) && !AiGuideVoice.Decorative(clause) && !AiGuideVoice.IsDeniedSelfStatement(clause);
            bool CanLink(WikiEntry e,int at)=>!(e.Id=="item:85" && (clause.Contains("升级链条") || clause.Contains("逻辑链条") ||
                clause.Contains("配装链条") || clause.Contains("”的链条") || clause.Contains("」的链条"))) && !AiGuideVoice.SpeakerLabel(e,clause,at) &&
                (sceneEntities==null || sceneEntities.Contains(e.Id) || AiGuideVoice.GivesAdvice(clause));
            int arrow=clause.IndexOf('→');
            if(arrow<0)arrow=clause.IndexOf("->",StringComparison.Ordinal);
            if(arrow<0)arrow=clause.IndexOfAny(['：',':']);
            bool pylonRow=arrow>=0 && clause[..arrow].Contains("晶塔",StringComparison.Ordinal);
            int start=0;
            for(int i=0;i<clause.Length;i++)
            {
                if(clause.AsSpan(i).StartsWith("**",StringComparison.Ordinal))
                {
                    Plain(clause[start..i]);bold=!bold;start=i+2;i++;continue;
                }
                if(clause.AsSpan(i).StartsWith("[[",StringComparison.Ordinal))
                {
                    int end=clause.IndexOf("]]",i+2,Math.Min(256,clause.Length-i-2),StringComparison.Ordinal);
                    if(end>=0)
                    {
                        string label=clause[(i+2)..end];Plain(clause[start..i]);
                        WikiEntry? target=null;
                        if(allow && label.Length>0)
                        {
                            int length=names.Match(label,0,label.Length,Sense(clause,i,pylonRow && i>arrow),out target,out _,HealthUpgrade(clause));
                            if(length!=label.Length)target=resolveExact(label);
                        }
                        if(target!=null && CanLink(target,i))Link(label,target);else Plain(label);
                        i=end+1;start=i+1;continue;
                    }
                }
                if(!allow || i+1>=clause.Length)continue;
                int size=names.Match(clause,i,clause.Length,null,out var entry,out _);
                if(size==0)continue;
                if(entry==null)names.Match(clause,i,clause.Length,Sense(clause,i,pylonRow && i>arrow),out entry,out _,HealthUpgrade(clause));
                if(entry!=null && CanLink(entry,i))
                {
                    Plain(clause[start..i]);Link(clause.Substring(i,size),entry);start=i+size;
                }
                i+=size-1;
            }
            Plain(clause[start..]);
        }
        return runs;
    }
}
