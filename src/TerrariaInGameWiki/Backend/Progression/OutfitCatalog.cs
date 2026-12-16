namespace TerrariaInGameWiki;

// Original stage targets. The first choice is the progression goal, the rest are alternatives.
// Keys are internal names, never numeric IDs from a particular mod load order.
internal static partial class OutfitCatalog
{
    private static readonly string[][] Weapons =
    [
        ["Starfury EnchantedSword","BladeofGrass Starfury","NightsEdge Muramasa","Amarok IceSickle",
         "TrueNightsEdge TrueExcalibur","TerraBlade TrueNightsEdge","InfluxWaver TerraBlade","SolarEruption DayBreak","Zenith Meowmere"],
        ["GoldBow PlatinumBow","MoltenFury Minishark","PhoenixBlaster HellwingBow","DaedalusStormbow OnyxBlaster",
         "Megashark HallowedRepeater","TacticalShotgun Megashark","Xenopopper TacticalShotgun","VortexBeater Phantasm","SDMG Celeb2"],
        ["DiamondStaff RubyStaff","DemonScythe RubyStaff","Flamelash DemonScythe","CrystalSerpent CrystalStorm",
         "RainbowRod MagicalHarp","SpectreStaff InfernoFork","Razorpine SpectreStaff","NebulaBlaze NebulaArcanum","LastPrism LunarFlareBook"],
        ["FlinxStaff BabyBirdStaff","ImpStaff HornetStaff","ImpStaff VampireFrogStaff","SpiderStaff SanguineStaff",
         "OpticStaff SanguineStaff","RavenStaff PygmyStaff","XenoStaff RavenStaff","StardustDragonStaff StardustCellStaff","EmpressBlade StardustDragonStaff"]
    ];
    private static readonly string[][] Backup =
    [
        ["EnchantedBoomerang WoodenBoomerang","ThornChakram EnchantedBoomerang","Sunfury Flamarang","DaoofPow FlyingKnife",
         "Yelets LightDisc","DeathSickle PaladinsHammer","PossessedHatchet TheEyeOfCthulhu","TheEyeOfCthulhu PossessedHatchet","Terrarian StarWrath"],
        ["Boomstick Minishark","Boomstick Minishark","Beenade BeesKnees","DartRifle DartPistol",
         "DaedalusStormbow OnyxBlaster","ChlorophyteShotbow DaedalusStormbow","Tsunami FairyQueenRangedItem","Phantasm Tsunami","Phantasm VortexBeater"],
        ["WandofSparking ThunderStaff","SpaceGun RubyStaff","AquaScepter WaterBolt","NimbusRod GoldenShower",
         "GoldenShower CursedFlames","MagnetSphere NimbusRod","RazorbladeTyphoon MagnetSphere","RazorbladeTyphoon MagnetSphere","NebulaBlaze RazorbladeTyphoon"],
        ["BlandWhip ThornWhip","ThornWhip BlandWhip","BoneWhip ThornWhip","FireWhip CoolWhip",
         "CoolWhip FireWhip","MaceWhip FireWhip","ScytheWhip MaceWhip","RainbowWhip ScytheWhip","RainbowWhip MaceWhip"]
    ];
    private static readonly string[][] Armor =
    [
        ["GoldHelmet GoldChainmail GoldGreaves","PlatinumHelmet PlatinumChainmail PlatinumGreaves","SilverHelmet SilverChainmail SilverGreaves"],
        ["FossilHelm FossilShirt FossilPants","GoldHelmet GoldChainmail GoldGreaves","PlatinumHelmet PlatinumChainmail PlatinumGreaves"],
        ["JungleHat JungleShirt JunglePants","SilverHelmet SilverChainmail SilverGreaves"],
        ["ObsidianHelm ObsidianShirt ObsidianPants","BeeHeadgear BeeBreastplate BeeGreaves"],
        ["MoltenHelmet MoltenBreastplate MoltenGreaves","ShadowHelmet ShadowScalemail ShadowGreaves","CrimsonHelmet CrimsonScalemail CrimsonGreaves"],
        ["NecroHelmet NecroBreastplate NecroGreaves","FossilHelm FossilShirt FossilPants"],
        ["CobaltHelmet CobaltBreastplate CobaltLeggings","PalladiumMask PalladiumBreastplate PalladiumLeggings"],
        ["CobaltMask CobaltBreastplate CobaltLeggings","PalladiumHelmet PalladiumBreastplate PalladiumLeggings"],
        ["CobaltHat CobaltBreastplate CobaltLeggings","PalladiumHeadgear PalladiumBreastplate PalladiumLeggings"],
        ["SpiderMask SpiderBreastplate SpiderGreaves","ObsidianHelm ObsidianShirt ObsidianPants"],
        ["HallowedMask HallowedPlateMail HallowedGreaves","ChlorophyteMask ChlorophytePlateMail ChlorophyteGreaves"],
        ["HallowedHelmet HallowedPlateMail HallowedGreaves","ChlorophyteHelmet ChlorophytePlateMail ChlorophyteGreaves"],
        ["HallowedHeadgear HallowedPlateMail HallowedGreaves","ChlorophyteHeadgear ChlorophytePlateMail ChlorophyteGreaves"],
        ["HallowedHood HallowedPlateMail HallowedGreaves","SpiderMask SpiderBreastplate SpiderGreaves"],
        ["ShroomiteMask ShroomiteBreastplate ShroomiteLeggings","HallowedHelmet HallowedPlateMail HallowedGreaves"],
        ["SpectreMask SpectreRobe SpectrePants","SpectreHood SpectreRobe SpectrePants"],
        ["SpookyHelmet SpookyBreastplate SpookyLeggings","TikiMask TikiShirt TikiPants"],
        ["BeetleHelmet BeetleShell BeetleLeggings","BeetleHelmet BeetleScaleMail BeetleLeggings"],
        ["SolarFlareHelmet SolarFlareBreastplate SolarFlareLeggings","BeetleHelmet BeetleShell BeetleLeggings"],
        ["VortexHelmet VortexBreastplate VortexLeggings","ShroomiteMask ShroomiteBreastplate ShroomiteLeggings"],
        ["NebulaHelmet NebulaBreastplate NebulaLeggings","SpectreMask SpectreRobe SpectrePants"],
        ["StardustHelmet StardustBreastplate StardustLeggings","SpookyHelmet SpookyBreastplate SpookyLeggings"]
    ];
    private static readonly int[][] ByRole=[[0,4,4,6,10,10,17,17,18],[1,1,5,7,11,14,14,14,19],
        [2,2,2,8,12,15,15,15,20],[0,3,3,9,13,16,16,16,21]];
    private static readonly string[] Early=["FeralClaws","SharkToothNecklace","CelestialMagnet","FeralClaws","SharkToothNecklace"];
    private static readonly string[] Emblem=["WarriorEmblem","RangerEmblem","SorcererEmblem","SummonerEmblem","AvengerEmblem"];
    private static readonly string[] Late=["FireGauntlet MechanicalGlove","SniperScope RifleScope","ManaCloak ManaFlower",
        "PapyrusScarab NecromanticScroll","CelestialShell CelestialStone"];
    private static readonly string[] Advice=[
        "先补机动，再补防具。主手和备用可以轮换，不必两件都刷。",
        "先选一套能做齐的护甲，利用同一批材料补齐三件。",
        "准备好长距离移动和持续输出，再去地狱试手。",
        "先看自己世界生成的矿石，点护甲的替代按钮切换整套。",
        "优先补齐同系列护甲。换武器时记得核对伤害类型。",
        "核对制作站和前置条件，材料齐全也不代表可以立刻制作。",
        "保留常用机动饰品，再按战斗场景调整输出与生存。",
        "优先查看本职业的碎片用途，备用装备可以继续沿用。",
        "这是收集目标。根据实际手感挑选，不必追齐所有部位。"];
    private static string[] Keys(string row)=>row.Split(' ',StringSplitOptions.RemoveEmptyEntries)
        .Select(k=>"Terraria/"+k).ToArray();

