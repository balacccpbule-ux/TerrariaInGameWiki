using Terraria;
using Terraria.ID;

namespace TerrariaInGameWiki;

internal static class TerrariaProgress
{
    public static WorldProgressSnapshot Capture()
    {
        if(Main.dedServ || Main.gameMenu || Main.ActiveWorldFileData is null)
            return new(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>(),false);
        bool Killed(int id)=>ContentSamples.NpcBestiaryCreditIdsByNpcNetIds.TryGetValue(id,out var credit)
            && Main.BestiaryTracker?.Kills.GetKillCount(credit)>0;
        // Both evil bosses share downedBoss2. Preserve the shared milestone independently.
        var bosses=new Dictionary<int,bool> {
            [50]=NPC.downedSlimeKing,[4]=NPC.downedBoss1,[13]=NPC.downedBoss2 && Killed(13),
            [266]=NPC.downedBoss2 && Killed(266),[222]=NPC.downedQueenBee,[35]=NPC.downedBoss3,
            [668]=NPC.downedDeerclops,[113]=Main.hardMode,[657]=NPC.downedQueenSlime,
            [125]=NPC.downedMechBoss2,[134]=NPC.downedMechBoss1,[127]=NPC.downedMechBoss3,
            [262]=NPC.downedPlantBoss,[245]=NPC.downedGolemBoss,[370]=NPC.downedFishron,
            [636]=NPC.downedEmpressOfLight,[439]=NPC.downedAncientCultist,[398]=NPC.downedMoonlord
        };
        return new(ProgressionAdvisor.DetermineStage(Main.hardMode,bosses,NPC.downedBoss2),Main.hardMode,bosses,true)
        {
            EvilBossMilestone = NPC.downedBoss2,
            NativeEvilBossId = Main.drunkWorld || Main.zenithWorld ? null :
                WorldGen.crimson ? NPCID.BrainofCthulhu : NPCID.EaterofWorldsHead
        };
    }
}
