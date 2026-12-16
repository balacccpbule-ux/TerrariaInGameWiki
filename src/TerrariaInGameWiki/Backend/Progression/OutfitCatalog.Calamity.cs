namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    private static OutfitPreset Calamity(WorldProgressSnapshot world,string role,Func<string,bool> downed,bool expert)
    {
        int s=(int)world.CurrentStage;
        var route=new Route(Cal,world,role,expert);
        bool rogue=role=="Rogue";
        int c=rogue?4:route.Job;
        string suffix=new[]{"Melee","Ranged","Magic","Summon","Rogue"}[c];
        string Pick(string row)=>row.Split(' ')[c];
        OutfitPreset Tier(string name,string choices,string advice,string? set=null)
        {
            route.Gear(MainHand,Pick(choices));
            if(set!=null)route.Set(set.Replace("*",suffix));
            return route.Done("灾厄 · "+name,advice);
        }
        if(rogue)
        {
            route.Gear(Reserve,new[]{"ThrowingBrick IronFrancisca","Crystalline IronFrancisca","Crystalline IronFrancisca",
                "Prismalline Crystalline","Prismalline Crystalline","Exorcism Prismalline","FantasyTalisman Exorcism",
                "FantasyTalisman Exorcism","SubductionSlicer FantasyTalisman"}[s]);
            route.Set(s<3?"SnowRuffianMask SnowRuffianChestplate SnowRuffianGreaves":
                s<5?"TitanHeartMask TitanHeartMantle TitanHeartBoots":s<8?"UmbraphileHood UmbraphileRegalia UmbraphileBoots":
                "EmpyreanMask EmpyreanCloak EmpyreanCuisses");
            route.Gear(Focus,s<3?"RaidersTalisman":"RogueEmblem RaidersTalisman");
            route.Gear(Utility,s<3?"RoverDrive":"GrandGelatin RoverDrive");
        }
        if(s<3)
        {
            if(!rogue)route.Gear(Utility,"RoverDrive");
            if(downed("slime god"))
            {
                route.Gear(Flight,"SkylineWings");
                return Tier("凝胶","GeliticBlade Goobow FlareBolt SlimePuppetStaff GelDart",
                    "用纯净凝胶补齐同职业套装。长距离战斗先留一个跳跃或飞行位，再考虑伤害。","StatigelHead* StatigelArmor StatigelGreaves");
            }
            if(downed("hive mind")||downed("perforators"))
            {
                route.Gear(Flight,"SkylineWings");
                return Tier("天蓝","WindBlade Galeforce Tradewinds AqueousHunterDrone Turbulance",
                    "到空岛找天蓝矿，先做能改善走位的翅膀。矿石有余再补同一套防具。","AerospecHead* AerospecBreastplate AerospecLeggings");
            }
            if(downed("desert scourge"))
                return Tier("海洋","UrchinMace ReedBlowgun CoralSpout Cnidarian FishboneBoomerang",
                    "利用海洋材料强化主手。缺材料时先做职业头盔，再补齐胸甲和腿甲。","VictideHead* VictideBreastplate VictideGreaves");
            if(s>0)
                return Tier("狱石","BladecrestOathsword FirestormCannon FlareBolt SunSpiritStaff InfernalKris",
                    "还未完成灾厄的肉前支线。先用地狱或沙漠材料过渡，回头推进支线后再看套装。");
            return Tier("钨钢","WulfrumScrewdriver WulfrumBlunderbuss WulfrumProsthesis WulfrumController WulfrumKnife",
                rogue?"先做雪地潜行套，留意潜伏值恢复，再比较连续投掷与潜伏攻击。":"地表收集钨钢碎片，优先换主手。已有更好的原版装备可以沿用。",
                c==3?"WulfrumHat WulfrumJacket WulfrumOveralls":null);
        }
        if(s>=4 && s<8)route.Gear(Boots,"AngelTreads");
        if(s<=4)
        {
            route.Gear(Defense,"FrostBarrier");
            if(!rogue)route.Gear(Utility,"GrandGelatin");
            if(downed("cryogen"))
            {
                route.Gear(Reserve,Pick("Avalanche HoarfrostBow SnowstormStaff GlacialEmbrace Icebreaker"));
                route.Gear(Defense,"OrnateShield");
                route.Gear(Flight,"StarlightWings");
                return Tier("寒元","FlarefrostBlade DarkechoGreatbow ShadecrystalBarrage DaedalusGolemStaff CrystalPiercer",
                    "寒元矿需要相应镐力。先核对当前世界机械首领解锁的矿阶，暂时挖不动就沿用现有套装。","DaedalusHead* DaedalusBreastplate DaedalusLeggings");
            }
            if(s==3 && c==3)route.Gear(Reserve,"AncientIceChunk");
            if(s==3 && rogue)route.Gear(Reserve,"PalladiumJavelin Prismalline Crystalline");
            if(s==3)return Tier("肉后起步","CometQuasher ThermoclineBlaster FlareBolt CausticStaff CobaltKunai",
                    "先查世界矿种和邪恶地形，按当前能取得的精华选主手。矿种不符时可改用备选。");
            return Tier("机械之后","Pwnagehammer Arbalest GleamingMagnolia ForgottenApexWand Exorcism",
                "三种机械魂优先补机动和武器。寒元线尚未解锁时，保留手里的神圣套。");
        }
        if(rogue)route.Gear(Utility,"AbyssalMirror GrandGelatin");
        if(downed("calamitas clone"))route.Gear(Defense,"AsgardsValor");
        if(s==5)return Tier("花后","BotanicPiercer VernalBolter Photosynthesis PlantationStaff FantasyTalisman",
            "先核对生命碎片和灵气，盗贼也可从日食收集材料。旧装备足够就先保留。");
        if(s<8)
        {
            if(downed("ravager"))route.Gear(Utility,"FleshTotem");
            if(downed("plaguebringer goliath"))
                route.Gear(Reserve,Pick("Virulence Malevolence PlagueStaff InfectedRemote Malachite"));
            if(downed("astrum deus"))
            {
                route.Gear(Utility,"DeificAmulet");
                return Tier("星神后","TheMicrowave StarSputter StarShower StarspawnHelixStaff RegulusRiot",
                    "先利用星神掉落，再开采星幻矿。防具可以整套换回原职业方案。","AstralHelm AstralBreastplate AstralLeggings");
            }
            return Tier("熔渣","FaultLine ContinentalGreatbow ForbiddenSun ResurrectionButterfly SubductionSlicer",
                "熔渣矿在深渊。需要生命合金时再核对寒元和永恒矿，缺一条支线就先选替代品。","HydrothermicHead* HydrothermicArmor HydrothermicSubligar");
        }
        // Moon Walkers and Seraph Tracers already grant flight. No second pair of wings.
        route.Gear(Boots,"MoonWalkers",false);
        route.Gear(Flight,"TheAbsorber",false);
        route.Gear(Defense,"TheCommunity FrostBarrier",false);
        if(downed("providence"))route.Gear(Defense,"ElysianAegis");
        if(downed("dog") || downed("yharon"))
        {
            route.Gear(Flight,"TheSponge",false);
            route.Gear(Defense,"AsgardianAegis");
            route.Gear(Focus,Pick("ElementalGauntlet QuiverofNihility EtherealTalisman Nucleogenesis Nanotech"));
            route.Gear(Reserve,Pick("CrescentMoon PearlGod PhantasmalFury WarloksMoonFist Vega"));
            if(downed("yharon"))
            {
                route.Gear(Boots,"SeraphTracers MoonWalkers",false);
                route.Gear(Utility,"RampartofDeities");
                const string auric="AuricTeslaHead* AuricTeslaBodyArmor AuricTeslaCuisses";
                bool exo=downed("exo mechs"),witch=downed("supreme calamitas");
                route.Gear(Reserve,Pick(witch?"Violence Condemnation Vehemence Perdition Sacrifice":
                    "TheBurningSky ChickenCannon PhoenixFlameBarrage YharonsKindleStaff Wrathwing"));
                if(exo && witch)return Tier("双终局","DraconicDestruction Contagion Eternity Endogenesis ScarletDevil",
                    "核对星流棱晶与湮灭灰烬，再做魔影锭。已有金源套可以先试主手，不必一次做齐。","DemonshadeHelm DemonshadeBreastplate DemonshadeGreaves");
                if(exo)return Tier("星流后","Exoblade HeavenlyGale SubsumingVortex CosmicImmaterializer Celestus",
                    "核对奇迹物质的前置材料。先集中做一件主手，保留金源套。",auric);
                if(witch)return Tier("魔女后","Ataraxia AcesHigh HeliumFlash SarosPossession DynamicPursuer",
                    "将魔女掉落放在备用位。保留湮灭灰烬，尚未集齐双线材料时继续用金源套。",auric);
                return Tier("龙后","Ataraxia AcesHigh HeliumFlash SarosPossession DynamicPursuer",
                    "优先升级金源套和跑鞋。若前置防具已作为材料消耗，可从百科回查完整配方。",auric);
            }
            return Tier("神吞后","EssenceFlayer SDFMG NebulousCataclysm CorvidHarbringerStaff ExecutionersBlade",
                "先用宇宙锭做主手。部分升级还需重打节日事件取得材料，法师和召唤师可走始源林海套。",
                c is 2 or 3?"SilvaHead* SilvaArmor SilvaLeggings":"GodSlayerHead* GodSlayerChestplate GodSlayerLeggings");
        }
        if(downed("polterghast"))
        {
            route.Gear(Reserve,Pick("TerrorBlade DaemonsFlame FatesReveal EtherealSubjugator GhoulishGouger"));
            return Tier("幽花后","CrescentMoon PearlGod PhantasmalFury WarloksMoonFist Vega",
                "用毁灭之灵和血石规划血炎套。主手配方还可能需要深渊或神使材料。","BloodflareHead* BloodflareBodyArmor BloodflareCuisses");
        }
        if(downed("providence"))
            return Tier("神明后","DefiledGreatsword Auralis Mistlestorm ViridVanguard TarragonThrowingDart",
                "先采集丛林的新矿石。神圣晶石优先留给职业头盔，盾牌需核对战斗地点。","TarragonHead* TarragonBreastplate TarragonLeggings");
        return Tier("月后起步","GreatswordofJudgement ClockworkBow NuclearFury FlowersOfMortality LunarKunai",
            "先将天使之靴升级为可飞行的跑鞋，释放翅膀栏位。生命合金不足时先用月球装备。");
    }
}
