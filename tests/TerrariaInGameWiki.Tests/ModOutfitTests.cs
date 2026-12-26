using System.Text.Json;
using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class ModOutfitTests
{
    private static readonly Dictionary<string,string[]> Milestones=new(){
        [OutfitCatalog.Cal]=["desert scourge","perforators","hive mind","slime god","cryogen","calamitas clone",
            "plaguebringer goliath","ravager","astrum deus","providence","polterghast","dog","yharon","exo mechs","supreme calamitas"],
        [OutfitCatalog.ThoriumId]=["TheGrandThunderBird","QueenJellyfish","Viscount","GraniteEnergyStorm","BuriedChampion",
            "StarScouter","BoreanStrider","FallenBeholder","Lich","ForgottenOne","ThePrimordials"],
        [OutfitCatalog.Souls]=["EternityMode","TrojanSquirrel","CursedCoffin","DownedDevi","BanishedBaron",
            "Lifelight","DownedEridanus","DownedAbom","DownedMutant"],
        [OutfitCatalog.SpiritId]=[],[OutfitCatalog.SplitId]=[],[OutfitCatalog.RedemptionId]=[],
        ["Terraria"]=[]
    };
    private static WorldProgressSnapshot World(int s)=>new((ProgressionStageId)s,s>2,new Dictionary<int,bool>{{4,true}},true);
    private static OutfitPreset Build(string source,int s,string role,params string[] flags)=>
        OutfitCatalog.ForSource(source,World(s),role,flags.Contains,true);

    [Fact]
    public void EveryRouteUsesOnlyItsOwnItemsAndCompleteArmorSets()
    {
        var export=Environment.GetEnvironmentVariable("WIKI_OUTFIT_AUDIT");
        using var audit=string.IsNullOrEmpty(export)?null:new StreamWriter(export);
        HashSet<string> duplicates=[];
        foreach(var (source,_) in OutfitCatalog.Sources)
        foreach(var role in Enum.GetNames<PlayerClassRole>().Concat(OutfitCatalog.ExtraRoles.Where(x=>x.Mod==source).Select(x=>x.Role)))
        foreach(var s in Enumerable.Range(0,9))
        {
            var keys=Milestones[source];
            foreach(var flags in Enumerable.Range(0,keys.Length+1).Select(n=>keys.Take(n).ToArray())
                .Concat(keys.Select(k=>new[]{k}))
                .Concat(source==OutfitCatalog.Cal?[new[]{"dog","yharon","supreme calamitas"}]:Array.Empty<string[]>()))
            {
                var preset=Build(source,s,role,flags);
                Assert.Equal(source,preset.Mod);
                Assert.Equal(role,preset.Role);
                Assert.Equal(s,(int)preset.Stage);
                Assert.NotEmpty(preset.Advice);
                Assert.Equal(OutfitSlot.Main,preset.Groups[0].Slot);
                Assert.Equal(OutfitSlot.Backup,preset.Groups[1].Slot);
                Assert.Equal(OutfitSlot.Head,preset.Groups[2].Slot);
                Assert.Equal(preset.Name=="法狗 · 突变体后"?4:8,preset.Groups.Length);
                foreach(var g in preset.Groups)
                {
                    Assert.NotEmpty(g.Options);
                    foreach(var row in g.Options)
                    {
                        Assert.Equal(g.Slot==OutfitSlot.Head?3:1,row.Length);
                        Assert.All(row,id=>Assert.True(id.StartsWith(source+"/") || id.StartsWith("Terraria/"),id));
                    }
                }
                var first=preset.Groups.SelectMany(g=>g.Options[0]).ToArray();
                Assert.Contains(first,n=>n.StartsWith(source+"/"));
                foreach(var dupe in first.GroupBy(x=>x).Where(g=>g.Count()>1))
                    duplicates.Add($"{preset.Name} {role} {s} {dupe.Key}");
                if(OutfitCatalog.SpecialRole(role))
                    Assert.All(preset.Groups.Take(2).SelectMany(g=>g.Options).SelectMany(o=>o),n=>Assert.StartsWith(source+"/",n));
                audit?.WriteLine(JsonSerializer.Serialize(preset));
            }
        }
        Assert.True(duplicates.Count==0,string.Join("\n",duplicates));
    }

    [Fact] public void NewClassesRequireMatchingModAndFallbacksKeepOlderAlternatives()
    {
        Assert.Equal("Ritualist",OutfitCatalog.HeldRole("Redemption","RitualistClass"));
        Assert.Equal("HeavyMelee",OutfitCatalog.HeldRole("Split","HeavyMeleeDamageClass"));
        Assert.Null(OutfitCatalog.HeldRole("Other","RitualistClass"));
        Assert.Throws<ArgumentException>(()=>Build("Split",0,"Ritualist"));
        var calamity=Build(OutfitCatalog.Cal,1,"Melee");
        Assert.Equal("CalamityMod/BladecrestOathsword",calamity.Groups[0].Options[0].Single());
        Assert.Equal("CalamityMod/WulfrumScrewdriver",calamity.Groups[0].Options.Last().Single());
        var thorium=Build(OutfitCatalog.ThoriumId,1,"Melee");
        // Last tier's main hand is the new backup. It should not also occupy the main slot.
        Assert.Equal("ThoriumMod/ThoriumBlade",thorium.Groups[1].Options[0].Single());
        Assert.DoesNotContain("ThoriumMod/ThoriumBlade",thorium.Groups[0].Options.SelectMany(group=>group));
        Assert.Equal("ThoriumMod/ThoriumBoomerang",thorium.Groups[1].Options.Last().Single());
        var fargo=Build(OutfitCatalog.Souls,4,"Melee");
        Assert.Equal("FargowiltasSouls/MoltenEnchant",fargo.Groups[5].Options.Last().Single());
    }
    [Fact] public void SourceTabsRequireLoadedContentMods()
    {
        string[] ids=[OutfitCatalog.Cal,OutfitCatalog.Souls,OutfitCatalog.ThoriumId,OutfitCatalog.SpiritId,OutfitCatalog.SplitId,OutfitCatalog.RedemptionId];
        for(int mask=0;mask<(1<<ids.Length);mask++)
        {
            var active=ids.Where((_,i)=>(mask & (1<<i))!=0).ToArray();
            Assert.Equal(active.Append("Terraria"),OutfitCatalog.LoadedSources(true,active.Contains).Select(x=>x.Id));
            Assert.Equal("Terraria",Assert.Single(OutfitCatalog.LoadedSources(false,active.Contains)).Id);
        }
        Assert.Equal("Terraria",Assert.Single(OutfitCatalog.LoadedSources(true,
            id=>id is "Fargowiltas" or "CalamityModMusic" or "ThoriumModzhcn")).Id);
    }

    [Fact] public void ImportedOutfitsCheckActualDependenciesIncludingWholeArmorAlternatives()
    {
        var pack=OutfitPreset.Parse("""
            {"name":"Cross","role":"Magic","stage":"PreBoss",
             "main":["A/Wand","Terraria/RubyStaff"],"backup":["B/Book"],
             "armor":[["Terraria/Hat","B/Robe","A/Boots"],["C/Hat","C/Shirt","C/Boots"]],
             "accessories":[["Terraria/Aglet"]]}
            """);
        bool Available(params string[] ids)=>pack.Matches(ProgressionStageId.PreBoss,"Magic","Classic",
            id=>ids.Contains(id)?new Version(1,0):null);
        Assert.False(Available());
        Assert.False(Available("B"));
        Assert.False(Available("A","C"));
        Assert.True(Available("A","B"));
        Assert.True(Available("B","C"));
    }

    [Fact] public void CalamityRequiresBothTerminalFightsAndKeepsFlightSlotFree()
    {
        foreach(var flags in new[]{"","providence","polterghast","dog","yharon","exo mechs","supreme calamitas"})
        {
            var p=Build(OutfitCatalog.Cal,8,"Rogue",flags);
            Assert.DoesNotContain("Demonshade",p.Groups[2].Options[0][0]);
            Assert.DoesNotContain(p.Groups[4].Options.SelectMany(a=>a),a=>a.Contains("Wing"));
        }
        var witch=Build(OutfitCatalog.Cal,8,"Magic","dog","yharon","supreme calamitas");
        Assert.Equal("CalamityMod/Vehemence",witch.Groups[1].Options[0][0]);
        Assert.Equal("CalamityMod/AuricTeslaHeadMagic",witch.Groups[2].Options[0][0]);
        var end=Build(OutfitCatalog.Cal,8,"Rogue","dog","yharon","exo mechs","supreme calamitas");
        Assert.Equal("CalamityMod/DemonshadeHelm",end.Groups[2].Options[0][0]);
        Assert.Equal("CalamityMod/ScarletDevil",end.Groups[0].Options[0][0]);
        Assert.Equal("CalamityMod/SilvaHeadSummon",Build(OutfitCatalog.Cal,8,"Summoner","dog").Groups[2].Options[0][0]);
        Assert.Equal("CalamityMod/BloodflareHeadMagic",Build(OutfitCatalog.Cal,8,"Magic","polterghast").Groups[2].Options[0][0]);
    }

    [Fact]
    public void BossDropsAndSpecialClassesRequireTheMatchingProfile()
    {
        var early=Build(OutfitCatalog.ThoriumId,1,"Bard");
        var later=Build(OutfitCatalog.ThoriumId,1,"Bard","Viscount");
        Assert.Equal("ThoriumMod/MarineWineGlass",early.Groups[0].Options[0][0]);
        Assert.Equal("ThoriumMod/SonarCannon",later.Groups[0].Options[0][0]);
        Assert.Contains(early.Groups[0].Options[0][0],later.Groups[0].Options.SelectMany(o=>o));
        Assert.Equal("FargowiltasSouls/TreeSword",Build(OutfitCatalog.Souls,0,"Melee","TrojanSquirrel").Groups[1].Options[0][0]);
        Assert.Equal("SpiritMod/RealityQuill",Build(OutfitCatalog.SpiritId,7,"Magic").Groups[0].Options[0][0]);
        Assert.Equal("Terraria/LastPrism",Build(OutfitCatalog.SpiritId,8,"Magic").Groups[0].Options[0][0]);
        foreach(string role in new[]{"Bard","Healer","Thrower"})
        {
            var pack=Build(OutfitCatalog.ThoriumId,0,role);
            var local=OutfitPreset.Parse(JsonSerializer.Serialize(new {
                name="本地测试",role,stage="PreBoss",mod="ThoriumMod",main=pack.Groups[0].Options[0],
                backup=pack.Groups[1].Options[0],armor=pack.Groups[2].Options,accessories=new[]{pack.Groups[5].Options[0]}
            }));
            Assert.Equal(role,local.Role);
            Assert.False(local.Matches(ProgressionStageId.PreBoss,role,"Classic",_=>null));
        }
    }

    [Fact] public void ModClassesAndExtremeItemsAreGated()
    {
        Assert.Equal("Healer",OutfitCatalog.HeldRole("ThoriumMod","HealerTool"));
        Assert.Equal("Bard",OutfitCatalog.HeldRole("ThoriumMod","BardDamage"));
        Assert.Equal("Thrower",OutfitCatalog.HeldRole("ThoriumMod","ThrowingDamageClass"));
        Assert.Null(OutfitCatalog.HeldRole("Example","ThrowingDamageClass"));
        Assert.Throws<ArgumentException>(()=>Build(OutfitCatalog.Souls,2,"Bard"));
        Assert.Equal("ThoriumMod/ThoriumWand",Build(OutfitCatalog.ThoriumId,0,"Healer").Groups[1].Options[0][0]);
        Assert.Equal("ThoriumMod/DreamCatcher",Build(OutfitCatalog.ThoriumId,8,"Healer","ThePrimordials").Groups[1].Options[0][0]);
        Assert.DoesNotContain("诸神后",Build(OutfitCatalog.ThoriumId,7,"Bard","ThePrimordials").Name);
        var f=Build(OutfitCatalog.Souls,8,"Magic","DownedAbom","DownedMutant");
        Assert.DoesNotContain(f.Groups.SelectMany(g=>g.Options).SelectMany(g=>g),x=>x.EndsWith("EternitySoul"));
        var final=Build(OutfitCatalog.Souls,8,"Magic","EternityMode","DownedAbom","DownedMutant");
        Assert.Equal("FargowiltasSouls/EternitySoul",final.Groups[3].Options[0][0]);
    }
}
