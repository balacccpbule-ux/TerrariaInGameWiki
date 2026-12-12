using Xunit;

namespace TerrariaInGameWiki.Tests;

public class AdvisorTests
{
    public static IEnumerable<object[]> Boundaries() => new object[][] {
        [false,Array.Empty<int>(),ProgressionStageId.PreBoss],
        [false,new[]{4},ProgressionStageId.PreBoss],
        [false,new[]{13},ProgressionStageId.PreSkeletron],
        [false,new[]{266},ProgressionStageId.PreSkeletron],
        [false,new[]{35},ProgressionStageId.PreWallOfFlesh],
        [true,Array.Empty<int>(),ProgressionStageId.PreMechBosses],
        [true,new[]{125,134},ProgressionStageId.PreMechBosses],
        [true,new[]{125,127},ProgressionStageId.PreMechBosses],
        [true,new[]{134,127},ProgressionStageId.PreMechBosses],
        [true,new[]{125,134,127},ProgressionStageId.PrePlantera],
        [true,new[]{125,134,127,262},ProgressionStageId.PreGolem],
        [true,new[]{125,134,127,262,245},ProgressionStageId.PreCultist],
        [true,new[]{125,134,127,262,245,439},ProgressionStageId.PreMoonLord],
        [true,new[]{398},ProgressionStageId.Endgame]
    };
    [Theory,MemberData(nameof(Boundaries))]
    public void FollowsWorldMilestones(bool hardmode,int[] down,ProgressionStageId expected) =>
        Assert.Equal(expected,ProgressionAdvisor.DetermineStage(hardmode,down.ToDictionary(n=>n,_=>true)));

    [Fact]
    public void SharedEvilMilestoneDoesNotFalselyMarkBothBossesDefeated()
    {
        var down=new Dictionary<int,bool>();
        Assert.Equal(ProgressionStageId.PreSkeletron,ProgressionAdvisor.DetermineStage(false,down,true));
        var snap=new WorldProgressSnapshot(ProgressionStageId.PreSkeletron,false,down,true){ EvilBossMilestone=true };
        Assert.False(snap.Defeated(266));
        Assert.False(snap.Defeated(13));
    }

    [Fact]
    public void UsesAllFortyFiveShippedTablesAndResolvableGoals()
    {
        using var stream=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Data","zh_vanilla_full.json.gz"));
        var repo=new WikiRepository(WikiBundles.Read(stream,true).Entries);
        var snap=new WorldProgressSnapshot(ProgressionStageId.PreMechBosses,true,new Dictionary<int,bool>{[125]=true},true);
        var advisor=new ProgressionAdvisor(repo,()=>snap);
        var recommendations=advisor.GetAllStages();
        Assert.Equal(9,recommendations.Count);
        var guide=repo.GetById("wiki:指南:职业设置")!;
        foreach(var rec in recommendations)
        {
            var original=guide.Sections.Single(s=>s.Heading==rec.Heading);
            Assert.Equal(5,rec.ClassTables.Count);
            foreach(var role in Enum.GetValues<PlayerClassRole>())
            {
                var table=Assert.IsType<TableBlock>(Assert.Single(rec.ClassTables[role]));
                Assert.Contains(table,original.Blocks);
                Assert.Contains(table.Rows.SelectMany(r=>r).SelectMany(c=>c),n=>n is LinkInline);
            }
            Assert.All(rec.RelatedGuides,target=>{
                Assert.NotNull(repo.ResolveLink(target));
                Assert.False(string.IsNullOrWhiteSpace(target.Title));
                Assert.DoesNotContain("wiki:",target.Title,StringComparison.OrdinalIgnoreCase);
            });
            Assert.All(rec.KeyGoals,goal=>Assert.NotNull(repo.ResolveLink(goal.TargetLink!)));
        }
        var mech=advisor.GetStageRecommendation(ProgressionStageId.PreMechBosses);
        Assert.True(mech.KeyGoals.Single(g=>g.BossNpcId==125).IsCompleted);
        Assert.False(mech.KeyGoals.Single(g=>g.BossNpcId==134).IsCompleted);
    }
}
