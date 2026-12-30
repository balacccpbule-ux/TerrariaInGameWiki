namespace TerrariaInGameWiki;

internal sealed partial class AgentWorkspace
{
    private object Reference(WikiEntry? entry)=>entry==null?new {unavailable=true}:guard.Blocks(entry)?new {hidden=AgentSpoilers.Hidden}:
        new {entry_id=entry.Id,title=entry.Title,kind=entry.Kind.ToString(),mod=guard.Safe(entry.SourceMod),
            original=entry.Names is {} names?guard.Safe(names.Original):null,translation_source=entry.Names?.Origin,
            source=entry.Source.Origin.ToString()};
    private WikiEntry? Item(int id)=>host.Repo.ResolveLink(new(ItemId:id));
    private WikiEntry? Npc(int id)=>host.Repo.ResolveLink(new(NpcId:id));
    private object Recipe(WikiRecipe r)
    {
        if(!VisibleRecipe(r))return new{hidden=AgentSpoilers.Hidden};
        return new {
        result=Reference(Item(r.ResultId)),quantity=r.Stack,recipe_key=RecipeRoute.Key(r),recipe_owner=r.Owner,
        ingredients=r.Ingredients.Select(i=>new{entry=Reference(Item(i.ItemId)),quantity=i.Stack,
            alternatives=i.Alternatives.Take(24).Select(id=>Reference(Item(id))).ToArray(),alternative_count=i.Alternatives.Count}).ToArray(),
        stations=r.Stations.Select(id=>guard.Blocks(host.Repo.ResolveLink(new(TileId:id)))?AgentSpoilers.Hidden:guard.Safe(host.StationName(id))).ToArray(),
        conditions=r.Conditions.Select(c=>guard.Safe(c)).ToArray()};
    }
    private object Drop(WikiDrop d)=>guard.Blocks(Npc(d.NpcId)) || guard.Blocks(Item(d.ItemId)) || d.Conditions.Any(guard.Mentions)?(object)new{hidden=AgentSpoilers.Hidden}:new{npc=Reference(Npc(d.NpcId)),item=Reference(Item(d.ItemId)),min=d.Min,max=d.Max,
        rate=d.Rate,conditions=d.Conditions.Select(c=>guard.Safe(c)).ToArray()};

