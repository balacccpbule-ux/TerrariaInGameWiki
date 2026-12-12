namespace TerrariaInGameWiki;

public sealed class ProgressionAdvisor : IProgressionAdvisor
{
    private static readonly string[] RoleLabels=["近战","远程","魔法","召唤","混合"];
    private readonly IWikiRepository repo;
    private readonly Func<WorldProgressSnapshot> capture;
    private readonly Pinyin pinyin;
    private readonly Dictionary<ProgressionStageId,List<WikiEntry>> equipment=[];
    private readonly Dictionary<ProgressionStageId,IReadOnlyDictionary<PlayerClassRole,IReadOnlyList<WikiBlock>>> tables = [];
    // Standalone callers with the original constructor may use the unpacked data bundle.
    // The in-game facade passes its already-loaded mod asset directly.
    private static readonly Lazy<Pinyin> StandalonePinyin=new(()=>
    {
        foreach(var relative in new[]{"Assets/WikiData/pinyin.tsv","Data/pinyin.tsv"})
        {
            var path=Path.Combine(AppContext.BaseDirectory,relative);
            if(!File.Exists(path)) continue;
            using var reader=File.OpenText(path);
            return new Pinyin(reader);
        }
        return new Pinyin(TextReader.Null);
    });

    public ProgressionAdvisor(IWikiRepository repository,Func<WorldProgressSnapshot> capture)
        : this(repository,capture,StandalonePinyin.Value) { }
    public ProgressionAdvisor(IWikiRepository repository,Func<WorldProgressSnapshot> capture,Pinyin pinyin)
    {
        repo=repository;
        this.capture=capture;
        this.pinyin=pinyin;
        var guide=repo.GetById("wiki:指南:职业设置");
        foreach(var stage in Enum.GetValues<ProgressionStageId>())
        {
            var section=guide?.Sections.FirstOrDefault(s=>s.Heading==StageCatalog.Stages[stage].Heading);
            var roles=new Dictionary<PlayerClassRole,IReadOnlyList<WikiBlock>>();
            foreach(var role in Enum.GetValues<PlayerClassRole>())
            {
                var label=RoleLabels[(int)role];
                roles[role]=section?.Blocks.OfType<TableBlock>()
                    .Where(t=>t.Headers.FirstOrDefault()?.Split('·')[0].Trim()==label).Cast<WikiBlock>().ToArray() ?? [];
            }
            tables[stage]=roles;
            var byRole=Enum.GetValues<PlayerClassRole>().Select(role=>roles[role].OfType<TableBlock>()
                .SelectMany(t=>t.Rows).SelectMany(row=>row.Skip(1)).SelectMany(cell=>cell).OfType<LinkInline>()
                .Select(link=>repo.ResolveLink(link.Target)).OfType<WikiEntry>()
                .Where(e=>e.Kind==WikiEntryKind.Item && e.PrimaryIcon is {Kind:WikiIconKind.Item,ResolvedId:>0})
                .DistinctBy(e=>e.Id).ToList()).ToArray();
            var seen=new HashSet<string>();
            var ordered=new List<WikiEntry>();
            int longest=byRole.Max(list=>list.Count);
            for(int i=0;i<longest;i++)
                foreach(var list in byRole)
                    if(i<list.Count && seen.Add(list[i].Id)) ordered.Add(list[i]);
            equipment[stage]=ordered;
        }
    }

    public static ProgressionStageId DetermineStage(bool hardmode,IReadOnlyDictionary<int,bool> defeated,bool evilMilestone=false)
    {
        bool Down(int id)=>defeated.GetValueOrDefault(id);
        if(!hardmode)
        {
            if(Down(35)) return ProgressionStageId.PreWallOfFlesh;
            return evilMilestone || Down(13) || Down(266) ? ProgressionStageId.PreSkeletron : ProgressionStageId.PreBoss;
        }
        if(Down(398)) return ProgressionStageId.Endgame;
        if(!Down(125) || !Down(134) || !Down(127)) return ProgressionStageId.PreMechBosses;
        if(!Down(262)) return ProgressionStageId.PrePlantera;
        if(!Down(245)) return ProgressionStageId.PreGolem;
        return Down(439) ? ProgressionStageId.PreMoonLord : ProgressionStageId.PreCultist;
    }