    internal static OutfitPreset Standard(WorldProgressSnapshot world,string role,bool calamity,
        Func<string,bool> downed,bool expert)
    {
        if(calamity)return Calamity(world,role,downed,expert);
        int s=(int)world.CurrentStage;
        int r=(int)Enum.Parse<PlayerClassRole>(role);
        int job=r==4?0:r;
        string primary=Weapons[job][s],backup=r==4?Weapons[1][s]:Backup[job][s];
        var armor=Armor[ByRole[job][s]].ToList();
        if(s<=2)armor.RemoveAll(a=>world.NativeEvilBossId==13?a.StartsWith("Crimson"):world.NativeEvilBossId==266&&a.StartsWith("Shadow"));
        string route="原版";
        string focus=s<3?Early[r]+" Shackle":Emblem[r]+" "+Early[r];
        string utility=s<2?"LuckyHorseshoe ShinyRedBalloon":s==2?"ObsidianShield CobaltShield":s<=4?"ObsidianShield AnkhShield":"AnkhShield FrozenShield";
        string sustain=s<3?"BandofRegeneration Aglet":s==3?"CharmofMyths StarVeil":s==4?"AvengerEmblem CharmofMyths":Late[r];
        if(expert && world.Defeated(4) && s<3)utility="EoCShield "+utility;
        string travel=s==0?"HermesBoots FlurryBoots SailfishBoots":s<3?"SpectreBoots HermesBoots":s<5?"LightningBoots FrostsparkBoots":"TerrasparkBoots AmphibianBoots";
        string air=s<3?"CloudinaBottle BlizzardinaBottle TsunamiInABottle":s<=4?"FairyWings HarpyWings AngelWings":
            s<=6?"SpookyWings BoneWings FairyWings":s==7?"FishronWings SpookyWings":"WingsSolar FishronWings";
        if(r==4 && s==3)focus="WarriorEmblem RangerEmblem";
        if(r==4 && s==4)sustain="CharmofMyths StarVeil";
        OutfitGroup One(OutfitSlot slot,string keys)=>OutfitPreset.Single(slot,Keys(keys).Distinct().ToArray());
        return new(route,role,world.CurrentStage,"Terraria",
            [One(OutfitSlot.Main,primary),One(OutfitSlot.Backup,backup),new(OutfitSlot.Head,armor.Select(Keys).ToArray()),
             One(OutfitSlot.Accessory,travel),One(OutfitSlot.Accessory,air),One(OutfitSlot.Accessory,focus),
             One(OutfitSlot.Accessory,utility),One(OutfitSlot.Accessory,sustain)],Advice[s]);
    }
}
