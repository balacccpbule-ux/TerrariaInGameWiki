namespace TerrariaInGameWiki;

internal sealed record StageDefinition(string Heading, string Summary, string Guide, int[] Milestones,
    int[] OptionalBosses, int PreparationItem, string PreparationAdvice);

internal static class StageCatalog
{
    internal static readonly IReadOnlyDictionary<ProgressionStageId, StageDefinition> Stages =
        new Dictionary<ProgressionStageId, StageDefinition>
    {
        [ProgressionStageId.PreBoss] = new("Boss 前",
            "先在地下寻找生命水晶，回地表搭一层战斗平台。准备好后，腐化世界可挑战世界吞噬怪，猩红世界可挑战克苏鲁之脑。击败任意一只即可推进百科阶段。",
            "指南:入门", [13, 266], [4, 50], 292, "第一次挑战前备一瓶铁皮药水，在开战前饮用以提高防御。"),
        [ProgressionStageId.PreSkeletron] = new("骷髅王前",
            "到地牢入口搭好平台。入夜后与老人交谈并选择诅咒，击败骷髅王后即可安全深入地牢。",
            "地牢", [35], [222, 13, 266], 84, "准备一只抓钩，试着从平台下面钩回上层。其他钩爪也可以用。"),
        [ProgressionStageId.PreWallOfFlesh] = new("血肉墙前",
            "在地狱接通熔岩池之间的落脚点，为边移动边攻击留出空间。向导存活时，将向导巫毒娃娃投入地狱熔岩即可发起挑战。",
            "地狱", [113], [], 288, "修整地狱跑道时可带一瓶黑曜石皮药水，穿过熔岩继续施工。"),
        [ProgressionStageId.PreMechBosses] = new("机械 Boss 前",
            "准备困难模式的矿石、砧与熔炉，再挑一场机械 Boss 战先打。三场挑战可以自行排序，全部击败后去地下丛林寻找花苞。",
            "指南:困难模式入门", [134, 125, 127], [657], 296, "找矿时使用洞穴探险药水，让附近的矿脉更容易辨认。"),
        [ProgressionStageId.PrePlantera] = new("世纪之花前",
            "找到花苞后，先在地下丛林清出能绕行的空间，准备好退路再破坏花苞。",
            "叶绿锭", [262], [], 1006, "用三王后的镐具采叶绿矿，先炼出叶绿锭，再从它的合成去向挑选装备。"),
        [ProgressionStageId.PreGolem] = new("石巨人前",
            "用世纪之花掉落的神庙钥匙开门，沿途处理陷阱，抵达祭坛后再使用电池。",
            "丛林神庙", [245], [], 1293, "从神庙宝箱或丛林蜥蜴等敌怪处取得一枚电池，带到丛林蜥蜴祭坛。"),
        [ProgressionStageId.PreCultist] = new("拜月教邪教徒前",
            "补好药品再回到地牢入口。击败入口处的教徒将引出邪教徒，获胜后世界会进入月亮事件。",
            "地牢", [439], [370, 636], 499, "为接连到来的战斗补充强效治疗药水，出发前把它放进背包。"),
        [ProgressionStageId.PreMoonLord] = new("月亮领主前",
            "突破四座天界柱的护盾并击破柱体。可先留一根柱子，利用已经取得的碎片制作武器、补给，再开始最后一战。",
            "月亮事件", [398], [], 3544, "取得四种天界碎片后，可用它们和强效治疗药水调制超级治疗药水。"),
        [ProgressionStageId.Endgame] = new("游戏末期",
            "选择一个长期目标。可以再战月亮领主补齐职业掉落，也可以从天顶剑出发，把缺少的前置武器列入画板。",
            "指南:制作天顶剑", [], [398], 4956, "把天顶剑加入规划板，展开配方，从自己还缺的一把剑开始收集。")
    };
}
