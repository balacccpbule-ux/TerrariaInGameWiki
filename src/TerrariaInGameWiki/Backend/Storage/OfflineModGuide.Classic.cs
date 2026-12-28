namespace TerrariaInGameWiki;

internal static partial class OfflineModGuide
{
    internal const string Classic="CalRD";
    // Historical baseline only. CalRD is a port with its own changes and IDs.
    // https://calamitymod.wiki.gg/wiki/1.4.5.007
    private static void RegisterClassic()
    {
        Home(Classic,"经典灾厄 · 1.4.5.7","输入 @1457 加物品名就能查旧版。开局先查钨钢碎片，再看看沙漠徽章。移植版可能调整了配方，请以本局数据为准。",
            "WulfrumShard,DriedSeafood,!DesertScourgeHead,ArkoftheCosmos");
        Register(Classic,"""
        WulfrumShard|钨钢金属碎片|想凑一套钨钢装备？先查下方掉落，再从用途里挑对应职业的头盔。|钨钢碎片,钨钢废料|WulfrumArmor,WulfrumLeggings
        WulfrumArmor|钨钢盔甲
        WulfrumLeggings|钨钢护胫
        WulfrumHeadgear|钨钢头饰
        WulfrumHelmet|钨钢头盔
        WulfrumMask|钨钢面具
        WulfrumHood|钨钢兜帽
        WulfrumHelm|钨钢战盔
        DriedSeafood|沙漠徽章|在沙漠使用，挑战荒漠灾虫。查配方时认准这个徽章，别和召唤海中灾虫的海鲜混淆。|荒漠吊坠,沙漠吊坠,荒漠灾虫召唤物|!DesertScourgeHead
        !DesertScourgeHead|荒漠灾虫|先做好沙漠徽章，在沙漠里留出横向跑动的空间。查掉落优先看头部和宝藏袋。|沙虫,沙漠灾虫|DriedSeafood,DesertScourgeBag
        !CrabulonIdle|菌生蟹||蘑菇蟹|DecapoditaSprout
        !HiveMindP2|腐巢意志||腐巢|Teratoma
        !Cryogen|极地冰灵||极地之灵,冰灵|CryoKey
        !AquaticScourgeHead|硫海灾虫||渊海灾虫,海虫|Seafood
        !Calamitas|灾厄之眼|别和至尊灾厄眼混淆。两者的掉落分别列在各自页面。|灾厄之影,灾眼|BlightedEyeball,!SupremeCalamitas
        !SupremeCalamitas|至尊灾厄眼||至尊灾厄,灾厄女巫,至尊灾眼,灾厄眼,SCal|!Calamitas
        !Siren|阿娜希塔||塞壬|!Leviathan
        !AstrumDeusHeadSpectral|星神游龙||星神|AstralBeaconItem
        !ProfanedGuardianBoss|亵渎守卫||亵渎守护者|ProfanedShard
        !DevourerofGodsHeadS|神明吞噬者||神吞,DoG|CosmicWorm,CosmiliteBar
        !DevourerofGodsHead|神明吞噬者|另一个阶段的掉落可能不同，两个头部词条都可以查。|神吞,DoG|CosmicWorm,!DevourerofGodsHeadS
        BlightedEyeball|荒芜之眼|||!Calamitas
        ChickenEgg|龙蛋|||!Yharon
        Abomination|瘟疫起动装置|||!PlaguebringerGoliath
        AncientMedallion|死亡之哨|||!RavagerBody
        BirbPheromones|奇异信息素
        RuneofCos|亵渎符文||克斯符文|!CeaselessVoid,!Signus,!StormWeaverHead
        ArkoftheAncients|远古方舟|做下一把方舟前先对照下方的配方，挑一条材料更容易凑齐的路线。|古代方舟|TrueArkoftheAncients
        TrueArkoftheAncients|真·远古方舟||真远古方舟|ArkoftheAncients,ArkoftheElements
        ArkoftheElements|元素方舟|||TrueArkoftheAncients,ArkoftheCosmos
        ArkoftheCosmos|鸿蒙方舟|从元素方舟往回查，看看还缺哪把剑。智能列树会收起已备齐的分支，点开仍能看下级材料。|宇宙方舟,星宇方舟,方舟终焉|ArkoftheElements,TrueArkoftheAncients,ArkoftheAncients
        Murasama|鬼妖村正|这把刀和原版村正大刀是两件物品。下方没有合成配方时，别把原版村正当成它的前置。|村正妖刀,妖刀村正,村正,鬼妖
        BiomeBlade|环境之刃||生态之刃|TrueBiomeBlade
        TrueBiomeBlade|真·环境之刃||真环境之刃|BiomeBlade
        Terratomere|泰拉巨剑
        WindBlade|风刃
        BurntSienna|烧赭石剑
        ElementalExcalibur|元素圣剑
        YharimsCrystal|亚利姆水晶||犽戎水晶
        FourSeasonsGalaxia|银河|查鸿蒙方舟的合成路线时，别漏掉这把剑。|银河剑,四季银河|ArkoftheCosmos
        DraedonsHeart|嘉登之心
        DraedonsExoblade|星流之刃
        TheCommunity|归一心元
        VictoryShard|胜利碎片
        VictideBar|胜潮锭
        AerialiteBar|天蓝锭
        AerialiteOre|天蓝矿
        BarofLife|生命合金
        CosmiliteBar|宇宙锭||宇宙钢锭
        AuricBar|圣金龙锭||圣金源锭,圣金源
        ShadowspecBar|魔影锭||暗影锭
        CruptixBar|熔渣锭||渣滓锭
        CryoBar|寒冰锭
        VerstaltiteBar|寒元锭
        UeliaceBar|植源锭||龙蒿锭
        DraedonBar|永恒锭||恒温锭
        MeldiateBar|融合构架
        AstralBar|星神锭||炫星锭
        CoreofCalamity|灾厄核心||灾劫核心
        EssenceofChaos|混乱精华
        EssenceofCinder|余烬精华
        CoreofChaos|混乱核心
        CoreofCinder|余烬核心
        CoreofEleum|冰川核心
        """);

        // Share vocabulary only. Never inherit modern links, notes, recipes or Wiki endpoints.
        foreach(string key in ClassicVocabulary.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries))
        {
            var common=Notes[Id(Calamity,key)];
            Notes.TryAdd(Id(Classic,key),new(common.Name,"",[],[]));
        }
    }
    private const string ClassicVocabulary="""
        AquaticScourgeBag AstrumDeusBag CrabulonBag CryogenBag DesertScourgeBag DevourerofGodsBag HiveMindBag
        LeviathanBag OldDukeBag PerforatorBag PlaguebringerGoliathBag PolterghastBag ProvidenceBag RavagerBag
        SlimeGodBag EnergyCore !WulfrumRover !WulfrumDrone !WulfrumHovercraft !WulfrumGyrator WulfrumBattery
        WulfrumRod StormlionMandible !DesertScourgeBody !DesertScourgeTail !Cnidrion !GiantClam SeaPrism
        Navystone DecapoditaSprout Teratoma !HiveMind BloodyWormFood !PerforatorHive OverloadedSludge
        !SlimeGodCore PurifiedGel CryoKey Seafood !AquaticScourgeBody !AquaticScourgeBodyAlt !AquaticScourgeTail
        CausticTear CharredIdol !BrimstoneElemental !Leviathan AstralChunk !AstrumAureus !PlaguebringerGoliath
        !RavagerBody AstralBeaconItem TitanHeart Starcore ProfanedShard ProfanedCore !Providence !StormWeaverHead
        !StormWeaverBody !StormWeaverTail !CeaselessVoid !Signus CosmicWorm !DevourerofGodsBody
        !DevourerofGodsTail NecroplasmicBeacon !Polterghast BloodwormItem !OldDuke !Yharon AnechoicPlating
        DepthCharm DepthCells EndothermicEnergy MolluskHusk NightmareFuel AbyssGravel SulphurousSand
        BrimstoneSlag ChargingStationItem PrismShard AstralStoneWall !ChaoticPuffer !DevilFish !DevilFishAlt
        !EidolonWyrmHead !EidolonWyrmBody !EidolonWyrmBodyAlt !EidolonWyrmTail !Laserfish !LuminousCorvina
        !AcidEel !FlakCrab !NuclearToad !Orthocera !Radiator !Skyfin !Trilobite !AstralSlime !Atlas !FusionFeeder
        !StellarCulex !CalamityEye !DespairStone !Scryllar !ScryllarRage !AeroSlime !BloomSlime
        !CrimulanBlightSlime !CryoSlime !EbonianBlightSlime !Eidolist !ImpiousImmolator !OverloadedSoldier
        !PerennialSlime !ProfanedEnergyBody !ProfanedEnergyLantern !ScornEater !AnthozoanCrab !Clam CryonicOre
        PerennialOre AstralOre UelibloomOre AuricOre DraedonsForge RogueEmblem VictideBreastplate
        AerospecBreastplate AerospecLeggings StatigelArmor StatigelGreaves AbyssalDivingGear AbyssalDivingSuit
        ArmoredShell TwistingNether DarkPlasma DubiousPlating MysteriousCircuitry AstralStone EffulgentFeather
        AscendantSpiritEssence AncientBoneDust BloodOrb Bloodstone CorrodedFossil DarksunFragment DivineGeode
        EssenceofEleum GrandScale LivingShard MeldBlob ReaperTooth RuinousSoul UnholyEssence UnholyCore
        !GreatSandShark !PerforatorCyst
        """;
}