    private object Detail(ToolArgs a)
    {
        var e=Require(a.Id("entry"));string section=a.Text("section")??"all";
        if(section is not ("all" or "recipes" or "used_in" or "drops" or "shimmer"))throw new ArgumentException();
        string summary=e.Summary;
        if(string.IsNullOrWhiteSpace(summary) && !guard.Gated)
            summary=e.Sections.Where(s=>s.Id!="wiki-source").SelectMany(s=>s.Blocks).OfType<ParagraphBlock>().Select(p=>
                string.Concat(p.Inlines.Select(x=>x switch {TextInline t=>t.Text,LinkInline l=>l.DisplayText,_=>""}))).FirstOrDefault(s=>s.Length>0)??"";
        var output=new Dictionary<string,object?>{["entry"]=Reference(e),
            ["summary"]=guard.Gated && e.Kind==WikiEntryKind.Guide?AgentSpoilers.Hidden:guard.Safe(summary,640)};
        var sectionNotes=ExtractSafeNotes(e,480);
        if(sectionNotes.Length>0) output["wiki_notes"]=sectionNotes;
        if(e.RuntimeData?.Item is {} i)
        {
            var raw=e.Names?.RawTips??i.Tooltip.ToArray();
            output["game_tooltip"]=raw.Take(24).Select(s=>guard.Safe(s,384)).ToArray();
            if(!i.Tooltip.SequenceEqual(raw))
                output["translation_for_reference"]=i.Tooltip.Take(24).Select(s=>guard.Safe(s,384)).ToArray();
            output["stats"]=new{i.Damage,damage_type=guard.Safe(i.DamageType),i.Crit,i.UseTime,i.Knockback,i.Defense,i.Rarity,i.Value};
            if(section is "all" or "recipes")output["crafted_from"]=a.Page(i.CraftedFrom.Select(Recipe));
            if(section is "all" or "used_in")output["used_in"]=a.Page(i.UsedIn.Select(Recipe));
            if(section is "all" or "drops")
            {
                output["dropped_by"]=a.Page(i.DroppedBy.Select(Drop));
                if(i.SoldBy.Count>0)
                    output["sold_by"]=i.SoldBy.Take(12).Select(o=>new{npc=Reference(Npc(o.NpcId)),price_copper=o.Price,conditions=o.Conditions.Select(c=>guard.Safe(c)).ToArray()}).ToArray();
                if(i.OpenedFrom.Count>0)
                    output["opened_from"]=i.OpenedFrom.Take(12).Select(d=>new{container=Reference(Item(d.ContainerItemId)),min=d.Min,max=d.Max,rate=d.Rate,conditions=d.Conditions.Select(c=>guard.Safe(c)).ToArray()}).ToArray();
                if(i.ContainsLoot.Count>0)
                    output["contains_loot"]=i.ContainsLoot.Take(12).Select(d=>new{item=Reference(Item(d.ItemId)),min=d.Min,max=d.Max,rate=d.Rate,conditions=d.Conditions.Select(c=>guard.Safe(c)).ToArray()}).ToArray();
            }
            if(section is "all" or "shimmer"){output["shimmer_from"]=a.Page(i.ShimmerFrom.Select(id=>Reference(Item(id))));
                output["shimmer_to"]=i.ShimmerTo is {} target?Reference(Item(target)):null;}
        }
        if(e.RuntimeData?.Npc is {} n)
        {
            output["stats"]=new{n.LifeMax,n.Defense,n.Damage,n.Boss,n.TownNpc};
            if(section is "all" or "drops")output["drops"]=a.Page(n.Drops.Select(Drop));
            if(n.Sells.Count>0)
                output["sells"]=a.Page(n.Sells.Select(o=>new{item=Reference(Item(o.ItemId)),price_copper=o.Price,conditions=o.Conditions.Select(c=>guard.Safe(c)).ToArray()}));
        }
        if(e.RuntimeData?.Tile is {} tile)output["placed_by"]=a.Page(tile.PlacedBy.Select(id=>Reference(Item(id))));
        if(e.RuntimeData?.Buff is {} buff)output["effect"]=guard.Safe(buff.Description);
        return output;
    }

