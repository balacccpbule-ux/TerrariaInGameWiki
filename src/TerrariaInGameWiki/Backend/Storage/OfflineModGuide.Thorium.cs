namespace TerrariaInGameWiki;

internal static partial class OfflineModGuide
{
    private static void RegisterThorium()
    {
        Home(Thorium,"瑟银 · 选个起点","想打第一个 Boss，先做信号枪和专用弹药。想试新职业，吟游诗人从灵感入手，牧师先看净化碎片。",
            "GrandFlareGun,InspirationFragment,PurifiedShards");
        Register(Thorium,"""
        ShootingStarFragment|流星碎片||流影掠星碎片
        BronzeAlloyFragments|青铜合金碎片
        GraniteEnergyCore|花岗岩能源核心
        CelestialFragment|天界碎片
        UnholyShards|不洁碎晶|想走牧师路线，可以把不洁碎晶做成净化碎片，再查十字架和治疗法杖。||PurifiedShards,ClericsCross
        SolarPebble|太阳石砾|吟游诗人制作灵感水晶时会用到。先检查灵感上限是否已经升到了 30。||InspirationCrystalNew,InspirationShard
        SoulofPlight|困境之魂
        StrangeAlienTech|外星科技||奇怪的外星人科技
        WhiteDwarfFragment|白矮星碎片
        !BlizzardBat|暴雪蝙蝠
        !FrostBurnt,!FrostBurntFlayer|冰焰行者
        !SnowElemental|雪元素
        !SnowyOwl|雪鸮
        !AquaticHallucination|虚影潜游者
        !LifeCrystalMimic|生命水晶宝箱怪
        GrandFlareGun|辉耀信号枪|白天去沙漠，带上风暴信号弹，朝天空开枪召唤惊雷王鹰。枪和弹药都要鸟爪，记得一起留。|大信号枪,巨型信号枪,雷鸟召唤物|StormFlare,Talon,!TheGrandThunderBird
        StormFlare|风暴信号弹|辉耀信号枪的专用弹药。白天在沙漠开战，前一晚记得捡坠落之星。|风暴照明弹|GrandFlareGun,Talon,!TheGrandThunderBird
        Talon|鸟爪|去沙漠找秃鹰。想挑战惊雷王鹰，先给信号枪和弹药各留一份材料。|鹰爪|GrandFlareGun,StormFlare
        !TheGrandThunderBird|惊雷王鹰|在白天的沙漠用辉耀信号枪发射风暴信号弹。没反应时先检查弹药、时间和所在区域。|大雷鸟,雷鸟,雷鹰|GrandFlareGun,StormFlare
        JellyfishResonator|水母共振器|白天到海边使用。先在岸边留好移动空间，再召唤水母皇后。|水母召唤物|!QueenJellyfish
        !QueenJellyfish|水母皇后|备好水母共振器，白天去海滩。想重复挑战可以把共振器的材料加入待办。|水母女王|JellyfishResonator
        AncientBlade|上古之剑|需要进入大理石洞才能召唤英灵遗骸。注意和花岗岩洞区分。|远古之刃|!BuriedChampion,UnstableCore
        !BuriedChampion|英灵遗骸|带上上古之剑，在地下寻找浅色的大理石洞。|埋葬的勇士|AncientBlade
        UnstableCore|不稳定核心|在花岗岩洞使用，召唤花岗岩流能风暴。若身处大理石洞，改查上古之剑。||!GraniteEnergyStorm,AncientBlade
        !GraniteEnergyStorm|花岗岩流能风暴|在花岗岩洞内使用不稳定核心。召唤失败时往洞内走几步再试。|花岗岩风暴|UnstableCore
        !Viscount|蝙蝠子爵|探索地下时留意鲜血祭坛。准备挑战前，先清出能上下移动的空间。|子爵|BloodAltar
        BloodAltar|鲜血祭坛|在地下找到祭坛后先记下位置，准备好补给再回来挑战蝙蝠子爵。||!Viscount
        StarCaller|星空召唤器|到高空发出信号。站在地面上使用无法召来星际监察者。||!StarScouter
        !StarScouter|星际监察者|带上星空召唤器到高空。先搭落脚点，打起来就不怕摔下去。|星际侦察者|StarCaller
        StriderTear|极地之泪|等下雨时去雪原，确认出现暴风雪再用。平时站在雪地里无法召唤。||!BoreanStrider
        !BoreanStrider,!BoreanStriderPopped|极地遁蛛|暴风雪期间使用极地之泪。出发前先把召唤物备好，以免错过天气。|极地蜘蛛|StriderTear
        VoidLens|虚空透镜|到世界底部的地狱使用，召唤堕落注视者。||!FallenBeholder
        !FallenBeholder,!FallenBeholder2|堕落注视者|需要在地狱使用虚空透镜。开战前清理会挡路的建筑，注意熔岩。|堕落观测者|VoidLens
        AbyssalShadow2|深渊之影|在瑟银的深海区域使用。若无反应，先确认已经离开普通海滩、进入深海。||!ForgottenOne
        !ForgottenOne,!ForgottenOneCracked,!ForgottenOneReleased|遗忘之主|带上深渊之影前往深海。出发前先解决水下呼吸和移动问题。|被遗忘者|AbyssalShadow2
        DoomSayersCoin|末日预言者的硬币|夜间使用，迎战原初之灵。下方三个入口可以分别查看各个敌人的数据。|末日硬币,三神召唤物|!Aquaius,!SlagFury,!Omnicide
        !Aquaius|永劫狂潮·潮汐之灵|原初之灵之一。夜间使用末日预言者的硬币，查另一阶段可看噬梦者。|水神,原初之灵|DoomSayersCoin,!DreamEater
        !SlagFury|原初烈火·戮焰之灵|原初之灵之一。夜间使用末日预言者的硬币。|火神,原初之灵|DoomSayersCoin,!DreamEater
        !Omnicide|噬元凶灾·毁灭之灵|原初之灵之一。夜间使用末日预言者的硬币。|原初之灵|DoomSayersCoin,!DreamEater
        !DreamEater|噬梦者|原初之灵战斗中的敌人。想从头挑战，先查看末日预言者的硬币。|食梦者|DoomSayersCoin
        !Lich,!LichHeadless|巫妖|查战利品时，记得把宝藏袋里能开出的物品也算进去。||LichTreasureBag
        BoreanStriderTreasureBag|宝藏袋（极地遁蛛）
        BuriedChampionTreasureBag|宝藏袋（英灵遗骸）
        FallenBeholderTreasureBag|宝藏袋（堕落注视者）
        ForgottenOneTreasureBag|宝藏袋（遗忘之主）
        GraniteEnergyStormTreasureBag|宝藏袋（花岗岩流能风暴）
        QueenJellyfishTreasureBag|宝藏袋（水母皇后）
        StarScouterTreasureBag|宝藏袋（星际监察者）
        TheGrandThunderBirdTreasureBag|宝藏袋（惊雷王鹰）
        ThePrimordialsTreasureBag|宝藏袋（原初之灵）
        ViscountTreasureBag|宝藏袋（蝙蝠子爵）
        LichTreasureBag|宝藏袋（巫妖）
        !BossDummy|Boss 假人|用于测试输出。查正常挑战路线时可以跳过它。
        ThoriumOre|瑟银矿|留些原矿做瑟银砧，余下再炼成锭。如果全熔了，做砧时还得回去挖。|瑟银矿石|ThoriumAnvil,ThoriumBar
        ThoriumAnvil|瑟银砧|用瑟银原矿搭配铁砧或铅砧制作。放在家里还能兼作工作台。|瑟银铁砧|ThoriumOre,ThoriumBar
        ThoriumBar|瑟银锭|先留出制作瑟银砧的原矿，再把剩下的矿熔成锭。想玩吟游诗人，可以拿锭和坠落之星做灵感碎片。|瑟银条|ThoriumOre,ThoriumAnvil,InspirationFragment
        ThoriumPax|瑟银镐斧
        ThoriumBlade|瑟银长刃
        ThoriumDagger|瑟银短匕
        ThoriumShield|瑟银盾|提供能自行恢复的护盾。想加强生存能力，可以先查制作这面盾需要多少瑟银锭。||ThoriumBar
        ThoriumWand|瑟银魔杖
        ThoriumMail|瑟银胸甲
        ThoriumRevolver|瑟银转轮枪
        SoulForge|锻魂炉|把精金熔炉或钛金熔炉升级成制作站。机械 Boss 的三种魂都要用，打完记得各留一些。|灵魂熔炉|TerrariumCore
        TerrariumCore|元素核心|需要跨阶段收集多种金属锭。先看合成树里缺哪种，早期矿锭也值得留。|界元核心|SoulForge,TerrariumWings
        TerrariumWings|元素之翼
        ValadiumChunk|虚金矿
        ValadiumIngot|虚金锭
        Flute|长笛|吟游诗人的入门乐器，笛音会轻微追踪敌人。吹几下就停了？先看灵感槽，做灵感碎片可以提高上限。|笛子,吟游诗人,乐师|InspirationFragment,InspirationGem,BardEmblem
        WoodenWhistle|木哨子|想试试吟游诗人，可以先做一件简单乐器，观察演奏时的灵感消耗和增益。|吟游诗人|InspirationFragment,Flute
        YewWood|紫衫木||紫杉木
        YewWoodLute|紫衫木琵琶||紫杉木琵琶,琉特琴
        BardEmblem|颂歌徽章|提高乐器的交响伤害。如果演奏总是中断，优先提升灵感上限或回复速度。|吟游诗人徽章,乐师徽章|InspirationFragment,InspirationGem
        InspirationFragment|灵感碎片|吟游诗人先做这个。每次使用增加 1 点灵感上限，达到 20 后改用灵感碎块。升级还要用碎片，别急着卖。|吟游诗人,乐师,灵感上限|ThoriumBar,InspirationShard,InspirationGem
        InspirationShard|灵感碎块|把灵感上限继续提升到 30。用灵感碎片搭配光明之魂和暗影之魂制作。|灵感上限|InspirationFragment,InspirationCrystalNew
        InspirationCrystalNew|灵感水晶|把灵感上限继续提升到 40。制作仍要用最初的灵感碎片。|灵感上限|InspirationFragment,InspirationGem
        InspirationGem|灵感宝石|永久加快灵感回复。上限够用、两次演奏之间却要等很久时，可以先找它。|灵感恢复|InspirationFragment
        LifeQuartz|生命石英|缺这种材料时先查生命水晶的转换配方。生命值还低的话，优先给自己提升上限。||LifeQuartzShield,LifeQuartzClaymore
        LifeQuartzShield|生命石英盾
        LifeQuartzClaymore|生命石英刃
        PurifiedShards|净化碎片|想试牧师，先用碎片和木材做牧师十字架练手。想给队友回血，再查有治疗效果的法杖。|牧师,治疗师|ClericsCross,HolyStaff,LifePulseStaff
        ClericsCross|牧师十字架|沿水平方向投出，会飞回来。站到敌人同一高度，更容易让去程和回程都命中。|牧师,治疗师|PurifiedShards,ClericEmblem
        ClericEmblem|救赎徽章|牧师用来提高光辉伤害和治疗量的饰品。组队时可以搭配光井或生命波动，给队友持续回血。|牧师徽章,治疗师徽章|HolyStaff,LifePulseStaff
        HolyStaff|圣辉法杖|在光标处放置治疗光井。把它放在队友反复经过的地方，换位置时记得提醒队友。|牧师,治疗法杖|PurifiedShards,LifePulseStaff
        LifePulseStaff|生命波动|在光标处放下周期性治疗的区域，队友要站在范围内。适合守点或在竞技场中段补血。|群体治疗,牧师|HolyStaff,ClericEmblem
        Altar|祭坛|与祭坛互动可以提高治疗加成。打 Boss 前可以先在家里准备好。|治疗祭坛|ClericEmblem
        """);
    }
}
