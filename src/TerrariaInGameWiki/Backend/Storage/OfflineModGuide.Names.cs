namespace TerrariaInGameWiki;

internal static partial class OfflineModGuide
{
    // Match entire English names only. The material and object must both be known.
    private static readonly Dictionary<string,string> CalamitySets=new(StringComparer.Ordinal) {
        ["Abyss"]="深渊", ["Acidwood"]="酸腐木", ["Ancient"]="远古", ["Ashen"]="灰烬", ["Botanic"]="植物",
        ["Cosmilite"]="宇宙", ["Driftwood"]="漂流木", ["Exo"]="星流", ["Marnite"]="合成岩", ["Monolith"]="星石",
        ["Ancient Navystone"]="远古沉沦渊石", ["Navystone"]="沉沦渊石", ["Otherworldly"]="异域", ["Plagued"]="瘟疫",
        ["Profaned"]="渎神", ["Sacrilegious"]="渎圣", ["Silva"]="始源林海", ["Statigel"]="斯塔提斯",
        ["Stratus"]="幻云", ["Void"]="虚空", ["Anodized Wulfrum"]="电镀钨钢", ["Wulfrum"]="钨钢", ["Thaumatic"]="奇迹",
        ["Astral"]="星辉", ["Auric"]="圣金源", ["Brimstone"]="硫磺火", ["Sulphurous"]="硫磺", ["Bloodflare"]="血炎",
        ["Tarragon"]="龙蒿", ["Daedalus"]="代达罗斯", ["Aerospec"]="天蓝", ["Laboratory"]="实验室"
    };
    private static readonly Dictionary<string,string> ThoriumSets=new(StringComparer.Ordinal) {
        ["Alchemist"]="炼金术士", ["Bloodstained"]="污血", ["Celestial"]="天界", ["Cursed"]="诅咒", ["Deadwood"]="枯木",
        ["Evergreen Wood"]="常青木", ["Fossil"]="化石", ["Gingerbread"]="姜饼", ["Living Mahogany"]="生命红木",
        ["Lodestone"]="地脉", ["Marine"]="海洋", ["Naga"]="娜迦", ["Ornate"]="华贵", ["Permafrost"]="永冻",
        ["Plate"]="金属", ["Scarlet"]="绯红", ["Shady"]="阴暗", ["Shooting Star"]="流星", ["Thorium"]="瑟银",
        ["Valadium"]="虚金", ["White Dwarf"]="白矮星", ["Yew Wood"]="紫衫木", ["Demon Blood"]="魔血", ["Granite"]="花岗岩",
        ["Terrarium"]="元素", ["Aquamarine"]="海蓝宝石", ["Opal"]="蛋白石", ["Darksteel"]="暗钢", ["Life Quartz"]="生命石英"
    };
    private static readonly Dictionary<string,string> Pieces=new(StringComparer.Ordinal) {
        ["Bed"]="床", ["Bookcase"]="书架", ["Chair"]="椅", ["Chest"]="箱", ["Work Bench"]="工作台", ["Workbench"]="工作台",
        ["Table"]="桌", ["Toilet"]="马桶", ["Lantern"]="灯笼", ["Candelabra"]="烛台", ["Lamp"]="落地灯", ["Piano"]="钢琴",
        ["Chandelier"]="吊灯", ["Clock"]="时钟", ["Sink"]="水槽", ["Dresser"]="梳妆台", ["Bathtub"]="浴缸", ["Candle"]="蜡烛",
        ["Platform"]="平台", ["Door"]="门", ["Sofa"]="沙发", ["Cup"]="杯", ["Fence"]="栅栏", ["Brick"]="砖", ["Block"]="块",
        ["Wall"]="墙", ["Brick Wall"]="砖墙", ["Block Wall"]="块墙", ["Block Platform"]="块平台", ["Slab"]="板", ["Plating"]="镀层",
        ["Helmet"]="头盔", ["Mask"]="面具", ["Hood"]="兜帽", ["Hat"]="帽", ["Headgear"]="头饰", ["Visor"]="面罩",
        ["Breastplate"]="胸甲", ["Breastguard"]="胸甲", ["Mail"]="胸甲", ["Chestplate"]="胸甲", ["Leggings"]="护腿",
        ["Greaves"]="护胫", ["Boots"]="靴", ["Wings"]="之翼", ["Bow"]="弓", ["Spear"]="长矛", ["Sword"]="剑", ["Staff"]="法杖",
        ["Gun"]="枪", ["Boomerang"]="回旋镖", ["Hammer"]="锤", ["Axe"]="斧", ["Pickaxe"]="镐", ["Hamaxe"]="锤斧",
        ["Drill"]="钻头", ["Chainsaw"]="链锯", ["Dye"]="染料", ["Fishing Pole"]="钓竿", ["Shield"]="盾", ["Arrow"]="箭"
    };

    internal static string Name(WikiEntry e)
    {
        if(Find(e) is {} note)return note.Name;
        if(e.Kind!=WikiEntryKind.Item || e.SourceMod is not (Calamity or Classic or Thorium) ||
            !e.Id.StartsWith("item:"+e.SourceMod+"/",StringComparison.Ordinal))return "";
        var sets=e.SourceMod==Thorium?ThoriumSets:CalamitySets;
        string title=e.Title;
        bool trapped=title.StartsWith("Trapped ",StringComparison.Ordinal)&&title.EndsWith(" Chest",StringComparison.Ordinal);
        if(trapped)title=title[8..];
        for(int space=title.IndexOf(' ');space>0;space=title.IndexOf(' ',space+1)){
            if(sets.TryGetValue(title[..space],out var material)&&Pieces.TryGetValue(title[(space+1)..],out var piece))
                return (trapped?"机关":"")+material+piece;
        }
        return "";
    }
}
