namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    // From registered items. Columns: melee, ranged, magic, summon, mod-specific class.
    private static readonly string[] SplitGear=[
        "Twister WoodenRacquet ShadowScepter FungusRod IronSledgehammer",
        "Hermes EnchantedRacquet TearfulScepter VinemongerStaff GoldClaymore",
        "WingedSpear MagicBow TheConstellation SupernaturalStaff BonePlague",
        "Chikage TheEnforcer AmethystCandelabra VampireFairyStaff Leviathan",
        "ZirconSpear Dazzler Galaxia AlbedoRod ThornyGreatsword",
        "ForestEcho ReflexBow BloodyStream NuclearFairyStaff ZirconWasterItem",
        "Warfare Monsoon PatromancerTome AdvancedTurretStaff TheArchitect",
        "StarlightBreaker Overgrowth MonolithTome AdvancedTurretStaff TheArchitect"];
    private static readonly string[] RedemptionGear=[
        "ElderWoodSword ElderWoodBow ElderWoodStaff LogStaff WickerMan",
        "AnglonicLongsword ElderWoodCrossbow CalciteWand KingsOakStaff SoulUrn",
        "PureIronSword PureIronBow PureIronStaff AntlerStaff CrystalSkull",
        "BloodstainedPike BileLauncher XenomiteScepter SeaAngelStaff ShadowflameWickerMan",
        "Spellsong FlakCannon Synthesizer SeaAngelStaff RenderCard",
        "InfectiousGlaive GhastlyRecurve SunshardGreatstaff SeaAngelStaff SpectralUrn",
        "BladeOfTheMountain CorruptedDoubleRifle Rockslide SeaAngelStaff TrickOTreater",
        "SunInThePalm BlastBattery OOFingergun SeaAngelStaff GravitationalLens",
        "XeniumLance XeniumElectrolaser XeniumStaff XeniumDrone HauntedSkull"];
    private static OutfitPreset Expansion(string source,WorldProgressSnapshot world,string role,bool expert)
    {
        int s=(int)world.CurrentStage;
        var route=new Route(source,world,role,expert);
        bool split=source==SplitId;
        var rows=split?SplitGear:RedemptionGear;
        int job=SpecialRole(role)?4:route.Job;
        string Pick(int n)=>rows[Math.Min(n,rows.Length-1)].Split(' ')[job];
        string main=Pick(s);
        string reserve=Enumerable.Range(0,s).Reverse().Select(Pick).FirstOrDefault(k=>k!=main)??
            (split?"FrigidRapier EnchantedRacquet FrostyGlove VinemongerStaff CactusClaymore":
                "XenoXyston LunarShot SeabreezeStaff MoonflareStaff WoodenStake").Split(' ')[job];
        if(role=="Ritualist")
            reserve=new[]{"WoodenStake","GraveSteelSecespita","BlazingBalisong","CobaltKama","Mistilteinn","ChlorophyteDagger",
                "SpectralAthame","TacticalKnife","XeniumScalpel"}[s];
        bool backup=!SpecialRole(role) && (split && s>=7 || !split && job==3 && s>=5 && s<8);
        if(!backup)route.Gear(MainHand,main);
        route.Gear(Reserve,backup?main:reserve);
        if(split)
        {
            if(s<=1)route.Set("FrostbiteHelmet FrostbiteBreastplate FrostbiteLeggings");
            else if(s==2)route.Set("CrabHelmet CrabBreastplate CrabLeggings");
            else if(s==3 && job is 0 or 4)route.Set("TectonicHelmet TectonicBreastplate TectonicLeggings");
            else if(s==4 && job is 0 or 4)route.Set("RimebreakerHelmet RimebreakerBreastplate RimebreakerLeggings");
        }
        else
        {
            if(role=="Ritualist" && s>=5 && s<8)route.Set("WispHead WispChestplate WispLeggings");
            else if(s==0)route.Set("ElderWoodHelmet ElderWoodBreastplate ElderWoodGreaves");
            else if(s==1)route.Set("SoulSoldierHelmet SoulSoldierChestplate SoulSoldierGreaves");
            else if(s==2)route.Set("PureIronHelmet PureIronChestplate PureIronGreaves");
            else if(s==3)route.Set("XenomiteHelmet XenomitePlate XenomiteLeggings");
        }
        string note=role switch{
            "Ritualist"=>"主手配仪式武器，备用位配仪式匕首。先查灵魂和对应矿种。",
            "HeavyMelee"=>"重近战单列。对比挥击间隔和射程，常规近战装备仅作过渡。",
            _ when s<=2=>"先查材料与地形来源。缺专属材料时优先使用本世界现成的替代品。",
            _ when backup=>"原版路线保留在主手，模组装备放在备用位。查清前置条件再投入材料。",
            _=>"按当前阶段给出候选。额外首领、事件和模组专属进度请在词条里核实。"
        };
        return route.Done((split?"裂痕":"救赎")+" · "+new[]{"启程","初战","地牢","困难模式","机械后","花后","石巨人后","四柱","月后"}[s],note);
    }
}
