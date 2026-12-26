namespace TerrariaInGameWiki;

// Match only catalog names. Two-character buckets keep text rendering independent of full-text search.
internal sealed class AiEntityNames
{
    private sealed record Name(string Text,WikiEntry? Default,WikiEntry? Npc,WikiEntry? Boss,WikiEntry? Item,WikiEntry? LifeUpgrade,bool HasItem);
    private readonly Dictionary<int,Name[]> buckets;
    private static bool Eligible(WikiEntry e)=>e.Kind is WikiEntryKind.Item or WikiEntryKind.Npc or WikiEntryKind.Boss or
        WikiEntryKind.Tile or WikiEntryKind.Biome or WikiEntryKind.Buff or WikiEntryKind.Event or WikiEntryKind.Mechanic;
    private static int Key(char a,char b)=>(char.ToUpperInvariant(a)<<16)|char.ToUpperInvariant(b);
    private static bool Word(char c)=>char.IsAsciiLetterOrDigit(c)||c=='_';
    private static WikiEntry? Unique(IEnumerable<WikiEntry> entries)
    {
        using var it=entries.GetEnumerator();
        if(!it.MoveNext())return null;
        var first=it.Current;
        return it.MoveNext()?null:first;
    }

    internal AiEntityNames(IWikiRepository repository)
    {
        var entries=new Dictionary<string,List<WikiEntry>>(StringComparer.OrdinalIgnoreCase);
        void Add(string name,WikiEntry e)
        {
            if(name.Length is <2 or >128 || name!=name.Trim() || !name.Any(char.IsLetter) ||
                name.IndexOfAny(['\n','\r','[',']','*'])>=0 ||
                name is "一个" or "我们" or "可以" or "然后" or "进行" or "这个" or "那个")return;
            if(!entries.TryGetValue(name,out var list))entries[name]=list=[];
            if(!list.Contains(e))list.Add(e);
        }
        foreach(var e in repository.GetAllSummaries().Where(Eligible))
            foreach(var name in e.Aliases.Append(e.Title).Append(e.EnglishTitle))Add(name,e);
        if(repository.ResolveLink(new(NpcId:160)) is {Title:"松露人"} truffle)Add("蘑菇人",truffle);
        if(repository.ResolveLink(new(ItemId:857)) is {EnglishTitle:"Sandstorm in a Bottle"} sand)Add("沙尘暴瓶",sand);
        if(repository.ResolveLink(new(ItemId:5437)) is {EnglishTitle:"Shellphone"} phone)Add("贝壳电话",phone);
        if(repository.GetById("wiki:陨石光剑") is {} blades)Add(blades.Title,blades);
        Name Make(KeyValuePair<string,List<WikiEntry>> pair)
        {
            var (text,all)=pair;
            var canonical=all.Where(e=>text.Equals(e.Title,StringComparison.OrdinalIgnoreCase) ||
                text.Equals(e.EnglishTitle,StringComparison.OrdinalIgnoreCase)).ToArray();
            IEnumerable<WikiEntry> preferred=canonical.Length>0?canonical:all;
            WikiEntry? ItemSense()
            {
                if(all.Any(e=>e.Kind==WikiEntryKind.Item))
                    return Unique(canonical.Where(e=>e.Kind==WikiEntryKind.Item))??Unique(all.Where(e=>e.Kind==WikiEntryKind.Item));
                // Terraria also registers "Torches" as an alias of the placed
                // tile. In a recipe, only use a unique corresponding item.
                if(Unique(preferred) is not {Kind:WikiEntryKind.Tile} tile ||
                    !text.EndsWith("s",StringComparison.OrdinalIgnoreCase) ||
                    !(text.Equals(tile.Title+"s",StringComparison.OrdinalIgnoreCase) ||
                      text.Equals(tile.Title+"es",StringComparison.OrdinalIgnoreCase)) ||
                    !entries.TryGetValue(tile.Title,out var same))return null;
                return Unique(same.Where(e=>e.Kind==WikiEntryKind.Item &&
                    e.Title.Equals(tile.Title,StringComparison.OrdinalIgnoreCase)));
            }
            return new(text,Unique(preferred),Unique(all.Where(e=>e.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss)),
                Unique(all.Where(e=>e.Kind==WikiEntryKind.Boss)),ItemSense(),
                all.FirstOrDefault(e=>e.Id=="item:29" && e.EnglishTitle=="Life Crystal"),all.Any(e=>e.Kind==WikiEntryKind.Item));
        }
        buckets=entries.Select(Make).GroupBy(n=>Key(n.Text[0],n.Text[1]))
            .ToDictionary(g=>g.Key,g=>g.OrderByDescending(n=>n.Text.Length).ToArray());
    }
    internal int Match(string text,int at,int end,WikiEntryKind? hint,out WikiEntry? entry,out bool hasItem,bool healthUpgrade=false)
    {
        entry=null;hasItem=false;
        // In 捏着魔刺 and 拿着火把, 着 belongs to the preceding verb, not to the buff 着魔 / 着火.
        if(at>0 && text[at]=='着' && "拿捏持带戴穿握举提扛抱拎背揣抓挥夹叼捧挂用".Contains(text[at-1]))return 0;
        if(at+1>=end || !buckets.TryGetValue(Key(text[at],text[at+1]),out var names))return 0;
        foreach(var name in names)
        {
            int next=at+name.Text.Length;
            if(next>end || !text.AsSpan(at,name.Text.Length).Equals(name.Text,StringComparison.OrdinalIgnoreCase) ||
                Word(name.Text[0]) && at>0 && Word(text[at-1]))continue;
            if(Word(name.Text[^1]) && next<text.Length && Word(text[next]))
            {
                // A literal longer name won above. Permit regular plurals only
                // in an item context, and never consume part of a longer word.
                if(hint!=WikiEntryKind.Item || name.Item==null || !char.IsAsciiLetter(name.Text[^1]))continue;
                int extra=text.AsSpan(next).StartsWith("es",StringComparison.OrdinalIgnoreCase)?2:
                    text[next] is 'S' or 's'?1:0;
                if(extra==0 || next+extra>end || next+extra<text.Length && Word(text[next+extra]))continue;
                next+=extra;
            }
            entry=healthUpgrade && name.LifeUpgrade!=null?name.LifeUpgrade:hint switch {WikiEntryKind.Npc=>name.Npc??name.Default,
                WikiEntryKind.Boss=>name.Boss??name.Default,WikiEntryKind.Item=>name.Item??name.Default,_=>name.Default};
            hasItem=name.HasItem || entry?.Kind==WikiEntryKind.Item;return next-at;
        }
        return 0;
    }
    internal IEnumerable<WikiEntry> Mentions(string text)=>Mentions(text,null);
    internal IEnumerable<WikiEntry> Mentions(string text,WikiEntryKind? hint)
    {
        for(int i=0;i<text.Length;i++)
        {
            int length=Match(text,i,text.Length,hint,out var entry,out _);
            if(length==0)continue;
            if(entry!=null)yield return entry;
            i+=length-1;
        }
    }

    internal bool ContainsItem(string text)
    {
        for(int i=0;i<text.Length;i++)
        {
            int len=Match(text,i,text.Length,null,out _,out bool item);
            if(item)return true;
            if(len>0)i+=len-1;
        }
        return false;
    }
}
