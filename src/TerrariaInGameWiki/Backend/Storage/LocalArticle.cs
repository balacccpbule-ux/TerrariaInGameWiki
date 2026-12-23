namespace TerrariaInGameWiki;

// This is a read-only presentation, never handed to translation, persistence or search.
internal static class LocalArticle
{
    internal static bool Han(string text)=>text.Any(c=>c is >= '\u3400' and <= '\u9fff');
    internal static bool HasChineseSource(WikiEntry e)=>e.Source.Origin==WikiOrigin.Offline &&
        e.SourceMod=="Terraria" && (Han(e.Summary)||e.Sections.Any(s=>Han(s.Heading)));

    internal static WikiEntry? Preview(WikiEntry e,IWikiRepository repo,IReadOnlyDictionary<int,int> stock,
        Func<int,string> station)
    {
        if(WikiL10n.IsChinese || !HasChineseSource(e))return null;
        var lines=new List<string>();
        string note=EnglishFieldNotes.Note(e);
        var rt=e.RuntimeData;
        string? native=rt?.Item?.Tooltip.FirstOrDefault(s=>!string.IsNullOrWhiteSpace(s)&&!Han(s))??rt?.Buff?.Description;
        if(WikiUi.Language is not ("" or "en") && !string.IsNullOrWhiteSpace(native))note=native;
        if(note.Length>0)lines.Add(note);
        else if(!string.IsNullOrWhiteSpace(native)&&!Han(native))lines.Add(native);
        string Item(int id)=>repo.ResolveLink(new(ItemId:id))?.Title??"#"+id;
        if(rt?.Item is {} item)
        {
            if(item.CraftedFrom.FirstOrDefault(r=>r.Stack>0 && r.Ingredients.Count>0) is {} recipe)
            {
                string Material(Ingredient i,long count)
                {
                    string label=Item(i.ItemId);
                    if(i.Alternatives.Count>0)label=label=="Wood"?"Any wood":label+WikiUi.T("（可替代）"," or similar");
                    return label+" ×"+count;
                }
                string Join(IEnumerable<string> parts)=>string.Join(" + ",parts.Take(4))+(parts.Skip(4).Any()?" …":"");
                string where=recipe.Stations.Count==0?WikiUi.T("可徒手合成","By hand"):
                    string.Join(" + ",recipe.Stations.Select(station));
                lines.Add(WikiUi.Format("产出 ×{0}","Makes {0}",recipe.Stack)+"   ·   "+where+"   ·   "+
                    Join(recipe.Ingredients.Select(i=>Material(i,i.Stack)))+(recipe.Conditions.Count>0?WikiUi.T(" · 另有条件"," · Check conditions"):""));
                var allocation=RecipeMaterials.Allocate(recipe.Ingredients,stock,1);
                var shortage=recipe.Ingredients.Select((i,k)=>(i,need:i.Stack-allocation[k])).Where(x=>x.need>0).ToArray();
                lines.Add(shortage.Length==0?WikiUi.T("材料已齐","Materials ready"):
                    (KnownMaterialCounts.Scope(stock)==ChestCoverage.Complete?WikiUi.T("还缺 · ","Missing · "):WikiUi.T("未核实 · ","Unverified · "))+
                    Join(shortage.Select(x=>Material(x.i,x.need))));
            }
            else
            {
                var sources=item.SoldBy.Select(x=>repo.ResolveLink(new(NpcId:x.NpcId))?.Title)
                    .Concat(item.DroppedBy.Where(d=>d.Rate>0).Select(d=>repo.ResolveLink(new(NpcId:d.NpcId))?.Title))
                    .Concat(item.OpenedFrom.Select(d=>Item(d.ContainerItemId))).OfType<string>().Distinct().Take(3).ToArray();
                if(sources.Length>0)lines.Add(WikiUi.T("来源 · ","Sources · ")+string.Join(", ",sources));
                if(item.UsedIn.Count!=0)lines.Add(WikiUi.T("用于 · ","Used in · ")+
                    string.Join(", ",item.UsedIn.Select(r=>r.ResultId).Distinct().Take(3).Select(Item)));
            }
        }
        if(lines.Count==0 && rt!=null)lines.Add(ModDossier.Facts(e,repo,stock));
        List<WikiSection> sections=[];
        if(rt==null)
        {
            var related=Related(e,repo);
            if(related.Count>0)sections.Add(new("local-links",WikiUi.T("相关词条","Related entries"),[new ParagraphBlock(related)]));
        }
        // Never replace prose with a blank panel or suppress an unlocalized guide with no alternative.
        if(lines.Count==0 && (sections.Count==0 || Han(e.Title)))return null;
        return e with { Summary=string.Join("\n",lines), Sections=sections };
    }

    private static List<WikiInline> Related(WikiEntry e,IWikiRepository repo)
    {
        List<WikiInline> result=[];
        var visited=new HashSet<string>{e.Id};
        static IEnumerable<WikiInline> Content(WikiBlock block)=>block switch
        {
            ParagraphBlock paragraph=>paragraph.Inlines,
            ListBlock list=>list.Items.SelectMany(i=>i),
            InfoboxBlock info=>info.Rows.SelectMany(r=>r.Value),
            TableBlock table=>table.Rows.SelectMany(r=>r).SelectMany(c=>c),
            CalloutBlock box=>box.Body.SelectMany(Content),
            _=>[]
        };
        foreach(var link in e.Sections.Where(s=>s.Id!="wiki-source").SelectMany(s=>s.Blocks).SelectMany(Content).OfType<LinkInline>())
        {
            if(repo.ResolveLink(link.Target) is not {} target || Han(target.Title)||!visited.Add(target.Id))continue;
            if(result.Count>0)result.Add(new TextInline("     "));
            result.Add(new LinkInline(target.Title,new(EntryId:target.Id),target.PrimaryIcon));
            if(visited.Count>12)return result;
        }
        return result;
    }
}
