namespace TerrariaInGameWiki;

// Player-authored annotations use the same typed mod identity as the lexicon.
// Looking something up never creates an entry or enables a missing dependency.
internal static partial class OfflineModGuide
{
    internal const string Calamity="CalamityMod", Souls="FargowiltasSouls", Mutant="Fargowiltas", Thorium="ThoriumMod";
    internal sealed record Note(string Name,string Text,string[] Aliases,string[] Links);
    internal sealed record Intro(string Title,string Text,string[] Links);
    private static readonly Dictionary<string,Note> Notes=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,Intro> Starts=new(StringComparer.Ordinal);
    internal static bool Supports(string mod)=>mod is Calamity or Classic or Souls or Mutant or Thorium;
    internal static Intro? Start(string mod)=>Starts.GetValueOrDefault(mod);
    internal static Note? Find(WikiEntry e)=>Supports(e.SourceMod) &&
        e.Id.StartsWith((e.Kind switch {WikiEntryKind.Item=>"item:", WikiEntryKind.Npc or WikiEntryKind.Boss=>"npc:",_=>"?"})+e.SourceMod+"/",StringComparison.Ordinal)
        ? Notes.GetValueOrDefault(e.Id):null;
    internal static IEnumerable<string> Keys=>Notes.Keys;
    internal static string Id(string mod,string key)=>(key.StartsWith('!')?"npc:":"item:")+mod+"/"+key.TrimStart('!');

    static OfflineModGuide()
    {
        RegisterCalamity();
        RegisterClassic();
        RegisterThorium();
        RegisterFargo();
    }

    private static string[] Split(string s)=>s.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    private static string[] Links(string mod,string s)=>Split(s).Select(key=>Id(mod,key)).ToArray();
    private static void Home(string mod,string title,string text,string links)=>Starts.Add(mod,new(title,text,Links(mod,links)));
    // key | short Chinese name | field note | alternate search terms | nearby entries
    private static void Register(string mod,string rows)
    {
        foreach(string line in rows.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields=line.Split('|',StringSplitOptions.TrimEntries);
            var note=new Note(fields[1],fields.ElementAtOrDefault(2)??"",Split(fields.ElementAtOrDefault(3)??""),
                Links(mod,fields.ElementAtOrDefault(4)??""));
            foreach(string key in Split(fields[0]))Notes.Add(Id(mod,key),note);
        }
    }

    // Resolve against raw data so switching display language never changes the suggested route.
    private static readonly Note Rogue=new("","盗贼武器。穿齐提供潜行值的套装，等潜行槽蓄满再攻击，比较潜伏攻击与普通攻击的区别。",[],
        Links(Calamity,"RogueEmblem,VictideHeadRogue,StatigelHeadRogue"));
    private static readonly Note Bard=new("","吟游诗人乐器。留意灵感值和演奏提供的增益，换用不同乐器时可对照增益类型。",[],
        Links(Thorium,"InspirationFragment,InspirationGem,BardEmblem"));
    private static readonly Note Healer=new("","牧师系装备。光辉伤害影响攻击，治疗加成另算。找治疗手段时，先看说明里有没有回复效果。",[],
        Links(Thorium,"ClericEmblem,HolyStaff,LifePulseStaff"));
    internal static Note? Guide(WikiEntry entry)
    {
        if(Find(entry) is {Text.Length:>0} note)return note;
        var item=entry.RuntimeData?.Item;
        if(item==null || entry.Kind!=WikiEntryKind.Item)return null;
        return (entry.SourceMod,item.DamageType.Trim()) switch {
            (Calamity,"rogue damage" or "盗贼伤害")=>Rogue,
            (Thorium,"symphonic damage" or "交响伤害")=>Bard,
            (Thorium,"radiant damage" or "光辉伤害")=>Healer,
            _=>null
        };
    }

