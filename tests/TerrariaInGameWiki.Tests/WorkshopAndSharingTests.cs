using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact] public void HomeRequiresEvidenceOnTheContainersConnectedWalls()
    {
        var box=new FurnitureBounds(100,100,2,2);
        var tiles=new Dictionary<(int,int),HomeTile>();
        HomeTile Sample(int x,int y)=>tiles.GetValueOrDefault((x,y));
        bool Home()=>WorkshopHome.Contains(box,Sample);
        tiles[(100,100)]=HomeTile.Anchor|HomeTile.Bench|HomeTile.Seat;
        Assert.False(Home()); // No housing walls, even beside spawn.
        for(int x=98;x<=111;x++)for(int y=98;y<=103;y++)tiles[(x,y)]=HomeTile.Wall;
        tiles[(111,100)]|=HomeTile.Anchor;Assert.False(Home()); // Beyond the compact room window.
        tiles[(105,100)]|=HomeTile.Anchor;Assert.True(Home());
        for(int y=98;y<=103;y++)tiles.Remove((103,y));
        Assert.False(Home()); // Neighbouring, disconnected NPC room.
        tiles[(100,99)]|=HomeTile.Bench;Assert.False(Home());
        tiles[(99,100)]|=HomeTile.Seat;tiles[(98,100)]|=HomeTile.DomesticFixture;
        Assert.True(Home()); // Starter house without bed or NPC.
        tiles[(99,100)]=tiles[(98,100)]=HomeTile.Wall;
        tiles[(100,102)]|=HomeTile.Furnace;Assert.True(Home()); // Small walled workshop.
    }
    [Fact] public void SharedChangesRequireMatchingBaseAndSurviveReload()
    {
        var original=planner.CreateBoard("A");string before=SharedDocument.Hash(original);
        var next=original with {Name="B",ViewOffsetX=541};
        Assert.Equal("已更新",planner.UpsertSharedBoard(next,before));
        Assert.Equal(0,planner.CurrentBoard.ViewOffsetX);
        planner.SelectWorld("world-A");Assert.Equal("B",planner.CurrentBoard.Name);
        Assert.Equal("内容已相同",planner.UpsertSharedBoard(next,before));
        planner.RenameBoard(original.Id,"本地新版本");
        Assert.Contains("副本",planner.UpsertSharedBoard(next with {Name="C"},SharedDocument.Hash(next)));
        Assert.Equal("本地新版本",planner.CurrentBoard.Name);
        var task=todos.AddCustomTask("甲");
        Assert.Equal("已更新",todos.UpsertSharedTask(task with {Title="乙"},SharedDocument.Hash(task)));
        Assert.Equal("乙",Assert.Single(todos.GetTasks()).Title);
    }
    [Fact] public void ShareReaderChecksSizeAndReferencesBeforePublishing()
    {
        var board=planner.CurrentBoard;var bytes=SharedDocument.Pack(board);
        int size=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(board,WikiBundles.Json).Length;
        Assert.Equal(board.Id,SharedDocument.Read<PlannerBoard>(bytes,size).Id);
        Assert.Throws<InvalidDataException>(()=>SharedDocument.Read<PlannerBoard>(bytes,size-1));
        Assert.Throws<InvalidDataException>(()=>SharedDocument.Read<PlannerBoard>(SharedDocument.Pack(
            board with {Edges=[new("e","missing","other")]})));
        Assert.True(SharedDocument.SameTeam(2,2));
        Assert.False(SharedDocument.SameTeam(0,0));Assert.False(SharedDocument.SameTeam(2,3));
    }
    [Fact] public void PlannerTargetAllocatesTheWholeShortfallAcrossIngredientGroups()
    {
        Ingredient[] recipe=[new(1,6,[2]),new(2,6,[])];
        Assert.False(RecipeMaterials.Covers(recipe,new Dictionary<int,int>{{2,10}}));
        Assert.True(RecipeMaterials.Covers(recipe,new Dictionary<int,int>{{1,6},{2,6}}));
        Assert.False(RecipeMaterials.Covers(recipe,new Dictionary<int,int>{{1,6},{2,6}},2));
        Assert.True(RecipeMaterials.Covers(recipe,new Dictionary<int,int>{{1,12},{2,12}},2));
    }
    [Fact] public void SameIdSharePreservesLocalBoardAndTodoAndDeduplicatesRepeat()
    {
        var mine=planner.CreateBoard("本地画板");
        var incoming=mine with {Name="队友的编辑"};
        planner.UpsertSharedBoard(incoming);planner.UpsertSharedBoard(incoming);
        Assert.Equal("本地画板",planner.CurrentBoard.Name);
        Assert.Single(planner.Boards,b=>b.Name.Contains("队友的编辑"));
        var task=todos.AddCustomTask("本地待办");
        var remote=task with {Title="队友的待办"};
        todos.UpsertSharedTask(remote);todos.UpsertSharedTask(remote);
        Assert.Equal("本地待办",todos.GetTasks().Single(t=>t.Id==task.Id).Title);
        Assert.Single(todos.GetTasks(),t=>t.Title.Contains("队友的待办"));
    }

    [Fact] public void ProviderPresetsImporterAndEnglishLocalizationWork()
    {
        Assert.True(AiPlannerPresets.All.Count >= 16);
        Assert.Equal("https://api.anthropic.com/v1/messages", AiPlannerPresets.GetPreset("Claude").EndpointUrl);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", AiPlannerPresets.GetPreset("Gemini").EndpointUrl);
        Assert.Equal("https://api.openai.com/v1/chat/completions", AiProviderImporter.NormalizeEndpoint("https://api.openai.com/v1"));
        Assert.Equal("https://api.anthropic.com/v1/messages", AiProviderImporter.NormalizeEndpoint("https://api.anthropic.com"));
        Assert.Equal("http://localhost:11434/v1/chat/completions", AiProviderImporter.NormalizeEndpoint("http://localhost:11434"));

        var baseSettings = new AiPlannerSettings();
        Assert.True(AiProviderImporter.TryImport("sk-ant-api03-testkey1234567890", baseSettings, out var claude, out _));
        Assert.Equal("Claude", claude.ProviderPreset);
        Assert.True(AiProviderImporter.IsAnthropic(claude));

        Assert.True(AiProviderImporter.TryImport("OPENAI_API_KEY=sk-test-1234567890\nOPENAI_BASE_URL=https://openrouter.ai/api/v1\nMODEL=anthropic/claude-3.5-sonnet", baseSettings, out var envCfg, out _));
        Assert.Equal("OpenRouter", envCfg.ProviderPreset);
        Assert.Equal("https://openrouter.ai/api/v1/chat/completions", envCfg.EndpointUrl);
        Assert.Equal("anthropic/claude-3.5-sonnet", envCfg.Model);

        string exported = AiProviderImporter.ExportTemplateJson(envCfg, includeKey: false);
        Assert.True(AiProviderImporter.TryImport(exported, baseSettings, out var reimported, out _));
        Assert.Equal("OpenRouter", reimported.ProviderPreset);
        Assert.Equal("anthropic/claude-3.5-sonnet", reimported.Model);

        var prevProvider = WikiL10n.IsChineseProvider;
        try
        {
            WikiL10n.IsChineseProvider = () => false;
            Assert.Equal("English", WikiL10n.T("中文", "English"));
            var enPersonas = AiPromptCatalog.Personas(baseSettings);
            Assert.Equal(6, enPersonas.Count);
            Assert.Contains(enPersonas, p => p.Id == "veteran" && p.Name == "Veteran Tactician");
            Assert.Equal("Near Water", LocalizedLabels.Condition(null, "Conditions.NearWater", chinese: false, "Special"));
        }
        finally
        {
            WikiL10n.IsChineseProvider = prevProvider;
        }
    }
}
