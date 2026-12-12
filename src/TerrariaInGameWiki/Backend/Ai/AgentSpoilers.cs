namespace TerrariaInGameWiki;

internal sealed class AgentSpoilers
{
    internal const string Hidden="剧情游玩模式已隐藏后续阶段剧透。";
    private sealed record Milestone(AdventureStage From,string Names,int[] Npcs,int[] Items,int[] Tiles);
    private static readonly Milestone[] Milestones=[
        new(AdventureStage.PostEye,"世界吞噬怪|世吞|克苏鲁之脑|克脑|Eater of Worlds|Brain of Cthulhu",[13,14,15,266],[],[]),
        new(AdventureStage.PostEvilBoss,"骷髅王|蜂王|Skeletron|Queen Bee",[35,36,222],[],[]),
        new(AdventureStage.PostSkeletron,"血肉墙|肉山|Wall of Flesh",[113,114],[],[]),
        new(AdventureStage.EarlyHardmode,"困难模式|肉后|神圣之地|神圣地|光明之魂|暗影之魂|光明魂|暗影魂|光暗之魂|新三矿|钴矿|钯金矿|秘银矿|山铜矿|精金矿|钛金矿|神锤|Hardmode|The Hallow|Soul of Light|Soul of Night|Cobalt Ore|Palladium Ore|Mythril Ore|Orichalcum Ore|Adamantite Ore|Titanium Ore",[],[364,365,366,367,381,382,391,520,521,1104,1105,1106,1184,1191,1198],[107,108,111,221,222,223]),
        new(AdventureStage.EarlyHardmode,"机械三王|机械骷髅王|机械蠕虫|毁灭者|双子魔眼|新三王|机械首领|机械魔眼|机械骷髅头|Skeletron Prime|The Destroyer|Retinazer|Spazmatism|The Twins|Mechanical Boss|神圣锭|力量之魂|恐惧之魂|视域之魂|Hallowed Bar|Soul of Might|Soul of Fright|Soul of Sight",[125,126,127,128,129,130,131,134,135,136],[544,547,548,549,556,557,1225],[]),
        new(AdventureStage.PostMech,"世纪之花|世花|世纪花|花苞|叶绿矿|叶绿锭|Plantera|Chlorophyte|真永夜刃|真断钢剑|True Excalibur|True Night\u0027s Edge",[262,263,264],[674,675,947,1006],[211,238]),
        new(AdventureStage.PostPlantera,"石巨人|丛林神庙|丛林蜥蜴|神庙钥匙|Golem|Lihzahrd|Jungle Temple|Temple Key|泰拉刃|断裂英雄剑|幽灵锭|蘑菇矿锭|灵气|Terra Blade|Broken Hero Sword|Spectre Bar|Shroomite Bar",[245,246,247,248,249],[757,1141,1293,1508,1552,1570,3261],[]),
        new(AdventureStage.PostGolem,"镐锯|甲虫外壳|Picksaw|Beetle Husk",[],[1294,2218],[]),
        new(AdventureStage.PostMoonLord,"拜月教|邪教徒|天界柱|天界四柱|日耀柱|星旋柱|星云柱|星尘柱|月球领主|月亮领主|月总|天顶剑|终极棱镜|夜明矿|夜明锭|远古操纵机|Lunatic Cultist|Lunar Event|Celestial Pillar|Solar Pillar|Vortex Pillar|Nebula Pillar|Stardust Pillar|Moon Lord|Moonlord|Zenith|Last Prism|Luminite|Ancient Manipulator|彩虹水晶法杖|月亮传送门法杖|猫刃|狂星之怒|泰拉悠悠球|Meowmere|Star Wrath|Rainbow Crystal Staff|Lunar Portal Staff|S.D.M.G.",
            [396,397,398,400,439,440,493,507,517,422],[1553,3063,3065,3332,3357,3389,3569,3570,3571,3456,3457,3458,3459,3460,3467,3541,3549,4956],[408,412])
    ];
    private readonly HashSet<string> terms=new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> blockedIds=new(StringComparer.OrdinalIgnoreCase);
    internal bool Gated {get;}
    internal AgentSpoilers(IWikiRepository repo,AdventureStage stage,bool gated)
    {
        Gated=gated;if(!gated)return;
        var future=Milestones.Where(m=>stage<m.From).ToArray();
        foreach(var name in future.SelectMany(m=>m.Names.Split('|')))terms.Add(Pinyin.Key(name));
        // Resolve numeric IDs by kind; a decorative icon on a guide is not an entity identity.
        var ids=future.SelectMany(m=>m.Npcs.Select(id=>new WikiLinkTarget(NpcId:id))
            .Concat(m.Items.Select(id=>new WikiLinkTarget(ItemId:id))).Concat(m.Tiles.Select(id=>new WikiLinkTarget(TileId:id))));
        foreach(var m in future)
        {
            foreach(var i in m.Items)blockedIds.Add("item:"+i);
            foreach(var i in m.Npcs)blockedIds.Add("npc:"+i);
            foreach(var i in m.Tiles)blockedIds.Add("tile:"+i);
        }
        var named=repo.GetAllSummaries().Where(e=>e.SourceMod=="Terraria" && new[]{e.Title,e.EnglishTitle}.Any(Mentions)).ToArray();
        foreach(var e in ids.Select(repo.ResolveLink).OfType<WikiEntry>().Where(e=>e.SourceMod=="Terraria").Concat(named).DistinctBy(e=>e.Id))
        {
            blockedIds.Add(e.Id);
            foreach(var name in e.Aliases.Append(e.Title).Append(e.EnglishTitle))
            {
                var k=Pinyin.Key(name);if(k.Length>=2 && !k.All(char.IsDigit))terms.Add(k);
            }
        }
    }
    internal bool Mentions(string? text)
    {
        if(!Gated || string.IsNullOrWhiteSpace(text))return false;
        if(blockedIds.Contains(text))return true;
        if(text.Contains(':') && System.Text.RegularExpressions.Regex.Matches(text,@"(?:item|npc|tile):[0-9]+",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Any(m=>blockedIds.Contains(m.Value)))return true;
        // Neutralize benign Pre-Hardmode phrases so items like Muramasa ("困难模式之前的剑") are never mistaken for Hardmode spoilers.
        string scrubbed=text
            .Replace("进入困难模式之前","",StringComparison.Ordinal)
            .Replace("进入困难模式前","",StringComparison.Ordinal)
            .Replace("困难模式之前","",StringComparison.Ordinal)
            .Replace("困难模式前","",StringComparison.Ordinal)
            .Replace("非困难模式","",StringComparison.Ordinal)
            .Replace("pre-hardmode","",StringComparison.OrdinalIgnoreCase)
            .Replace("prehardmode","",StringComparison.OrdinalIgnoreCase)
            .Replace("before hardmode","",StringComparison.OrdinalIgnoreCase);
        string normalized=Pinyin.Key(scrubbed);
        return terms.Any(s=>normalized.Contains(s,StringComparison.OrdinalIgnoreCase));
    }
    internal bool Blocks(WikiEntry? e)=>e!=null && (blockedIds.Contains(e.Id) || Mentions(e.Title) || Mentions(e.EnglishTitle) || Mentions(e.Id));
    internal string Safe(string? text,int max=220)=>Mentions(text)?Hidden:(text??"")[..Math.Min(text?.Length??0,max)];
    private static string Heading(AdventureStage stage)=>stage switch {
        AdventureStage.PreBoss=>"初入世界",AdventureStage.PostEye=>"巨眼之后",AdventureStage.PostEvilBoss=>"邪恶首领之后",
        AdventureStage.PostSkeletron=>"地牢已开放",AdventureStage.EarlyHardmode=>"困难模式初期",AdventureStage.PostMech=>"机械首领之后",
        AdventureStage.PostPlantera=>"世纪之花之后",AdventureStage.PostGolem=>"石巨人之后",_=>"通关之后"};
    internal AiContextSnapshot Context(AiContextSnapshot s)=>!Gated?s:s with {
        DifficultyLabel=Safe(s.DifficultyLabel),EvilBiome=Safe(s.EvilBiome),InferredClass=Safe(s.InferredClass),StageHeading=Mentions(s.StageHeading)?Heading(s.Stage):Safe(s.StageHeading),SummaryLine=Mentions(s.SummaryLine)?Heading(s.Stage):Safe(s.SummaryLine),CurrentBoardName=Safe(s.CurrentBoardName),
        CarriedSummons=s.CarriedSummons.Where(x=>!Mentions(x.Item) && !Mentions(x.Boss)).ToArray(),
        HousedNpcs=s.HousedNpcs?.Where(n=>!Mentions(n)).ToArray(),HeldItem=Safe(s.HeldItem),
        DefeatedBosses=s.DefeatedBosses.Where(n=>!Mentions(n)).ToArray(),EquippedArmor=s.EquippedArmor.Where(n=>!Mentions(n)).ToArray(),
        TopWeapons=s.TopWeapons.Where(n=>!Mentions(n)).ToArray(),EquippedAccessories=s.EquippedAccessories.Where(n=>!Mentions(n)).ToArray(),
        ActiveTodoTitles=s.ActiveTodoTitles.Select(n=>Safe(n)).ToArray(),CurrentBoardNodes=s.CurrentBoardNodes.Select(n=>Safe(n)).ToArray(),
        InstalledMods=s.InstalledMods.Where(n=>!Mentions(n)).ToArray()};
}