    private static string? Percent(string text)
    {
        int end=text.IndexOf("% ",StringComparison.Ordinal);
        if(end is <1 or >4 || text.AsSpan(0,end).IndexOfAnyExceptInRange('0','9')>=0)return null;
        string value=text[..(end+1)];
        return text[(end+2)..] switch {
            "increased movement speed"=>"移动速度提高 "+value,
            "increased movement and jump speed"=>"移动和跳跃速度提高 "+value,
            "increased symphonic damage"=>"交响伤害提高 "+value,
            "increased radiant damage"=>"光辉伤害提高 "+value,
            "increased rogue damage"=>"盗贼伤害提高 "+value,
            "increased throwing damage"=>"投掷伤害提高 "+value,
            "increased damage"=>"伤害提高 "+value,
            "increased damage resistance"=>"伤害减免提高 "+value,
            "increased symphonic critical strike chance"=>"交响暴击率提高 "+value,
            "increased radiant critical strike chance"=>"光辉暴击率提高 "+value,
            "increased symphonic playing speed"=>"演奏速度提高 "+value,
            "decreased non-radiant damage"=>"非光辉伤害降低 "+value,
            "decreased non-magic damage"=>"非魔法伤害降低 "+value,
            "chance to save ammo"=>"有 "+value+" 的概率不消耗弹药",
            _=>null
        };
    }
    // Only match known whole fields. A changed condition, unknown markup or
    // extra qualifier should remain readable in the original language.
    internal static string? Field(string mod,string text)
    {
        if(mod is not (Calamity or Classic or Thorium))return null;
        if(mod==Classic){
            string? match=text.Trim().TrimEnd('.') switch {
                "Fires different homing projectiles based on what biome you're in"=>"根据所在生物群落发射不同的追踪弹。",
                "Upon hitting an enemy you are granted a buff based on what biome you're in"=>"命中敌人时，根据所在生物群落获得增益。",
                "Projectiles also change based on moon events"=>"月亮事件也会改变发射的弹体。",
                _=>null
            };
            if(match!=null)return match;
        }
        return text.Trim() switch {
            "rogue damage"=>"盗贼伤害","true melee damage"=>"真近战伤害","average damage"=>"平均伤害",
            "all-class damage"=>"全职业伤害","melee/ranged damage"=>"近战 / 远程伤害",
            "symphonic damage"=>"交响伤害","radiant damage"=>"光辉伤害","true damage"=>"真实伤害",
            "Not consumable"=>"使用后不消耗","Counts as a water source"=>"可用作水源",
            "Uses gel for ammo"=>"消耗凝胶作为弹药","Grants immunity to knockback"=>"免疫击退",
            "Infinite throw duration"=>"投掷持续时间无限",
            "Summons the Desert Scourge when used in the Desert"=>"在沙漠中使用可召唤荒漠灾虫",
            "Enrages outside the Desert"=>"离开沙漠后会狂暴",
            "'The Scourge seeks for another meal.'"=>"「灾虫又在觅食了。」",
            "Summons the Hive Mind when used in the Corruption"=>"在腐化之地召唤腐巢意志",
            "Despawns outside the Corruption"=>"离开腐化之地后会消失",
            "Summons the Perforator Hive when used in the Crimson"=>"在猩红之地召唤血肉宿主",
            "Despawns outside the Crimson"=>"离开猩红之地后会消失",
            "Summons Crabulon when used in the Underground Mushroom biome"=>"在地下蘑菇生物群落召唤菌生蟹",
            "Summons the Slime God"=>"召唤史莱姆之神",
            "Summons the Aquatic Scourge when used in the Sulphurous Sea"=>"在硫磺海召唤渊海灾虫",
            "Enrages outside the Sulphurous Sea"=>"离开硫磺海后会狂暴",
            "Summons the Calamitas Clone"=>"召唤灾厄之影",
            "Summons the Brimstone Elemental when used in the Brimstone Crags"=>"在硫磺火崖召唤硫磺火元素",
            "Enrages outside the Brimstone Crags"=>"离开硫磺火崖后会狂暴",
            "Summons Astrum Aureus when used in the Astral Infection"=>"在星辉瘟疫区召唤白金星舰",
            "Summons the Plaguebringer Goliath when used in the Jungle"=>"在丛林召唤瘟疫使者歌莉娅",
            "Summons Dragonfolly when used in the Jungle"=>"在丛林召唤痴愚金龙",
            "Enrages outside the Jungle"=>"离开丛林后会狂暴",
            "Summons the Ravager"=>"召唤毁灭魔像",
            "Summons Polterghast when used in the Dungeon"=>"在地牢召唤噬魂幽花",
            "Despawns on the surface"=>"到达地表后会消失",
            "Summons the Devourer of Gods"=>"召唤神明吞噬者",
            "Summons Yharon, Dragon of Rebirth"=>"召唤重生之龙犽戎",
            "Enrages outside the fire walls"=>"越过火墙后会狂暴",
            "It pulses with energy"=> "能量在其中跃动",
            "'It pulses with energy'"=>"「能量在其中跃动。」",
            "'Aim to the skies!'"=>"「朝天空发射！」",
            "Requires Storm Flares to function"=>"需要装填风暴信号弹",
            "Summons The Grand Thunder Bird, but only during the day in the desert"=>"只能在白天的沙漠中召唤惊雷王鹰",
            "When used with the Grand Flare Gun, something might happen"=>"搭配辉耀信号枪使用，或许会发生什么",
            "Releases a weakly homing flute toot"=>"吹出能轻微追踪敌人的笛音",
            "Only usable at the beach during the day"=>"仅可在白天的海滩使用",
            "Summons the Queen Jellyfish"=>"召唤水母皇后",
            "Only usable within a marble enclosure"=>"只能在大理石洞中使用",
            "Only usable within a granite enclosure"=>"只能在花岗岩洞中使用",
            "Only usable during a blizzard"=>"仅可在暴风雪期间使用",
            "Only usable high in the sky lands"=>"只能在高空使用",
            "Sends out a signal into outer space"=>"向太空发出信号",
            "Unleashes The Primordials at night"=>"在夜间释放原初之灵",
            "Used to smelt most ores and craft specialized equipment"=>"可熔炼大多数矿石并制作专用装备",
            "Used for metal bar crafting and thorium bar crafting"=>"用于金属锭和瑟银锭相关的制作",
            "Also functions as a workbench"=>"也可当作工作台使用",
            "Overuse of this weapon exhausts you, massively reducing its damage"=>"过度使用会进入疲劳状态，武器伤害大幅下降",
            "Killing enemies recovers some of your exhaustion"=>"击杀敌人可以缓解部分疲劳",
            "Healing spells will heal an additional 1 life"=>"治疗法术额外回复 1 点生命",
            "Healing spells will heal an additional 2 life"=>"治疗法术额外回复 2 点生命",
            "Can be placed in water"=>"可在水中放置",
            "Does not stack with downgrades"=>"无法和低阶版本叠加",
            "Cannot attack while a boss is alive"=>"Boss 存活时无法攻击",
            "Grants or improves the ability to dodge attacks"=>"赋予或增强闪避攻击的能力",
            "This dash can ram through enemies without taking damage"=>"冲刺可穿过敌人且不受伤害",
            "Click to view its contents"=>"点击查看内容",
            "Ignores 15 points of enemy Defense"=>"无视敌方 15 点防御",
            "This weapon scales with the average of all your damage stats"=>"武器伤害取决于各类伤害属性的平均值",
            "Increases your max number of minions by 1"=>"仆从上限增加 1",
            "Allows fishing in lava"=>"可以在熔岩中钓鱼",
            "Permanently increases maximum life by 25"=>"永久提高 25 点生命上限",
            "Can only be used once and requires the max amount of Life Fruits consumed"=>"需先用满生命果，只可使用一次",
            "Allows flight and slow fall"=>"可以飞行和缓降",
            "Maximum mana increased by 20"=>"魔力上限提高 20",
            "Increased mana regeneration"=>"加快魔力回复",
            "Weapon automatically targets the nearest enemy"=>"武器会自动瞄准最近的敌人",
            "Mistiming hits will decrease these bonuses greatly and cost 5 inspiration"=>"未按节奏命中会大幅削弱加成并消耗 5 点灵感",
            "These bonuses will stay between weapon swaps, but gradually fade while not your active weapon"=>"切换武器会保留这些加成，收起该武器时加成会逐渐减弱",
            "Summons Anahita when used in the Ocean"=>"在海洋使用可召唤阿娜希塔",
            "Creates a square arena in Revengeance Mode, with you at its bottom"=>"复仇模式下会生成方形战场，玩家位于底边",
            "Summons Astrum Deus in exchange for specific offerings"=>"献上特定祭品可召唤星神游龙",
            "Summons Astrum Deus at the Astral Beacon, but is not consumed"=>"在星辉信标处召唤星神游龙，使用后保留",
            "Summons the Profaned Guardians when used in the Hallow or Underworld"=>"在神圣之地或地狱可召唤亵渎守卫",
            "Summons The Old Duke if used as bait in the Sulphurous Sea"=>"在硫磺海用作鱼饵时会召唤硫海遗爵",
            "Summons a hero from an ancient time"=>"召唤远古英雄",
            "Summons a storm of dangerous energy"=>"唤起危险的能量风暴",
            "Summons an entity from another dimension"=>"召唤来自其他维度的生物",
            "Summons a being long forgotten by time"=>"召唤早已被遗忘的存在",
            "Only usable within the underworld"=>"只能在地狱使用",
            "Only usable in the aquatic depths"=>"仅可在深海区域使用",
            "Summons a large life-zone at your cursor's location"=>"在光标处生成一片大型治疗区域",
            "Players within the life-zone are periodically healed"=>"区域内的玩家会定期获得治疗",
            "Throws a horizontally returning cross"=>"掷出一枚沿水平方向折返的十字架",
            "Permanently increases maximum inspiration by 1 up to 20"=>"永久提高 1 点灵感上限，最多提高到 20",
            "Permanently increases maximum inspiration by 1 up to 30"=>"永久提高 1 点灵感上限，最多提高到 30",
            "Permanently increases maximum inspiration by 1 up to 40"=>"永久提高 1 点灵感上限，最多提高到 40",
            "Permanently increases inspiration regeneration rate"=>"永久加快灵感回复",
            "Permanently increases the chance for inspiration notes to drop by 1%"=>"灵感音符掉落率永久提高 1%",
            "This item no longer exists in the game"=>"此物品已从游戏中移除",
            var line=>Percent(line)
        };
    }
}
