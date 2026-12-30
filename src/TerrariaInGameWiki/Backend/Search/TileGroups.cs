namespace TerrariaInGameWiki;

// Only the UI folds rows. Keep the full ranked results intact for links, bookmarks and AI.
internal sealed class TileGroups
{
    private readonly HashSet<string> open = new(StringComparer.Ordinal);
    private PlayerSearchResults original = PlayerSearchResults.Empty;
    private Dictionary<string,SearchHit[]> groups = new();

    internal PlayerSearchResults Reset(PlayerSearchResults source,bool enabled=true)
    {
        original=source;
        open.Clear();
        groups.Clear();
        if(!enabled || source.Choices.Length!=0)return source;
        var tiles=source.Hits.Where(h=>h.Kind==WikiEntryKind.Tile && h.DescriptionMatch==null);
        foreach(var group in tiles.GroupBy(h=>(h.SourceMod,h.Title)))
        {
            var members=group.ToArray();
            if(members.Length<2)continue;
            foreach(var hit in members)groups[hit.EntryId]=members;
        }
        return Rows();
    }

    internal string VisibleId(string id)=>groups.TryGetValue(id,out var members) && !open.Contains(members[0].EntryId)
        ?members[0].EntryId:id;

    internal PlayerSearchResults Toggle(string id)
    {
        if(groups.TryGetValue(id,out var members) && !open.Add(members[0].EntryId))
            open.Remove(members[0].EntryId);
        return Rows();
    }

    private PlayerSearchResults Rows()
    {
        if(groups.Count==0)return original;
        List<SearchHit> rows=[];
        // If a tile family outranked its playable namesake, promote only that exact item.
        var items=original.Hits.Where(h=>h.Kind==WikiEntryKind.Item).ToLookup(h=>(h.SourceMod,h.Title));
        HashSet<string> shown=[];
        foreach(var hit in original.Hits)
        {
            if(!groups.TryGetValue(hit.EntryId,out var members))
            {
                if(shown.Add(hit.EntryId))rows.Add(hit);
                continue;
            }
            if(hit.EntryId!=members[0].EntryId)continue;
            foreach(var item in items[(hit.SourceMod,hit.Title)])
                if(shown.Add(item.EntryId))rows.Add(item);
            bool expanded=open.Contains(hit.EntryId);
            rows.Add(hit with { TileVariants=members.Length, Expanded=expanded });
            if(expanded)rows.AddRange(members);
        }
        return original with { Hits=rows, MatchCount=original.Hits.Count };
    }
}
