namespace TerrariaInGameWiki.UI;

// Match shipped advice only. Custom presets, item identities and player notes are never translation sources.
internal static class GuideText
{
    internal static string Show(string source)=>source switch
    {
        "先在地下寻找生命水晶，回地表搭一层战斗平台。准备好后，腐化世界可挑战世界吞噬怪，猩红世界可挑战克苏鲁之脑。击败任意一只即可推进百科阶段。" => WikiUi.T("先在地下寻找生命水晶，回地表搭一层战斗平台。准备好后，腐化世界可挑战世界吞噬怪，猩红世界可挑战克苏鲁之脑。击败任意一只即可推进百科阶段。","Find Life Crystals underground and build a surface arena. Defeat either the Eater of Worlds in the Corruption or the Brain of Cthulhu in the Crimson to advance."),
        "第一次挑战前备一瓶铁皮药水，在开战前饮用以提高防御。" => WikiUi.T("第一次挑战前备一瓶铁皮药水，在开战前饮用以提高防御。","Drink an Ironskin Potion before the fight to improve your defense."),
        "到地牢入口搭好平台。入夜后与老人交谈并选择诅咒，击败骷髅王后即可安全深入地牢。" => WikiUi.T("到地牢入口搭好平台。入夜后与老人交谈并选择诅咒，击败骷髅王后即可安全深入地牢。","Build platforms by the Dungeon. At night, choose Curse when speaking to the Old Man. Defeat Skeletron before entering."),
        "准备一只抓钩，试着从平台下面钩回上层。其他钩爪也可以用。" => WikiUi.T("准备一只抓钩，试着从平台下面钩回上层。其他钩爪也可以用。","Bring a grappling hook and try hooking back up through your platforms."),
        "在地狱接通熔岩池之间的落脚点，为边移动边攻击留出空间。向导存活时，将向导巫毒娃娃投入地狱熔岩即可发起挑战。" => WikiUi.T("在地狱接通熔岩池之间的落脚点，为边移动边攻击留出空间。向导存活时，将向导巫毒娃娃投入地狱熔岩即可发起挑战。","Connect the islands above the lava in the Underworld. Drop a Guide Voodoo Doll into lava there while the Guide is alive."),
        "修整地狱跑道时可带一瓶黑曜石皮药水，穿过熔岩继续施工。" => WikiUi.T("修整地狱跑道时可带一瓶黑曜石皮药水，穿过熔岩继续施工。","An Obsidian Skin Potion helps you continue building through lava."),
        "准备困难模式的矿石、砧与熔炉，再挑一场机械 Boss 战先打。三场挑战可以自行排序，全部击败后去地下丛林寻找花苞。" => WikiUi.T("准备困难模式的矿石、砧与熔炉，再挑一场机械 Boss 战先打。三场挑战可以自行排序，全部击败后去地下丛林寻找花苞。","Prepare Hardmode ores, an anvil and a forge. Defeat the mechanical bosses in any order, then look for a bulb in the Underground Jungle."),
        "找矿时使用洞穴探险药水，让附近的矿脉更容易辨认。" => WikiUi.T("找矿时使用洞穴探险药水，让附近的矿脉更容易辨认。","Use a Spelunker Potion to spot ore veins."),
        "找到花苞后，先在地下丛林清出能绕行的空间，准备好退路再破坏花苞。" => WikiUi.T("找到花苞后，先在地下丛林清出能绕行的空间，准备好退路再破坏花苞。","Clear space for a loop in the Underground Jungle before breaking the bulb. Leave an escape route."),
        "用三王后的镐具采叶绿矿，先炼出叶绿锭，再从它的合成去向挑选装备。" => WikiUi.T("用三王后的镐具采叶绿矿，先炼出叶绿锭，再从它的合成去向挑选装备。","Mine Chlorophyte with a post-mechanical pickaxe. Smelt it into bars and compare the recipes."),
        "用世纪之花掉落的神庙钥匙开门，沿途处理陷阱，抵达祭坛后再使用电池。" => WikiUi.T("用世纪之花掉落的神庙钥匙开门，沿途处理陷阱，抵达祭坛后再使用电池。","Unlock the Temple with the key from Plantera. Clear traps and use a Power Cell at the Altar."),
        "从神庙宝箱或丛林蜥蜴等敌怪处取得一枚电池，带到丛林蜥蜴祭坛。" => WikiUi.T("从神庙宝箱或丛林蜥蜴等敌怪处取得一枚电池，带到丛林蜥蜴祭坛。","Bring a Lihzahrd Power Cell from a Temple chest or enemy to the Altar."),
        "补好药品再回到地牢入口。击败入口处的教徒将引出邪教徒，获胜后世界会进入月亮事件。" => WikiUi.T("补好药品再回到地牢入口。击败入口处的教徒将引出邪教徒，获胜后世界会进入月亮事件。","Restock before returning to the Dungeon. Defeat the cultists outside to summon the Lunatic Cultist and begin the Lunar Events."),
        "为接连到来的战斗补充强效治疗药水，出发前把它放进背包。" => WikiUi.T("为接连到来的战斗补充强效治疗药水，出发前把它放进背包。","Stock up on Greater Healing Potions for the upcoming battles."),
        "突破四座天界柱的护盾并击破柱体。可先留一根柱子，利用已经取得的碎片制作武器、补给，再开始最后一战。" => WikiUi.T("突破四座天界柱的护盾并击破柱体。可先留一根柱子，利用已经取得的碎片制作武器、补给，再开始最后一战。","Break the shields and destroy the four Celestial Pillars. Leave one standing while crafting weapons and restocking."),
        "取得四种天界碎片后，可用它们和强效治疗药水调制超级治疗药水。" => WikiUi.T("取得四种天界碎片后，可用它们和强效治疗药水调制超级治疗药水。","Combine all four fragment types with Greater Healing Potions for Super Healing Potions."),
        "选择一个长期目标。可以再战月亮领主补齐职业掉落，也可以从天顶剑出发，把缺少的前置武器列入画板。" => WikiUi.T("选择一个长期目标。可以再战月亮领主补齐职业掉落，也可以从天顶剑出发，把缺少的前置武器列入画板。","Challenge the Moon Lord again for class drops or use the Zenith tree to plan your missing swords."),
        "把天顶剑加入规划板，展开配方，从自己还缺的一把剑开始收集。" => WikiUi.T("把天顶剑加入规划板，展开配方，从自己还缺的一把剑开始收集。","Add Zenith to the board, expand the recipe and pick one missing sword to collect."),
        "腐化路线。在腐化之地挑战世界吞噬怪，两种邪恶 Boss 任选其一。" => WikiUi.T("腐化路线。在腐化之地挑战世界吞噬怪，两种邪恶 Boss 任选其一。","Corruption route. Fight the Eater of Worlds. Either evil boss counts."),
        "猩红路线。在猩红之地挑战克苏鲁之脑，两种邪恶 Boss 任选其一。" => WikiUi.T("猩红路线。在猩红之地挑战克苏鲁之脑，两种邪恶 Boss 任选其一。","Crimson route. Fight the Brain of Cthulhu. Either evil boss counts."),
        "双子魔眼是一场挑战。两只眼球都击败后才会记入机械三王进度。" => WikiUi.T("双子魔眼是一场挑战。两只眼球都击败后才会记入机械三王进度。","Defeat both Twins to complete this mechanical boss fight."),
        "可重复挑战以补齐职业掉落。" => WikiUi.T("可重复挑战以补齐职业掉落。","Fight again for missing class drops."),
        "可选挑战。打开词条查看召唤条件与专属掉落。" => WikiUi.T("可选挑战。打开词条查看召唤条件与专属掉落。","Optional. See the entry for summoning and unique drops."),
        "打开词条查看召唤条件、战斗阶段与掉落。" => WikiUi.T("打开词条查看召唤条件、战斗阶段与掉落。","See the entry for summoning, phases and drops."),
        "阅读本阶段的相关资料，按需要加入待办。" => WikiUi.T("阅读本阶段的相关资料，按需要加入待办。","Read the related guide or add it to your tasks."),
        "地表收集钨钢碎片，优先换主手。已有更好的原版装备可以沿用。" => WikiUi.T("地表收集钨钢碎片，优先换主手。已有更好的原版装备可以沿用。","Collect Wulfrum Metal Scraps on the surface and upgrade your main weapon first. Keep any better vanilla gear."),
        "先做雪地潜行套，留意潜伏值恢复，再比较连续投掷与潜伏攻击。" => WikiUi.T("先做雪地潜行套，留意潜伏值恢复，再比较连续投掷与潜伏攻击。","Try Snow Ruffian armor. Compare repeated throws with stealth strikes as stealth recovers."),
        "主手配仪式武器，备用位配仪式匕首。先查灵魂和对应矿种。" => WikiUi.T("主手配仪式武器，备用位配仪式匕首。先查灵魂和对应矿种。","Pair a ritual weapon with a ritual dagger. Check the required souls and ores first."),
        "重近战单列。对比挥击间隔和射程，常规近战装备仅作过渡。" => WikiUi.T("重近战单列。对比挥击间隔和射程，常规近战装备仅作过渡。","Compare heavy melee swing times and reach. Use regular melee gear as a fallback."),
        "先查材料与地形来源。缺专属材料时优先使用本世界现成的替代品。" => WikiUi.T("先查材料与地形来源。缺专属材料时优先使用本世界现成的替代品。","Check materials and biome sources first. Use available substitutes if a drop is missing."),
        "原版路线保留在主手，模组装备放在备用位。查清前置条件再投入材料。" => WikiUi.T("原版路线保留在主手，模组装备放在备用位。查清前置条件再投入材料。","Keep the vanilla weapon as your main. Check unlocks before investing in the backup."),
        "按当前阶段给出候选。额外首领、事件和模组专属进度请在词条里核实。" => WikiUi.T("按当前阶段给出候选。额外首领、事件和模组专属进度请在词条里核实。","These are stage suggestions. Check each entry for extra bosses, events and mod progression."),
        _=>WikiUi.BundledHint(source)
    };

