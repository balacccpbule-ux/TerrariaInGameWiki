namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    private static OutfitPreset Thorium(WorldProgressSnapshot world,string role,Func<string,bool> downed,bool expert)
    {
        var r=new Route(ThoriumId,world,role,expert);
        int s=(int)world.CurrentStage;
        int c=role switch {"Bard"=>4,"Healer"=>5,"Thrower"=>6,_=>r.Job};
        // Columns: melee, ranged, magic, summon, bard, healer, throwing.
        string Pick(string row)=>row.Split(' ')[c];
        string phase=new[]{"启程","水生","地牢","双矿","机械后","花后","石巨人后","四柱","月后"}[s];
        string tip=c switch {
            4=>"主手和备用选两种乐器。交替演奏维持增益，灵感不足时留一点恢复时间。",
            5=>"主手负责光辉伤害，备用位放治疗工具。组队先补治疗量，单人优先强化主手。",
            6=>"先核对投掷物消耗和耐力，再补同职业防具。背包里留一件备用，避免战斗中断档。",
            _=>s<3?"先用瑟银矿做职业主手。地牢材料齐备后再补防具，已有原版套装可以沿用。":
                s<5?"根据世界矿种切换主手，机动位继续使用已备齐的装备。":"合成泰拉合金前先核对各阶矿锭与灵气。缺矿时可先换回原职业方案。"
        };
        string main=Pick(s switch {
            0=>"ThoriumBlade ThoriumBow ThoriumStaff AntlionStaff Tambourine LifeQuartzClaymore ThoriumDagger",
            1=>"Illustrious AquaPelter GeyserStaff LivingWoodAcorn MarineWineGlass AquaiteScythe AquaiteKnife",
            2=>"eDarksteelBroadSword gDarkSteelCrossBow ObsidianStaff InfernalAnimator HotHorn MoltenThresher MoltenKnife",
            3=>"ValadiumSlicer ValadiumBow ValadiumStaff StellarRod CobaltGong SacredLyre CobaltThrowingSpear",
            4=>"TitanSword TitanBow HallowedStaff ValkyrieBlade HallowedMegaphone HallowedScythe TitanJavelin",
            5=>"TerrariumSpear TerrariumLongbow LightningStaff TerrariumEnigmaStaff TheGreenTambourine TheEffuser ChlorophyteTomahawk",
            6=>"TerrariumSaber TerrariumPulseRifle TerrariumSageStaff TerrariumEnigmaStaff TerrariumAutoharp TerrariumHolyScythe TerrariumRippleKnife",
            _=>"TerrariumHyperDisc TerrariumBomber TerrariumSageStaff TerrariumEnigmaStaff ShootingStarBlastGuitar TerrariumHolyScythe StarEater"
        });
        string backup=Pick(s switch {
            0=>"ThoriumBoomerang YewWoodBow IceCube LivingWoodAcorn WoodenWhistle ThoriumWand StoneThrowingSpear",
            1=>"ThoriumBlade ThoriumBow ThoriumStaff AntlionStaff Tambourine HeartWand ThoriumDagger",
            2=>"ThoriumBoomerang HellfireMinigun BloodyWand ArsenalStaff Bongos LifesGift AquaiteKnife",
            3=>"LodeStoneClaymore LodeStoneBow LodeStoneStaff EyeofOdin PalladiumCowbell LightBurstWand PalladiumThrowingSpear",
            4=>"TitanBoomerang ValadiumBlaster ValadiumStaff EyeofOdin ValadiumTheremin HolyStaff Carnwennan",
            5=>"TitanSword TitanBow ChlorophyteStaff ValkyrieBlade HallowedMegaphone MistWeaver TitanJavelin",
            6=>"TerrariumSpear TerrariumLongbow LightningStaff ValkyrieBlade TheGreenTambourine MartyrChalice Soulslasher",
            _=>"TerrariumSaber TerrariumLongbow LightningStaff ShadowOrbStaff TerrariumAutoharp DivineStaff WhiteDwarfKunai"
        });
        string? armor=null;
        if(c==4)
        {
            armor=s switch {
                0=>"CriersCap CriersSash CriersLeggings",
                1=>"JestersMask JestersShirt JestersLeggings|JestersMask2 JestersShirt2 JestersLeggings2",
                2=>"NoblesHat NoblesJerkin NoblesLeggings",
                3 or 4=>"MarchingBandShako MarchingBandUniform MarchingBandLeggings",
                5 or 6 or 7=>"MaestroWig MaestroSuit MaestroLeggings",
                _=>"ShootingStarHat ShootingStarShirt ShootingStarBoots"};
            r.Gear(Focus,s<2?"Metronome":s==2?"DevilsSubwoofer":"BardEmblem Metronome");
            r.Gear(Utility,s<3?"ThoriumShield":s<5?"DevilsSubwoofer":"TerrariumSurroundSound DevilsSubwoofer");
        }
        else if(c==5)
        {
            armor=s switch {
                0=>"NoviceClericCowl NoviceClericTabard NoviceClericPants",
                1=>"BloomingCrown BloomingTabard BloomingLeggings",
                2=>"TemplarsCirclet TemplarsTabard TemplarsLeggings",
                3 or 4=>"SacredHelmet SacredBreastplate SacredLeggings",
                5 or 6 or 7=>"LifeBinderMask LifeBinderBreastplate LifeBinderGreaves",
                _=>"CelestialCrown CelestialVestment CelestialLeggings"};
            r.Gear(Focus,s<3?"LifeGem":"ClericEmblem LifeGem");
            r.Gear(Utility,"HeadMirror");
            backup+=" "+(s<3?"Gauze":"AuraStaff")+" "+(s<2?"WoodenBaton":"TemplarJudgment");
        }
        else if(c==6)
        {
            armor=s switch {
                <3=>"ThoriumHelmet ThoriumMail ThoriumGreaves",
                3 or 4=>"PlagueDoctorsMask PlagueDoctorsGarb PlagueDoctorsLeggings|FungusHat FungusGuard FungusLeggings",
                5 or 6 or 7=>"ShadeMasterMask ShadeMasterGarb ShadeMasterTreads",
                _=>"WhiteDwarfMask WhiteDwarfGuard WhiteDwarfGreaves"};
            r.Gear(Focus,s<3?"ThrowingGuide":s==3?"ThrowingGuideVolume2 NinjaEmblem":"ThrowingGuideVolume3 ThrowingGuideVolume2");
            r.Gear(Utility,"ThoriumShield");
        }
        else
        {
            armor=s switch {
                0 or 1=>"ThoriumHelmet ThoriumMail ThoriumGreaves",
                2=>"DarksteelFaceGuard DarksteelBreastPlate DarksteelGreaves",
                5 when c==3=>"LifeBloomMask LifeBloomMail LifeBloomLeggings",
                >=6=>"TerrariumHelmet TerrariumBreastPlate TerrariumGreaves",
                _=>null};
            if(s<3)r.Gear(Utility,"ThoriumShield");
            if(s>=5)r.Gear(Defense,"TerrariumDefender");
        }

        void Drop(string name,string row)
        {
            string drop=Pick(row);
            if(drop=="-")return;
            phase=name;
            if(c==5 && drop!="BatScythe")backup=drop+" "+backup;
            else main=drop+" "+main;
        }
        if(s<3)
        {
            if(downed("TheGrandThunderBird"))Drop("雷鸟后","ThunderTalon TalonBurst - StormHatchlingStaff Didgeridoo - -");
            if(downed("QueenJellyfish"))Drop("水母后","GiantGlowstick BuccaneerBlunderBuss JellyPondWand - ConchShell - -");
            if(downed("Viscount"))Drop("子爵后","BatWing GuanoGunner VampireScepter ViscountCane SonarCannon BatScythe DraculaFang");
            if(downed("GraniteEnergyStorm"))Drop("花岗岩后","EnergyStormPartisan EnergyStormBolter EnergyProjector BoulderProbeStaff - GraniteIonStaff -");
            if(downed("BuriedChampion"))Drop("埋葬勇士后","ChampionSwiftBlade ChampionsTrifectaShot ChampionBomberStaff - - RodofAesculapius ChampionsGodHand");
            if(downed("StarScouter"))Drop("星探后","StarTrail HitScanner ParticleWhip DistressCaller Roboboe StarRod GaussFlinger");
        }
        else if(s<6)
        {
            if(downed("BoreanStrider"))Drop("冰原后","Glacier FreezeRay BoreanFangStaff - - - TheCryoFang");
            if(downed("FallenBeholder"))Drop("眼魔后","HellishHalberd Obliterator PyroclastStaff BeholderStaff Cello VoidPlanter HellRoller");
            if(downed("Lich"))Drop("巫妖后","SoulRender - WitherStaff PhantomWand CadaverCornet - SoulCleaver");
        }
        if(s is 5 or 6 && downed("ForgottenOne"))
            Drop("遗忘者后","MantisShrimpPunch TrenchSpitter OldGodsVision TheIncubator SirensLyre - -");
        if(s==8 && downed("ThePrimordials"))
        {
            phase="诸神后";
            armor=c switch {
                0 or 6=>(c==0?"TideTurnerHelmet":"TideTurnersGaze")+" TideTurnerBreastplate TideTurnerGreaves",
                1=>"MasterArbalestHood AssassinsGuard AssassinsWalkers",
                2 or 3=>(c==2?"PyromancerCowl":"MagmaSeersMask")+" PyromancerTabard PyromancerLeggings",
                4=>"SoloistHat RhapsodistChestWoofer RhapsodistBoots|InspiratorsHelmet RhapsodistChestWoofer RhapsodistBoots",
                _=>"DreamWeaversHood DreamWeaversTabard DreamWeaversTreads|DreamWeaversHelmet DreamWeaversTabard DreamWeaversTreads"};
            main=Pick("SevenSeasDevastator OmniBow NorthernLight PrometheanStaff Holophonor Lucidity TidalWave")+" "+main;
            backup=Pick("OceansJudgement OmniCannon AlmanacofAgony EmberStaff BlackMIDI DreamCatcher DeitysTrefork")+" "+backup;
            tip="按职业先选头部，核对三种精华余量。"+(c==4?"独奏和团队增益可以整套切换。":c==5?"组队优先治疗帽，单人可换光辉输出头。":"先合主手，再分配剩下的精华。");
        }
        if(armor!=null)r.Set(armor);
        if(c>=4 && s==4)r.Hallow(new[]{"HallowedChapeau","HallowedCowl","HallowedGuise"}[c-4]);
        r.Gear(MainHand,main);
        r.Gear(Reserve,backup);
        return r.Done("瑟银 · "+phase,tip);
    }
}
