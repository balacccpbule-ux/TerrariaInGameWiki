using System.Text.Json;
using Xunit;
namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void EveryStageHasWeaponsWholeArmorAndFiveAccessories()
    {
        foreach(var stage in Enum.GetValues<ProgressionStageId>())
        foreach(bool mod in new[]{false,true})
        foreach(string role in Enum.GetNames<PlayerClassRole>().Concat(mod?["Rogue"]:Array.Empty<string>()))
        foreach(string boss in new[]{"","desert scourge","hive mind","perforators","slime god","cryogen","providence","yharon"})
        {
            var world=new WorldProgressSnapshot(stage,stage>=ProgressionStageId.PreMechBosses,new Dictionary<int,bool>{{4,true}},true);
            var preset=OutfitCatalog.Standard(world,role,mod,b=>b==boss,true);
            Assert.Equal(8,preset.Groups.Length);
            Assert.Equal(5,preset.Groups.Count(g=>g.Slot==OutfitSlot.Accessory));
            foreach(var g in preset.Groups)
            {
                Assert.NotEmpty(g.Options);
                foreach(var keys in g.Options)
                {
                    Assert.Equal(g.Slot==OutfitSlot.Head?3:1,keys.Length);
                    Assert.All(keys,k=>Assert.True(k.StartsWith("Terraria/")||mod && k.StartsWith("CalamityMod/"),k));
                }
            }
            Assert.Equal(10,preset.Groups.SelectMany(g=>g.Options[0]).Distinct().Count());
        }
    }

    [Fact] public void InvalidAndUnloadedPacksDoNotReplaceBuiltins()
    {
        var folder=Directory.CreateDirectory(Path.Combine(root,"Loadouts")).FullName;
        File.WriteAllText(Path.Combine(folder,"broken.json"),"{");
        File.WriteAllText(Path.Combine(folder,"empty.json"),"{}");
        File.WriteAllText(Path.Combine(folder,"one.json"),"""
            {"name":"配装测试","role":"Magic","mod":"Example","minimumVersion":"2.2","difficulty":"Expert","stage":"PreBoss",
             "main":["Example/Wand"],"backup":["Terraria/RubyStaff"],
             "armor":[["Example/Hat","Example/Shirt","Example/Pants"]],"accessories":[["Terraria/HermesBoots"]]}
            """);
        List<string> invalid=[];
        var preset=Assert.Single(OutfitPreset.ReadFolder(folder,invalid.Add));
        Assert.Equal(2,invalid.Count);
        Assert.False(preset.Matches(ProgressionStageId.PreBoss,"Magic","Expert",_=>null));
        Assert.False(preset.Matches(ProgressionStageId.PreBoss,"Magic","Expert",_=>new(2,1)));
        Assert.False(preset.Matches(ProgressionStageId.PreBoss,"Magic","Classic",_=>new(2,2)));
        Assert.True(preset.Matches(ProgressionStageId.PreBoss,"Magic","Expert",_=>new(2,2)));
    }

    private WikiEntry? GearFor(string key,OutfitSlot _)
    {
        if(!int.TryParse(key,out int id) || repo.ResolveLink(new(ItemId:id)) is not {} e)return null;
        return e with {RuntimeData=new(Item:e.RuntimeData!.Item! with {Category=WikiItemCategory.Equipment})};
    }

    [Fact] public void ArmorCyclesAsSetAndMissingGoalsAreOneUndoableEdit()
    {
        var preset=new OutfitPreset("Test","Melee",ProgressionStageId.PreBoss,"Terraria",
            [new(OutfitSlot.Head,[["1","2","3"],["4","3","2"]])],"");
        var world=new WorldProgressSnapshot(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>(),true);
        var stock=new WorkstationStorage("all",[],1,new Dictionary<int,ChestMaterial>{{4,new(4,"矿",1)}});
        var first=Outfit.Build(preset,OutfitStyle.Ambitious,new Dictionary<int,int>(),GearFor,world,new HashSet<int>{2},stock);
        Assert.Equal([1,2,3],first.Parts.Select(p=>p.Id));
        Assert.Equal(1,first.Owned);
        Assert.Equal(2,first.AddMissing(planner));
        Assert.Equal(0,first.AddMissing(planner));
        Assert.True(planner.Undo());
        Assert.Empty(planner.CurrentBoard.Nodes);
        var next=Outfit.Build(preset,OutfitStyle.Ambitious,new Dictionary<int,int>{{0,1}},GearFor,world,new HashSet<int>{2},stock);
        Assert.Equal([4,3,2],next.Parts.Select(p=>p.Id));
        Assert.Equal(2,next.Owned);
        Assert.Equal(1,next.AddMissing(planner));
        Assert.Equal(3,Assert.Single(planner.CurrentBoard.Nodes).ItemId);
    }

    [Fact] public void HiddenArmorDoesNotLeakOtherPartsAndUncertainStorageStaysUnknown()
    {
        var preset=new OutfitPreset("Test","Melee",ProgressionStageId.PreBoss,"Terraria",
            [new(OutfitSlot.Head,[["1","2","hidden"]]),OutfitPreset.Single(OutfitSlot.Main,"3")],"");
        var result=Outfit.Build(preset,OutfitStyle.Easy,new Dictionary<int,int>(),GearFor,
            new(ProgressionStageId.PreBoss,false,new Dictionary<int,bool>(),true),new HashSet<int>(),WorkstationStorage.Unavailable);
        Assert.Equal(3,result.Skipped);
        Assert.Equal("库存未核实",Assert.Single(result.Parts).State);
        Assert.DoesNotContain("木材",result.Ask("现阶段","近战",OutfitMode.Hint));
    }

    [Theory]
    [InlineData(AiChatMode.FullK)]
    [InlineData(AiChatMode.QuickTab)]
    [InlineData(AiChatMode.MinimalL)]
    [InlineData(AiChatMode.PlannerPopup)]
    public async Task QuestionOptionsAreVisibleSeparateUserDataAndSurviveReplay(AiChatMode mode)
    {
        var opts=new AiQuestionOptions(1,1);
        var expected=mode==AiChatMode.FullK?new AiQuestionOptions(-1,1):opts;
        const string raw="现在该换什么？";
        int count=0;
        using var ai=Assistant(async(req,ct)=>{
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
            var messages=doc.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            var fields=messages.Where(x=>x.GetProperty("role").GetString()=="user")
                .Select(x=>x.GetProperty("content").GetString()).ToArray();
            Assert.Contains(expected.Block,fields);
            if(mode==AiChatMode.FullK)Assert.DoesNotContain(opts.Block,fields);
            Assert.Equal(raw,fields.Last());count++;
            return Reply("先看看现有选项。");
        });
        var turn=await ai.ForMode(mode).AskWithOptions(Settings,raw,mode,opts,null,default);
        Assert.True(turn.Success,turn.ErrorMessage);
        if(mode==AiChatMode.FullK)Assert.True((await ai.RegenerateAsync(Settings,mode)).Success);
        var q=ai.ForMode(mode).ViewSession()!.Messages.First();
        Assert.Equal(raw,q.Content);
        Assert.Equal(expected,q.QuestionOptions);
        Assert.Equal(mode==AiChatMode.FullK?2:1,count);
    }

    [Fact] public void FullChatDiscardsLegacyTopicsButKeepsDepth()
    {
        for(int i=0;i<AiQuestionOptions.Topics.Length;i++)
        {
            var saved=new AiQuestionOptions(i,2);
            var full=saved.ForMode(AiChatMode.FullK);
            Assert.Equal(-1,full.Topic);
            Assert.Equal("",full.Question(""));
            Assert.Equal("我写的原话",full.Question("我写的原话"));
            Assert.Equal("展开攻略",full.Caption);
            Assert.DoesNotContain(AiQuestionOptions.Goals[i],full.Block);
            Assert.Equal(AiQuestionOptions.Topics[i],saved.ForMode(AiChatMode.QuickTab).Question(""));
        }
    }

    [Fact] public void SetupHintHandlesLocalKeylessProviders()
    {
        Assert.False(AiPlannerService.IsConfigured(new()));
        Assert.True(AiPlannerService.IsConfigured(new(){EndpointUrl="http://127.0.0.1:11434/v1/chat/completions",Model="local"}));
        Assert.False(AiPlannerService.IsConfigured(new(){EndpointUrl="http://127.0.0.1",Model=""}));
    }
}