    internal static string ModName(string id)=>id switch
    {
        "CalamityMod"=>"Calamity",
        "FargowiltasSouls"=>"Fargo's Souls",
        "ThoriumMod"=>"Thorium",
        "SpiritMod"=>"Spirit",
        "Redemption"=>"Mod of Redemption",
        "Split"=>"Split",
        "Terraria"=>WikiUi.T("原版","Vanilla"),
        _=>id
    };
    internal static string Stock(OutfitPart p)=>p.State switch
    {
        "已装备"=>WikiUi.T("已装备","Equipped"),
        "随身持有"=>WikiUi.T("随身持有","Carried"),
        "在仓库"=>WikiUi.T("在仓库","Stored"),
        "材料已齐"=>WikiUi.T("材料已齐","Materials ready"),
        "核对条件"=>WikiUi.T("核对条件","Check conditions"),
        "库存未核实"=>WikiUi.T("库存未核实","Stock unknown"),
        "可查掉落"=>WikiUi.T("可查掉落","Drops"),
        "查看来源"=>WikiUi.T("查看来源","Sources"),
        _ when p.Choice.Missing==1=>WikiUi.T("缺 1 件材料","Missing 1 material"),
        _=>WikiUi.Format("缺 {0} 件材料","Missing {0} materials",p.Choice.Missing??0)
    };
}
