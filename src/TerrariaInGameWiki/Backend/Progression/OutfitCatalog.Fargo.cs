namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    // Souls has its own equipment economy. Use enchantments, not a fabricated fifth class.
    private static OutfitPreset Fargo(WorldProgressSnapshot world,string role,Func<string,bool> flag,bool expert)
    {
        int s=(int)world.CurrentStage;
        var route=new Route(Souls,world,role,expert);
        string Pick(string row)=>row.Split(' ')[route.Job];
        bool eternity=flag("EternityMode");
        string name=s switch {0=>"探索",1=>"魔矿",2=>"地牢",3=>"肉后",4=>"职业精华",5=>"花后",6 or 7=>"石巨人后",_=>"月后"};
        string advice="先找恶魔祭坛或猩红祭坛，挑一件附魔试用。制作会消耗整套盔甲，别拆身上唯一的一套。";
        string first=Pick("TungstenEnchant TinEnchant JungleEnchant SilverEnchant");
        string mid=Pick("MoltenEnchant NecroEnchant MeteorEnchant BeeEnchant");
        string late=Pick("ChlorophyteEnchant ShroomiteEnchant SpectreEnchant SpookyEnchant");
        string essence=Pick("BarbariansEssence SharpshootersEssence ApprenticesEssence OccultistsEssence");
        if(s<3)
        {
            route.Gear(Focus,s==0?first:s==1?Pick("TungstenEnchant FossilEnchant MeteorEnchant SilverEnchant"):mid);
            route.Gear(Utility,"WoodEnchant BorealWoodEnchant");
            if(flag("TrojanSquirrel"))
            {
                name="木马后";
                route.Gear(Reserve,Pick("TreeSword MountedAcornGun SnowballStaff KamikazeSquirrelStaff"));
                advice="木马战利品放在备用位。换附魔前先看看它需要的盔甲和小材料，按库存选一件。";
            }
            if(flag("CursedCoffin"))
            {
                name="石棺后";
                route.Gear(Reserve,Pick("SisypheanFist SpiritLongbow GildedSceptre EgyptianFlail"));
                advice="石棺掉落可补备用位。只挑一条附魔链做，不必为了收集齐所有效果停下推进。";
            }
            if(s==2 && flag("DownedDevi"))
            {
                name="戴薇安能量";
                if(route.Job==3)route.Gear(MainHand,"TouhouStaff");
                advice="留好戴薇安能量，进入困难模式后能用它升级跑鞋。优先保留适合当前职业的附魔。";
            }
        }
        else
        {
            if(flag("DownedDevi"))
            {
                route.Gear(Boots,s==3?"ZephyrBoots":"AeolusBoots ZephyrBoots");
                if(s==3)route.Set("NekomiHood NekomiHoodie NekomiLeggings");
            }
            route.Gear(Focus,s==3?Pick("MoltenEnchant NecroEnchant MeteorEnchant SpiderEnchant"):
                s==4?essence:s<=7?late:Pick("SolarEnchant VortexEnchant NebulaEnchant StardustEnchant"));
            route.Gear(Utility,s==3?"CobaltEnchant PalladiumEnchant":s==4?"HallowEnchant":s<8?essence:"TerraForce");
            advice=s==3?"用困难模式矿石和蜘蛛材料起步。若还没收集齐附魔部件，先沿用肉前饰品。":
                "职业精华要消耗徽章、神圣锭和多件武器。先把散件放进待办，再核对工匠作坊与世界限定材料。";
            if(s is 3 or 4 && flag("BanishedBaron") && route.Job<2)
            {
                name="男爵后";
                route.Gear(Reserve,route.Job==0?"TheBaronsTusk":"NavalRustrifle");
            }
            if(s is 4 or 5 && flag("Lifelight"))
            {
                name="游光后";
                route.Gear(Reserve,Pick("EnchantedLifeblade Lightslinger CrystallineCongregation KamikazePixieStaff"));
            }
            if(s is 6 or 7)
            {
                route.Set("GaiaHelmet GaiaPlate GaiaGreaves");
                if(route.Job==0)route.Gear(Focus,"BeetleEnchant");
                advice="盖亚套同时需要甲虫、蘑菇、幽灵与阴森木材料。专精职业可换回单职业套，保留职业精华。";
            }
            if(s==8)
            {
                route.Gear(Focus,Pick("BerserkerSoul SnipersSoul ArchWizardsSoul ConjuristsSoul"));
                route.Gear(Flight,"FlightMasterySoul");
                route.Gear(Defense,"ColossusSoul");
                route.Gear(Boots,"SupersonicSoul");
                advice="优先追踪本职业的灵魂和一个通用之力。高阶合成先查制作站，联动模组可能增加前置条件。";
                if(flag("DownedEridanus"))
                {
                    name="宇宙英灵后";
                    route.Set("EridanusHat EridanusBattleplate EridanusLegwear");
                    advice="核对波江套需要的四柱碎片。喜欢单职业可换回月后套，把材料留给灵魂合成。";
                }
                if(flag("DownedAbom"))
                {
                    name="憎恶后";
                    route.Set("StyxCrown StyxChestplate StyxLeggings");
                    route.Gear(Focus,"UniverseSoul",false);
                    route.Gear(Utility,"TerrariaSoul",false);
                    advice="先用憎恶能量补冥河套，再分别合成宇宙之魂与泰拉之魂。材料链较长，先追踪缺得最少的一条。";
                    if(eternity && flag("DownedMutant"))
                    {
                        name="突变体后";
                        route.Set("MutantMask MutantBody MutantPants");
                        route.Gear(Focus,"EternitySoul",false);
                        // The finished soul subsumes the other souls. Do not ask for those twice.
                        return route.SingleAccessory("法狗 · "+name,"永恒之魂已整合多件前置。这里只列核心饰品，其余位置保留给个人偏好。");
                    }
                }
            }
        }
        return route.Done("法狗 · "+name,advice+(eternity?" 永恒模式下请核对特殊掉落条件。":""));
    }
}
