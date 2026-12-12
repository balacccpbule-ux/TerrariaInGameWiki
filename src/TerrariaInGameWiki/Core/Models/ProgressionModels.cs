namespace TerrariaInGameWiki;

public enum ProgressionStageId { PreBoss, PreSkeletron, PreWallOfFlesh, PreMechBosses, PrePlantera, PreGolem, PreCultist, PreMoonLord, Endgame }
public enum PlayerClassRole { Melee, Ranged, Magic, Summoner, Mixed }
public enum StageGoalKind { Progression, OptionalChallenge, Preparation, Guide }

public sealed record WorldProgressSnapshot(ProgressionStageId CurrentStage, bool Hardmode,
    IReadOnlyDictionary<int,bool> DefeatedBosses, bool IsWorldLoaded)
{
    public bool EvilBossMilestone { get; init; }
    public int? NativeEvilBossId { get; init; }
    public bool Defeated(int npcId) => IsWorldLoaded && DefeatedBosses.GetValueOrDefault(npcId);
}
public sealed record StageGoalItem(string Title, string Description, WikiLinkTarget? TargetLink,
    WikiIconRef? Icon, int? BossNpcId = null, bool IsCompleted = false)
{
    public StageGoalKind Kind { get; init; } = BossNpcId.HasValue ? StageGoalKind.Progression : StageGoalKind.Guide;
}
public sealed record StageRecommendation(ProgressionStageId Stage, string Heading, string Summary,
    IReadOnlyList<StageGoalItem> KeyGoals, IReadOnlyDictionary<PlayerClassRole,IReadOnlyList<WikiBlock>> ClassTables,
    IReadOnlyList<WikiLinkTarget> RelatedGuides);

internal sealed class StageSelection
{
    private Guid? world;
    private ProgressionStageId? preview;

    internal void Preview(ProgressionStageId stage) => preview = stage;

    internal ProgressionStageId Resolve(Guid? currentWorld, ProgressionStageId current, bool followCurrent = false)
    {
        if (world != currentWorld || followCurrent)
            preview = null;
        world = currentWorld;
        return preview ?? current;
    }
}