    private string ExtractSafeNotes(WikiEntry e,int maxChars)
    {
        if(e.Kind==WikiEntryKind.Guide && guard.Gated)return "";
        var lines=new List<string>();
        int total=0;
        static string Flatten(IReadOnlyList<WikiInline> inlines)=>
            string.Concat(inlines.Select(x=>x switch{TextInline t=>t.Text,LinkInline l=>l.DisplayText,BadgeInline b=>b.Label,_=>""}));
        foreach(var sec in e.Sections)
        {
            if(sec.Id is "wiki-source" or "intro")continue;
            foreach(var block in sec.Blocks)
            {
                if(block is ParagraphBlock p)
                {
                    string t=Flatten(p.Inlines).Trim();
                    if(t.Length==0 || guard.Mentions(t))continue;
                    lines.Add(t);total+=t.Length;
                }
                else if(block is ListBlock lb)
                {
                    foreach(var li in lb.Items)
                    {
                        string t=Flatten(li).Trim();
                        if(t.Length==0 || guard.Mentions(t))continue;
                        lines.Add(t);total+=t.Length;
                        if(total>=maxChars)break;
                    }
                }
                if(total>=maxChars)break;
            }
            if(total>=maxChars)break;
        }
        string joined=string.Join("；",lines);
        return joined.Length>maxChars?joined[..maxChars]+"…":joined;
    }
    private object ReadTool(string name,ToolArgs a)
    {
        switch(name)
        {
            case "list_installed_mods":{
                var installed=context.InstalledMods.Append("Terraria").Where(n=>!guard.Mentions(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var visible=host.Repo.GetAllSummaries().Where(e=>installed.Contains(e.SourceMod) && !guard.Blocks(e))
                    .ToLookup(e=>e.SourceMod,StringComparer.OrdinalIgnoreCase);
                var mods=installed.OrderByDescending(n=>n.Equals("Terraria",StringComparison.OrdinalIgnoreCase))
                    .ThenBy(n=>n,StringComparer.OrdinalIgnoreCase).Select(n=>new {mod=n,entry_count=visible[n].Count(),
                        recipe_item_count=visible[n].Count(e=>e.RuntimeData?.Item?.CraftedFrom.Count>0)}).ToArray();
                return new{mods};}
            case "search_recipes":{
                string rawQuery=a.Text("query")??"";
                if(guard.Mentions(rawQuery))return new{hidden=AgentSpoilers.Hidden};
                string? modFilter=a.Text("mod");
                string Clean(string s)=>host.RecipeSearchTerm(s);
                string cleanQ=Pinyin.Key(rawQuery);
                string[] parts=rawQuery.Split([' ','　','(','（',')','）','/','、','+','·'],StringSplitOptions.RemoveEmptyEntries)
                    .Select(Pinyin.Key).Where(p=>p.Length>0).Distinct().ToArray();

                var matched=new List<(int Score,WikiEntry Entry,WikiRecipe Recipe)>();
                foreach(var entry in host.Repo.GetAllSummaries())
                {
                    if(modFilter is not null && !string.Equals(entry.SourceMod,modFilter,StringComparison.OrdinalIgnoreCase))continue;
                    if(entry.RuntimeData?.Item is not {CraftedFrom.Count:>0} item || guard.Blocks(entry))continue;

                    string titleClean=Clean(entry.Title);
                    string engClean=Clean(entry.EnglishTitle);
                    int score=0;
                    if(cleanQ.Length==0) score=10;
                    else if(titleClean==cleanQ || engClean==cleanQ) score=100;
                    else if(titleClean.Contains(cleanQ) || engClean.Contains(cleanQ) || entry.Aliases.Any(al=>Clean(al).Contains(cleanQ))) score=80;
                    else if(parts.Length>0 && parts.All(p=>titleClean.Contains(p) || engClean.Contains(p))) score=70;
                    else if(parts.Length>0 && parts.Any(p=>p.Length>=2 && (titleClean.Contains(p) || engClean.Contains(p)))) score=45;

                    foreach(var r in item.CraftedFrom)
                    {
                        int rScore=score;
                        if(rScore==0 && cleanQ.Length>0)
                        {
                            bool MatchesMaterial(int id)=>Item(id) is {} ie && (Clean(ie.Title).Contains(cleanQ) ||
                                Clean(ie.EnglishTitle).Contains(cleanQ) || parts.Any(p=>p.Length>=2 && Clean(ie.Title).Contains(p)));
                            bool ingHit=r.Ingredients.Any(ing=>MatchesMaterial(ing.ItemId) || ing.Alternatives.Any(MatchesMaterial));
                            bool stHit=r.Stations.Any(st=>Clean(host.StationName(st)).Contains(cleanQ));
                            if(ingHit) rScore=35;
                            else if(stHit) rScore=30;
                        }
                        if(rScore>0 && VisibleRecipe(r)) matched.Add((rScore,entry,r));
                    }
                }
                var ordered=matched.OrderByDescending(x=>x.Score).ThenBy(x=>x.Entry.Title.Length).Select(x=>Recipe(x.Recipe));
                return a.Page(ordered);}
            case "search_knowledge":return LibraryQuery(a);
            case "get_entry_details":return Detail(a);
            case "search_wiki":{
                var query=a.Text("query")??"";if(guard.Mentions(query))return new {hidden=AgentSpoilers.Hidden};
                WikiEntryKind? kind=a.Text("kind") is {} k?Enum.Parse<WikiEntryKind>(k,true):null;
                var found=a.Text("category") is {} cat
                    ?host.Search is WikiSearchEngine index?index.BrowseSnapshot(query,Enum.Parse<WikiBrowseCategory>(cat,true),a.Text("mod"),int.MaxValue,context.IncludeModSearch):host.Search.Browse(query,Enum.Parse<WikiBrowseCategory>(cat,true),a.Text("mod"),int.MaxValue)
                    :host.Search.Search(query,kind,a.Text("mod"),int.MaxValue);
                var hits=found.Where(h=>kind==null || h.Kind==kind).Select(h=>host.Repo.GetById(h.EntryId)).OfType<WikiEntry>().Where(e=>!guard.Blocks(e));
                return a.Page(hits.Select(Reference));}
            case "get_backpack_contents":return BackpackForModel();
            case "get_workstation_storage":return WorkshopReport(a);
            case "check_inventory_items":
                var budget=new ExchangeBudget(Workshop.Table);
                return new {coverage=Workshop.Coverage,magic_hearts_read=Workshop.MagicHearts,
                    items=a.Array("items",true).Select(j=>MaterialTotals(new ToolArgs(j),budget)).ToArray()};
            case "get_world_context":return new {world=guard.Context(context),recommendations=host.Todos.Recommendations()
                .Select(r=>host.Repo.GetById(r.EntryId)).OfType<WikiEntry>().Where(e=>!guard.Blocks(e)).Select(Reference).ToArray()};
            case "get_planner_state":{
                var b=PlannerReference.Visible(Board(a),host.Repo,guard);
                string section=a.Text("section")??"all";
                if(section is not ("all" or "nodes" or "edges" or "texts" or "strokes"))
                    throw new ArgumentException("section: all/nodes/edges/texts/strokes");
                bool Include(string value)=>section=="all" || section==value;
                return new{boards=a.Page(P.BoardHeaders.Where(x=>!guard.Mentions(x.Name)).Select(x=>new{x.Id,x.Name})),
                    board_id=b.Id,b.Name,b.Zoom,b.ViewOffsetX,b.ViewOffsetY,active_board_id=guard.Mentions(P.CurrentBoard.Name)?null:P.ActiveBoardId,
                    nodes=Include("nodes")?a.Page(b.Nodes.Select(PlannerReference.Node)):null,
                    edges=Include("edges")?a.Page(b.Edges.Select(PlannerReference.Edge)):null,
                    texts=Include("texts")?a.Page(b.Texts):null,
                    strokes=Include("strokes")?a.Page(PlannerReference.Lines(b)):null};}
            case "get_todo_tree":{
                IEnumerable<object> Rows(){
                    foreach(var t in T.GetTasks()){
                        if(Hidden(t))continue;
                        object Row(TodoGoal goal,int depth,string? parent,string note,TodoProgressState p)=>new {
                            task_id=t.Id,id=goal.Id,parent_id=parent,depth,goal.Title,note=guard.Safe(note),completed=goal.IsCompleted,
                            collapsed=goal.IsCollapsed,pinned=t.PinnedToHud,required=p.RequiredCount,owned=p.OwnedCount,coverage=KnownMaterialCounts.Label(p.Coverage),unconfirmed=p.UnconfirmedLabel};
                        yield return Row(t,0,null,t.Note,T.EvaluateProgress(t));
                        var visible=new HashSet<string>();
                        foreach(var sub in t.SubTasks){
                            if(Hidden(sub) || sub.ParentSubTaskId is {} id&&!visible.Contains(id))continue;
                            visible.Add(sub.Id);yield return Row(sub,sub.Depth,sub.ParentSubTaskId,sub.Note,T.EvaluateSubTaskProgress(sub));}
                    }}
                return a.Page(Rows());}
            case "get_bookmarks_and_exploration":{
                var visible=Trail.Nodes.Where(n=>!guard.Mentions(n.Title)&&!guard.Mentions(n.EntryId)&&!guard.Blocks(host.Repo.GetById(n.EntryId))).ToArray();
                var ids=visible.Select(n=>n.Key).ToHashSet();return new {
                    bookmarks=a.Page(Bookmarks.Select(host.Repo.GetById).OfType<WikiEntry>().Where(e=>!guard.Blocks(e)).Select(Reference)),
                    exploration=a.Page(visible.Select(n=>new{n.Key,n.EntryId,n.Title,parent_key=n.ParentKey!=null&&ids.Contains(n.ParentKey)?n.ParentKey:null,uses_parent=n.IsProduct&&n.ParentKey!=null&&ids.Contains(n.ParentKey),n.X,n.Y,n.Scale}))};}
            default:throw new ArgumentException();
        }
    }
}
