namespace TerrariaInGameWiki;

internal static partial class OfflineModGuide
{
    private static void RegisterFargo()
    {
        Home(Souls,"法狗之魂 · 从魔石到永恒之魂","想试新饰品，先从铜魔石入手。准备做永恒之魂，就沿泰拉之魂往下查，看看哪些旧装备值得留下。",
            "CopperEnchant,TerraForce,EternitySoul");
        Register(Souls,"""
        EternitySoul|永恒之魂|先做本职业的魂，再攒各系魔石。寰宇管输出，维度管生存和移动，泰拉汇集各系之力。最后还要大师之魂和永恒能量。|永恒魂,法狗魂,永恒之魂石|UniverseSoul,DimensionSoul,TerrariaSoul
        UniverseSoul|寰宇之魂|从主玩职业开始，分别完成近战、远程、魔法、召唤四条路线。合并时还要用到憎恶能量。|宇宙之魂,全职业魂|BerserkerSoul,SnipersSoul,EternitySoul
        BerserkerSoul|狂战士之魂|寰宇之魂的近战分支。先对照配方找已有的近战饰品，主玩近战可以先做这一支。|战士魂,近战魂|UniverseSoul,ArchWizardsSoul
        SnipersSoul|神枪手之魂|寰宇之魂的远程分支。先按配方收集射手装备，再考虑其他三个职业。|射手魂,远程魂|UniverseSoul,ConjuristsSoul
        ArchWizardsSoul|巫师之魂|寰宇之魂的魔法分支。先从正在用的法师饰品查起，避免把合成材料卖掉。|法师魂,魔法魂|UniverseSoul,ConjuristsSoul
        ConjuristsSoul|召唤之魂|寰宇之魂的召唤分支。主玩召唤师可以把这件单独放到规划板上。|召唤师之魂,召唤魂|UniverseSoul,ArchWizardsSoul
        DimensionSoul|维度之魂|按需求分开做。跑图先看超音速和飞行大师，容易阵亡先看巨像，钓鱼和建造也各有一条路线。|次元之魂|ColossusSoul,SupersonicSoul,FlightMasterySoul
        ColossusSoul|巨像之魂|维度之魂的生存分支。打 Boss 容易被连续命中时，先对照这条路线挑防御饰品。|坦克魂|DimensionSoul
        SupersonicSoul|超音速之魂|先查跑鞋的升级路线。想长时间在空中移动，可以接着对照飞行大师之魂。|跑鞋魂,移速魂|DimensionSoul,FlightMasterySoul
        FlightMasterySoul|飞行大师之魂|维度之魂的空中移动分支。换翅膀前先看旧翅膀还能参与哪些合成。|飞行魂|DimensionSoul
        TrawlerSoul|捕鱼之魂|维度之魂的钓鱼分支。做渔夫任务拿到的配件先对照清单，避免重复刷取。|钓鱼魂,渔夫魂|DimensionSoul,WorldShaperSoul
        WorldShaperSoul|铸世者之魂|维度之魂的建造分支。整理箱子时把建筑工具和采掘装备放在一起，方便核对。|建筑魂|DimensionSoul,TrawlerSoul
        MasochistSoul|大师之魂|需要多件抗性饰品，以及戴薇安和憎恶的能量。先按合成树查缺的饰品，再决定挑战谁。|受虐之魂,受虐魂|DeviatingEnergy,AbomEnergy,EternitySoul
        TerrariaSoul|泰拉之魂|需要集齐九种力和憎恶能量。先从木材、基础矿物两组开始，进入困难模式后再补大地之力。|泰拉魂,泰拉瑞亚之魂|TimberForce,TerraForce,EarthForce
        TimberForce|森林之力|需要多种木材对应的魔石。探索雪原、沙漠和丛林时顺路收集不同的木材。|木之力|WoodEnchant,TerrariaSoul
        TerraForce|泰拉之力|这一步要凑齐铜、锡、铁、铅、银、钨和黑曜石魔石。同一档矿物的两种魔石都要，先找缺的那一种。|泰拉力|CopperEnchant,IronEnchant,TerrariaSoul
        EarthForce|大地之力|从钴和钯金到精金和钛金，每一档都要两种魔石。多余矿锭留着，先核对另一种矿的来源。||TerrariaSoul,TerraForce
        NatureForce|自然之力|记得留下猩红、雨云和冰霜等装备。这条路线后面还会用到叶绿与蘑菇魔石。||TerrariaSoul
        LifeForce|生命之力|从仙人掌和南瓜开始，后续要用到蜜蜂、蜘蛛、乌龟和甲虫魔石。||TerrariaSoul
        DeathForce|死亡之力|暗影和远古暗影各有对应的魔石。合成前先分清两套装备。||TerrariaSoul
        SpiritForce|心灵之力|会用到神圣与远古神圣两种魔石，制作前先看各自消耗的材料。||TerrariaSoul
        WillForce|意志之力|金魔石和铂金魔石都要留。后续还会用到撒旦军团相关的护甲。||TerrariaSoul
        CosmoForce|宇宙之力|检查四套天界装备对应的魔石。流星和巫师魔石也别漏掉。||TerrariaSoul
        WoodEnchant|木魔石|先试着做一枚木魔石，熟悉从套装到饰品的合成方式。后续还能合成森林之力。|木附魔|TimberForce
        CopperEnchant|铜魔石|开局别卖铜短剑。把它和铜套、火花魔棒、霹雳法杖留好。做出来后靠暴击触发连锁闪电，打潮湿的敌人也有机会触发。|铜附魔,铜套附魔|TerraForce,TinEnchant
        TinEnchant|锡魔石|靠连续暴击逐步叠高暴击率，受伤会重置加成。想保持效果就优先走位。|锡附魔|TerraForce,CopperEnchant
        IronEnchant|铁魔石|放在背包就能扩大拾取范围。想在拾取后获得短暂减伤，需要装备在饰品栏。|铁附魔|TerraForce,LeadEnchant
        LeadEnchant|铅魔石|适合对付成群的敌人。先攻击聚在一起的目标，让铅中毒扩散。|铅附魔|TerraForce
        SilverEnchant|银魔石|擅长格挡时更好用。完美招架后有短暂的输出机会，把重击留到这时。|银附魔|TerraForce
        TungstenEnchant|钨魔石|近战和鞭子可用它扩大攻击范围，其他武器则留意命中产生的冲击波。|钨附魔|TerraForce
        ObsidianEnchant|黑曜石魔石|准备去地狱时很实用，可以在熔岩中正常移动，合成泰拉之力时还会用到。|黑曜石附魔|TerraForce
        EternityAdvisor|永恒顾问|玩永恒模式时可按进度查看 Boss 配装建议。建议可能落后于版本，缺装备时再核对当前配方。|永恒模式配装|DevianttStarterBag
        DevianttStarterBag|戴薇安的礼物|在背包里右键打开，先看看有哪些开局装备，再决定需要自己做什么。|开局礼包,新手包|EternityAdvisor
        MutantsPact|突变体契约|永久增加一个专用饰品栏，只能放魔石、精华、力或魂。普通饰品放不进去时先确认类型。|额外饰品栏|CopperEnchant,TerraForce
        !TrojanSquirrel|特洛伊松鼠|先查看松鼠盾徽的配方。找掉落时，专家模式还要看宝藏袋。|木马松鼠|SquirrelCoatofArms,TrojanSquirrelBag
        SquirrelCoatofArms|松鼠盾徽|制作时需要松鼠。带捕虫网抓一只，和工坊木板一同备好。||!TrojanSquirrel
        TrojanSquirrelBag|宝藏袋（特洛伊松鼠）
        !CursedCoffin|咒缚灵棺|第一次挑战要先找到暗室。击败过它以后，才可以用诅咒工艺品再次召唤。|诅咒棺材|CursedArtifact,InstaCoffinChamber
        CursedArtifact|诅咒工艺品|用来再次挑战咒缚灵棺。第一次挑战时用不了，先去找暗室。||!CursedCoffin
        InstaCoffinChamber|速建暗室|在光标处建造咒缚灵棺的暗室。旧暗室会失效，先决定好场地再使用。||!CursedCoffin
        !BanishedBaron|放逐遗爵|想查专家模式下的奖励，可以直接打开宝藏袋，查看能开出哪些物品。|流放男爵|BanishedBaronBag
        BanishedBaronBag|宝藏袋（放逐遗爵）
        !Lifelight|飘渺游光|查战利品时先选对应的难度。找不到想要的物品，可以接着看宝藏袋。|生命之光|LifelightBag
        LifelightBag|宝藏袋（飘渺游光）
        SigilOfChampions|唤灵魔符|先右键预览当前会召唤谁。时间和所在区域会改变目标，想找宇宙英灵就去太空。|英灵召唤物|!CosmosChampion
        !CosmosChampion|厄里达诺斯，宇宙英灵|带唤灵魔符去太空，先右键确认目标再召唤。|宇宙冠军,宇宙英灵|SigilOfChampions
        DevisCurse|戴薇安的诅咒|召唤戴薇安进行挑战。若想收集戴薇安能量，可以从这里开始。|戴薇安召唤物|!DeviBoss,DeviatingEnergy
        !DeviBoss|戴薇安|这里记录的是战斗形态。准备好场地后，用戴薇安的诅咒发起挑战。||DevisCurse,DeviatingEnergy
        DeviatingEnergy|戴薇安能量|做大师之魂时要用，挑战戴薇安后记得留一份。||!DeviBoss,MasochistSoul
        AbomsCurse|憎恶诅咒|到地表使用。想合成多种魂时，可以先查各自需要多少憎恶能量。|憎恶召唤物|!AbomBoss,AbomEnergy
        !AbomBoss|憎恶|战斗形态。在地表使用憎恶诅咒发起挑战，击败后留好憎恶能量。||AbomsCurse,AbomEnergy
        AbomEnergy|憎恶能量|多种高级魂都要用。先决定做哪一支，再按对应配方备料。||!AbomBoss,UniverseSoul,DimensionSoul
        MutantsCurse|突变体的诅咒|在地表使用，召唤突变体。准备做永恒之魂时，可从这里追查永恒能量。|突变体召唤物|!MutantBoss,EternalEnergy
        !MutantBoss|突变体|这里是可挑战的 Boss。使用突变体的诅咒开战，击败后留好永恒能量。|突变体Boss|MutantsCurse,EternalEnergy
        EternalEnergy|永恒能量|由突变体掉落。已经有了四种魂却还做不出永恒之魂时，先查这种材料。||!MutantBoss,EternitySoul
        """);
        Home(Mutant,"法狗突变体 · 先把家和场地建好","快速房屋给居民落脚，迷你速建平台用来搭战斗场地。想再次挑战 Boss，可以去找突变体看召唤物。",
            "AutoHouse,MiniInstaBridge,!Mutant");
        Register(Mutant,"""
        !Mutant|突变体|想再次挑战打过的 Boss，先看看这位城镇居民的商店。找战斗形态时切换到法狗之魂。|法狗商人,Boss商人|SuspiciousSkull,CultistSummon
        !Abominationn|憎恶|想再次挑战事件时，先找这位居民看看商店里已经解锁了哪些物品。|事件商人|PillarSummon
        !Deviantt|戴薇安|寻找稀有敌人的相关物品时可以先看她的商店，留意解锁条件。|稀有怪商人|SuspiciousLookingChest
        !LumberJack|伐木工|建家缺木材时来看看，先核对商店里能买到哪几种。|木材商人|AutoHouse
        SuspiciousSkull|可疑头骨|刷骷髅王请等到晚上再用，可以保住服装商。白天用会叫来地牢守卫，别在家里试。|骷髅王召唤物,骷髅头|!Mutant
        SuspiciousLookingScythe|可疑的镰刀|夜间召唤南瓜王。准备好场地，入夜后再用。|南瓜王召唤物
        SuspiciousLookingChest|可疑的箱子|在雪原会召唤冰雪宝箱怪。只想找普通宝箱怪时，先离开雪地。|宝箱怪召唤物
        SuspiciousLookingLure|可疑的鱼饵|血月时当鱼饵用来钓特定敌人。下竿前清理池边，留出战斗空间。|血月钓鱼
        CultistSummon|拜月教徒的遗物|用来再战拜月教邪教徒。已打过后想直接挑战天界柱，改查异界之门。|教徒召唤物|PillarSummon
        PillarSummon|异界之门|直接召唤天界柱。需要四柱碎片时，可先看看是否已具备制作条件。|四柱召唤物|CultistSummon
        PinkSlimeCrown|迷之粉色王冠|提高粉史莱姆的出现频率。要收集粉凝胶时，可以先准备这个。|粉史莱姆
        AutoHouse|快速房屋|先在平整空地试建一间。建好后检查住房是否合格，别让新房盖住常用通道。|一键建房,自动房屋|!LumberJack
        MiniInstaBridge|迷你速建平台|给 Boss 战搭第一层平台时，先用短桥确认高度。清掉挡路的实心方块，桥才能继续延伸。|小平台,一键搭平台|InstaBridge
        InstaBridge|速建平台|适合搭长桥。先检查光标左右的路线，遇到实心方块会停止。只搭小场地可改用迷你版。|一键平台,自动平台|MiniInstaBridge
        Instavator|地狱直通车|会直接挖开下方地形，挖掘能力取决于手里的镐。先避开房屋和重要建筑，再选择竖井起点。|地狱电梯,一键地狱|HalfInstavator
        HalfInstavator|半程地狱直通车|只需要通往地下的竖井时用这个。投放前也要检查下方建筑。|半程电梯|Instavator
        Omnistation,Omnistation2|万能增益站|可以重复使用。把它放在战斗区域常经过的位置，开战前先补好增益。|全增益站,万能buff站|MiniInstaBridge
        LuminiteOmniforge|夜明万能熔炉|集中多种高级制作站的用途。合不出来时，先核对配方是否还需要液体或特殊环境。|万能制作站
        """);
    }
}