    public WorldProgressSnapshot CaptureCurrentProgress()=>capture();
    public IReadOnlyList<SearchHit> GetCurrentStageRecommendations(int limit=24,WorldProgressSnapshot? progress=null)
    {
        if(limit<=0) return [];
        progress??=capture();
        var stage=GetStageRecommendation(progress.CurrentStage,progress);
        var goals=stage.KeyGoals
            .Where(g=>g.TargetLink is not null).Select(g=>repo.ResolveLink(g.TargetLink!)).OfType<WikiEntry>();
        return goals.Concat(equipment[stage.Stage]).DistinctBy(e=>e.Id).Take(limit)
            .Select(e=>new SearchHit(e.Id,e.Title,e.EnglishTitle,e.Kind,e.SourceMod,e.PrimaryIcon,100,"当前时期推荐·"+stage.Heading)
                {InitialLetter=pinyin.InitialLetter(e.Title)}).ToArray();
    }
    public StageRecommendation GetStageRecommendation(ProgressionStageId stage,WorldProgressSnapshot? progress=null)
    {
        if(!Enum.IsDefined(stage)) throw new ArgumentOutOfRangeException(nameof(stage));
        progress??=capture();
        var definition=StageCatalog.Stages[stage];
        var goals=new List<StageGoalItem>();
        void AddBosses(int[] ids, StageGoalKind kind)
        {
            var ordered = ids.OrderBy(progress.Defeated);
            if (stage == ProgressionStageId.PreBoss && kind == StageGoalKind.Progression && progress.NativeEvilBossId is int nativeBoss)
                ordered = ordered.ThenBy(id => id != nativeBoss);
            foreach (int id in ordered)
            {
                var link = new WikiLinkTarget(NpcId: id);
                var boss = repo.ResolveLink(link);
                string description = (stage, id) switch
                {
                    (ProgressionStageId.PreBoss, 13) => "腐化路线。在腐化之地挑战世界吞噬怪，两种邪恶 Boss 任选其一。",
                    (ProgressionStageId.PreBoss, 266) => "猩红路线。在猩红之地挑战克苏鲁之脑，两种邪恶 Boss 任选其一。",
                    (ProgressionStageId.PreMechBosses, 125) => "双子魔眼是一场挑战。两只眼球都击败后才会记入机械三王进度。",
                    (ProgressionStageId.Endgame, _) => "可重复挑战以补齐职业掉落。",
                    _ when kind == StageGoalKind.OptionalChallenge => "可选挑战。打开词条查看召唤条件与专属掉落。",
                    _ => "打开词条查看召唤条件、战斗阶段与掉落。"
                };
                goals.Add(new(boss?.Title ?? $"NPC {id}", description, link, boss?.PrimaryIcon ?? new(WikiIconKind.Npc, id),
                    id, progress.Defeated(id)) { Kind = kind });
            }
        }
        AddBosses(definition.Milestones, StageGoalKind.Progression);
        AddBosses(definition.OptionalBosses, StageGoalKind.OptionalChallenge);
        var preparation = new WikiLinkTarget(ItemId: definition.PreparationItem);
        if (repo.ResolveLink(preparation) is { } item)
            goals.Add(new(item.Title, definition.PreparationAdvice, preparation, item.PrimaryIcon) { Kind = StageGoalKind.Preparation });
        var guides=new[]{new WikiLinkTarget(EntryId:"wiki:指南:职业设置",Title:"指南:职业设置"),new WikiLinkTarget(Title:definition.Guide)};
        goals.Add(new(definition.Guide,"阅读本阶段的相关资料，按需要加入待办。",guides[1],repo.ResolveLink(guides[1])?.PrimaryIcon));
        return new(stage,definition.Heading,definition.Summary,goals,tables[stage],guides);
    }
    public IReadOnlyList<StageRecommendation> GetAllStages(WorldProgressSnapshot? progress=null)
    {
        var snapshot=progress??capture();
        return Enum.GetValues<ProgressionStageId>().Select(s=>GetStageRecommendation(s,snapshot)).ToArray();
    }
}
