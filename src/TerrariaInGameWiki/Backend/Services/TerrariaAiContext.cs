using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static class TerrariaAiContext
{
    private static AiSummonStatus[] Summons(Player player,WikiFacade wiki,Item[] carried)
    {
        var result=new List<AiSummonStatus>();
        foreach(var group in carried.GroupBy(i=>i.type))
        {
            var item=group.First();var (bossId,night,mechanical)=item.type switch{
                Terraria.ID.ItemID.SuspiciousLookingEye=>(Terraria.ID.NPCID.EyeofCthulhu,true,false),
                Terraria.ID.ItemID.SlimeCrown=>(Terraria.ID.NPCID.KingSlime,false,false),
                Terraria.ID.ItemID.MechanicalWorm=>(Terraria.ID.NPCID.TheDestroyer,true,true),
                Terraria.ID.ItemID.MechanicalSkull=>(Terraria.ID.NPCID.SkeletronPrime,true,true),
                Terraria.ID.ItemID.MechanicalEye=>(Terraria.ID.NPCID.Retinazer,true,true),
                _=>(0,false,false)};
            if(bossId==0)continue;
            string boss=item.type==Terraria.ID.ItemID.MechanicalEye?"双子魔眼":wiki.Repository.ResolveLink(new(NpcId:bossId))?.Title??Lang.GetNPCNameValue(bossId);
            string name=wiki.Repository.ResolveLink(new(ItemId:item.type))?.Title??item.Name;
            string period=Main.IsItDay()?"白天":"夜晚";
            string current=mechanical && item.Variant==Terraria.GameContent.Items.ItemVariants.DisabledBossSummonVariant?
                $"这个世界不能用{name}单独召唤{boss}。":!player.SummonItemCheck(item)?
                $"{boss}已在场，当前不能重复召唤。":night && Main.IsItDay()?
                $"现在是白天，{name}要等夜晚才能召唤{boss}；白天使用不会消耗它。":
                $"现在是{period}，按原版召唤条件，可以用{name}召唤{boss}。";
            if(!player.inventory.Take(58).Any(i=>i.type==item.type && !i.IsAir))current="召唤物在扩展背包中，先取到物品栏。"+current;
            result.Add(new(name,boss,(night?"仅夜晚":"昼夜均可")+"；同类 Boss 在场时不可重复召唤；打过后仍可用召唤物再战。",current){Dodge=bossId switch{Terraria.ID.NPCID.EyeofCthulhu=>AiDodgePattern.EyeCharge,Terraria.ID.NPCID.KingSlime=>AiDodgePattern.SlimeTeleport,_=>AiDodgePattern.None},BackpackCount=group.Sum(i=>(long)i.stack)});
        }
        return result.ToArray();
    }
    internal static AiContextSnapshot Capture(string? worldKey,WikiFacade wiki)
    {
        var progress=wiki.Progression.CaptureCurrentProgress();
        if(string.IsNullOrWhiteSpace(worldKey) || !progress.IsWorldLoaded) return new(){SummaryLine="请先进入世界。"};
        var player=Main.LocalPlayer;
        using var currentPlayer=new Main.CurrentPlayerOverride(player);
        var stage=StageCatalog.Stages[progress.CurrentStage].Heading;
        var difficulty=Main.GameMode switch {1=>"专家",2=>"大师",3=>"旅行",_=>"经典"};
        var evil=WorldGen.crimson?"猩红":"腐化";
        var carried=UniversalModStorageScanner.CapturePersonal(player).Stacks.Select(s=>s.Item).ToArray();
        var weapons=carried.Where(i=>RuntimeDataProvider.Classify(i)==WikiItemCategory.Weapon)
            .DistinctBy(i=>i.type).OrderByDescending(i=>player.GetWeaponDamage(i)).Take(6).ToArray();
        var roles=new (DamageClass Damage,string Label)[] {(DamageClass.Melee,"近战"),(DamageClass.Ranged,"远程"),
            (DamageClass.Magic,"魔法"),(DamageClass.Summon,"召唤")};
        bool holdingWeapon=!player.HeldItem.IsAir && RuntimeDataProvider.Classify(player.HeldItem)==WikiItemCategory.Weapon;
        var ranked=roles.Select(r=>(r.Label,Score:(player.GetTotalDamage(r.Damage).ApplyTo(10f)-10f)
            + (holdingWeapon && player.HeldItem.CountsAsClass(r.Damage)?3:0)
            + weapons.Count(w=>w.CountsAsClass(r.Damage)))).OrderByDescending(r=>r.Score).ToArray();
        string role=ranked[0].Score>ranked[1].Score+0.01f?ranked[0].Label:"混合";
        var board=wiki.ChatBoard();
        var accessories=Enumerable.Range(3,7).Where(player.IsItemSlotUnlockedAndUsable).Select(i=>player.armor[i])
            .Concat(ModContent.GetContent<ModAccessorySlot>().Where(slot=>slot.IsEnabled()).Select(slot=>slot.FunctionalItem));
        var housed=new HashSet<string>();
        foreach(var n in Main.ActiveNPCs)
            if(TerrariaWorkshopHome.HasAssignedHome(n))housed.Add(wiki.Repository.ResolveLink(new(NpcId:n.type))?.Title??n.TypeName);
        string ItemName(Item i)=>wiki.Repository.ResolveLink(new(ItemId:i.type))?.Title??i.Name;
        return new()
        {
            IncludeModSearch=ModContent.GetInstance<WikiClientConfig>().ShowModContent,
            WorldKey=worldKey,Stage=AiPromptCatalog.StageFor(progress),DefeatedMoonLord=progress.Defeated(398),StageHeading=stage,DifficultyLabel=difficulty,EvilBiome=evil,IsHardmode=progress.Hardmode,
            InferredClass=role,MaxLife=player.statLifeMax2,MaxMana=player.statManaMax2,
            DefeatedBosses=progress.DefeatedBosses.Where(p=>p.Value).Select(p=>wiki.Repository.ResolveLink(new(NpcId:p.Key))?.Title
                ?? Terraria.Lang.GetNPCNameValue(p.Key)).ToArray(),
            HousedNpcs=housed.ToArray(),WorldPeriod=Main.IsItDay()?"白天":"夜晚",CarriedSummons=Summons(player,wiki,carried),
            HeldItem=player.HeldItem.IsAir?"":ItemName(player.HeldItem),
            EquippedArmor=player.armor.Take(3).Where(i=>!i.IsAir).Select(ItemName).ToArray(),
            EquippedAccessories=accessories.Where(i=>!i.IsAir).Select(ItemName).ToArray(),
            TopWeapons=weapons.Select(ItemName).ToArray(),
            ActiveTodoTitles=wiki.ChatTodos(),
            CurrentBoardName=board.Name,CurrentBoardNodes=board.Titles,
            InstalledMods=ModLoader.Mods.Select(m=>m.Name).Where(s=>s!="Terraria" && s!="ModLoader").Order().ToArray(),
            SummaryLine=$"{stage} · {evil} · {difficulty} · 倾向{role}"
        };
    }
}
