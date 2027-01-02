using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public sealed partial class WikiFacade
{
    public static WikiFacade? Instance { get; internal set; }
    public IWikiRepository Repository { get; }
    internal WikiSearchEngine SearchIndex { get; }
    public IWikiSearchEngine SearchEngine => SearchIndex;
    public IWikiHistoryManager History => Pages;
    internal WikiHistoryManager Pages { get; }
    public IContextResolver Context { get; }
    public IEntityRelationService Relations { get; }
    internal CommunityLibrary Library {get;}
    public DiskWikiCache Cache { get; }
    private readonly MediaWikiOnlineProvider online;
    public IOnlineWikiProvider Online => online;
    internal bool HasOnlineSource(string mod)=>online.Supports(mod);
    internal Task<OnlineLookupResult> RefreshArticleAsync(WikiEntry e,CancellationToken token)=>online.RefreshAsync(e,token);
    public IProgressionAdvisor Progression { get; }
    private readonly TodoService todos;
    private readonly PlannerService planner;
    private readonly AiPlannerService aiPlanner;
    internal AgentEnvironment Agent=>aiPlanner.Agent;
    private string? worldKey;
    private readonly IReadOnlyDictionary<int,string> tileNames;
    public string TileDisplayName(int id)=>Repository.ResolveLink(new(TileId:id))?.Title??
        tileNames.GetValueOrDefault(id)??$"{WikiL10n.T("物块","Tile")} #{id}";
    public IAiPlannerService AiPlanner => aiPlanner;
    private Task<Dictionary<string,MachineTerms>>? pendingTranslations;
    internal bool TranslatingMod=>pendingTranslations!=null;
    internal string? ModNotice {get;set;}
    internal void TranslateMod(ModTranslationPlan plan,AiPlannerSettings settings)
    {
        if(pendingTranslations!=null || plan.Entries.Length==0)return;
        ModNotice=null;
        pendingTranslations=FieldTranslator.Run(plan,settings,Repository.GetAllSummaries());
    }
    internal void CommitModTranslations()
    {
        if(pendingTranslations is not {IsCompleted:true} job)return;
        pendingTranslations=null;
        try {
            var done=job.GetAwaiter().GetResult();
            if(done.Count>0){Terms.Cache(done);RefreshTerms();}
            var failed=FieldTranslator.Failed;
            var skipped=FieldTranslator.Total-done.Count-failed;
            ModNotice=WikiL10n.T($"已缓存 {done.Count} 条 · 失败 {failed} · 未处理 {skipped}",$"Cached {done.Count} · Failed {failed} · Skipped {skipped}");
            if(failed>0)ModNotice+=WikiL10n.T("。未通过校验的译文未采用，可重试。"," Unverified translations discarded. Retry to resume.");
        }
        catch(Exception ex){ ModNotice=WikiL10n.T("翻译未保存，请检查配置和磁盘。","Could not save translations. Check settings and disk."); TerrariaInGameWikiLog(ex); }
    }
    private static void TerrariaInGameWikiLog(Exception ex)=>System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
    internal ModLexicon Terms {get;}
    internal ModTranslation FieldTranslator {get;}
    internal int TermRevision {get;private set;}
    internal void RefreshTerms()
    {
        var entries=Terms.Raw.Values.Select(Terms.Apply).ToArray();
        ((WikiRepository)Repository).RefreshTerms(entries);
        SearchIndex.RefreshTerms(entries);
        TermRevision++;
    }
    public WikiTranslationService Translator { get; }
    internal EntryInsight Insights {get;}
    internal AiPlannerService ChatService=>aiPlanner;
    internal (string Name,string[] Titles) ChatBoard()=>planner.ChatSummary();
    internal string[] ChatTodos()=>todos.ChatSummary();
    internal void CloseAiPlanner(){PauseNewMods();Insights.Cancel();FieldTranslator.Stop();Translator.Dispose();aiPlanner.Dispose();}
    public ITodoService Todos => todos;
    internal bool HasEntryPin(WikiEntry entry,bool ingredients)=>todos.HasEntryPin(entry,ingredients);
    public IPlannerService Planner => planner;
    internal PlannerService BoardEditor=>planner;
    internal IReadOnlyList<PlannerNode> PlanRecipe(WikiRecipe recipe,int count=1) =>
        planner.GenerateSelectedRecipeTree(recipe.ResultId,RecipeRoute.Key(recipe),count);
    internal bool TrackRecommendation(int itemId,WikiRecipe? recipe)=>todos.TrackRecommendation(itemId,recipe);
    internal TodoTask TrackRecipe(WikiRecipe recipe,int count=1) =>
        todos.AddSelectedRecipeTask(recipe.ResultId,RecipeRoute.Key(recipe),count);
    internal PlannerNode PlaceRelatedEntry(WikiEntry entry, float x, float y, string? anchorId, bool pickedProduct) =>
        planner.PlaceRelatedEntry(entry, x, y, anchorId, pickedProduct, Relations);
    internal string UpsertSharedBoard(PlannerBoard board,string? baseline) => planner.UpsertSharedBoard(board,baseline);
    internal string UpsertSharedTodo(TodoTask task,string? baseline) => todos.UpsertSharedTask(task,baseline);
    public event Action? OnToggleWikiRequested;
    public event Action? OnQuickSearchRequested;
    public event Action<ContextResolveResult>? OnInspectRequested;
    public event Action<WikiEntry>? OnEntryNavigated;

    private readonly TerrariaWorkshopStorage workshop;
    internal readonly FieldWorkshop Field;
    private WorkstationStorage? cachedWorkshop;
    private UniversalModStorageScanner.MagicWatch? magicWatch;
    private (string? World,int Player,int X,int Y,bool All,int OpenChest,bool Quotes) workshopKey;
    private long scannedAt;
    private CancellationTokenSource scanLifetime=new();
    private Task<WorkstationStorage>? pendingWorldScan;
    private (string? World,int Player,int X,int Y,bool All,int OpenChest,bool Quotes) pendingKey;
    private IReadOnlyDictionary<int,int>? lastPersonal;
    private KnownMaterialCounts? combinedMaterials;
    internal IReadOnlyDictionary<int,int> PlanningMaterials()
    {
        if(Main.gameMenu || Main.dedServ || Main.LocalPlayer is not {active:true} player)return todos.PersonalMaterials();
        bool multi=Main.netMode==Terraria.ID.NetmodeID.MultiplayerClient;
        bool all=!multi && ModContent.GetInstance<WikiClientConfig>().CombineWorldWorkstations;
        var key=(worldKey,player.whoAmI,X:(int)(player.Center.X/16),Y:(int)(player.Center.Y/16),all,player.chest,ModContent.GetInstance<WikiClientConfig>().ShowConversionQuotes);
        long now=Environment.TickCount64;
        bool backgroundScan=all && Main.netMode==Terraria.ID.NetmodeID.SinglePlayer;
        // Never present a late result from a now-disabled scan as the current view.
        if(pendingWorldScan!=null && (!backgroundScan || pendingKey.World!=worldKey ||
            pendingKey.Player!=player.whoAmI || pendingKey.OpenChest!=player.chest || pendingKey.Quotes!=key.ShowConversionQuotes))
        {
            scanLifetime.Cancel();scanLifetime.Dispose();scanLifetime=new();
            _=pendingWorldScan.Exception;
            pendingWorldScan=null;
        }
        if(pendingWorldScan is {IsCompleted:true} finished)
        {
            cachedWorkshop=finished.IsCompletedSuccessfully?finished.Result:WorkstationStorage.Unavailable;
            workshopKey=pendingKey;scannedAt=now;combinedMaterials=null;
            _=finished.Exception;pendingWorldScan=null;
        }
        bool contextChanged=workshopKey.World!=worldKey || workshopKey.Player!=player.whoAmI || workshopKey.All!=all || workshopKey.OpenChest!=player.chest ||
            workshopKey.Quotes!=key.ShowConversionQuotes || (magicWatch!=null && (!multi || !magicWatch.Current(player) ||
                Math.Abs(workshopKey.X-key.X)>=30 || Math.Abs(workshopKey.Y-key.Y)>=30));
        if(cachedWorkshop==null || contextChanged || now-scannedAt>=(backgroundScan?5000:1000) || (!all && now-scannedAt>=250 && workshopKey!=key))
        {
            if(backgroundScan)
            {
                if(pendingWorldScan==null){pendingKey=key;pendingWorldScan=workshop.CaptureAsync(true,Agent.Dispatcher,scanLifetime.Token);}
                if(cachedWorkshop==null || contextChanged)
                {
                    // The bag is a lower bound, not proof that unseen chests are empty.
                    // Keep the result stable across all controls drawn in this frame.
                    cachedWorkshop=null;
                    var bag=todos.PersonalMaterials();
                    if(combinedMaterials?.Coverage!=ChestCoverage.Scanning || !ReferenceEquals(bag,lastPersonal))
                    {
                        combinedMaterials=KnownMaterialCounts.DuringScan(bag);
                        lastPersonal=bag;
                    }
                    return combinedMaterials;
                }
            }
            else
            {
                magicWatch=multi && ModLoader.HasMod("MagicStorage")?new(UniversalModStorageScanner.CurrentMagicView(player)):null;
                cachedWorkshop=workshop.Capture(all,magicWatch);
                workshopKey=key;scannedAt=now;combinedMaterials=null;
            }
        }
        var personal=cachedWorkshop.PersonalAtCapture??todos.PersonalMaterials();
        if(combinedMaterials==null || !ReferenceEquals(lastPersonal,personal))
        {
            var sum=new Dictionary<int,int>(personal);
            foreach(var (id,item) in cachedWorkshop.Items)sum[id]=(int)Math.Min(int.MaxValue,(long)sum.GetValueOrDefault(id)+item.Count);
            combinedMaterials=new KnownMaterialCounts(sum,cachedWorkshop.Scope){Breakdown=cachedWorkshop};lastPersonal=personal;
        }
        return combinedMaterials;
    }

    internal bool GuideScanPending=>pendingWorldScan!=null;
    internal bool GuideScanReady=>pendingWorldScan?.IsCompleted==true;

    internal WorkstationStorage GuideStock(bool refresh)
    {
        if(refresh)scannedAt=0;
        var stock=PlanningMaterials();
        return stock is KnownMaterialCounts {Breakdown:{} snapshot} ? snapshot :
            WorkstationStorage.Unavailable with {PersonalAtCapture=stock,
                Scope=stock is KnownMaterialCounts known ? known.Coverage : ChestCoverage.Unobserved};
    }

    internal WikiFacade(Mod mod)
    {
        var docs=new List<WikiEntry>();
        foreach(var path in mod.GetFileNames().Where(s=>s.StartsWith("Assets/WikiData/",StringComparison.OrdinalIgnoreCase)
            && (s.EndsWith(".json",StringComparison.OrdinalIgnoreCase) || s.EndsWith(".json.gz",StringComparison.OrdinalIgnoreCase)))
            .OrderBy(s=>s.Contains("_seed",StringComparison.OrdinalIgnoreCase)?0:1).ThenBy(s=>s,StringComparer.Ordinal))
        {
            using var stream=mod.GetFileStream(path);
            docs.AddRange(WikiBundles.Read(stream,path.EndsWith(".gz",StringComparison.OrdinalIgnoreCase)).Entries);
        }
        var recipes=new RecipeIndex();
        tileNames=recipes.TileNames;
        var runtime=new RuntimeDataProvider(recipes,msg=>mod.Logger.Warn(msg));
        Repository=new WikiRepository(docs,runtime.Collect());
        var directory=Path.Combine(Main.SavePath,"TerrariaInGameWiki");
        var activeItems=new CommunityRuntime();
        activeItems.Mods["Terraria"]=Main.versionNumber;
        foreach(var loaded in ModLoader.Mods)activeItems.Mods[loaded.Name]=loaded.Version.ToString();
        foreach(var entry in Repository.GetAllSummaries()){
            if(entry.RuntimeData?.Item is not {} it)continue;
            string? key=ItemLoader.GetItem(it.ItemId)?.FullName ??
                (Terraria.ID.ItemID.Search.TryGetName(it.ItemId,out var vanilla)?"Terraria/"+vanilla:null);
            if(key!=null)activeItems.Add(key,entry);
        }
        Library=new(directory,activeItems);
        Field=new(directory,msg=>mod.Logger.Warn(msg));
        Terms=new ModLexicon(directory,Repository.GetAllSummaries());
        ((WikiRepository)Repository).RefreshTerms(Terms.Raw.Values.Select(Terms.Apply));
        Relations=new EntityRelationService(Repository);
        using var reader=new StreamReader(mod.GetFileStream("Assets/WikiData/pinyin.tsv"));
        var pinyin=new Pinyin(reader);
        if(!Main.dedServ)PlayerQuery.Prepare();
        SearchIndex=new WikiSearchEngine(Repository.GetAllSummaries(),pinyin,
            ()=>ModContent.GetInstance<WikiClientConfig>().ShowModContent,
            ModLoader.Mods.ToDictionary(m => m.Name, m => m.DisplayNameClean, StringComparer.OrdinalIgnoreCase));
        Context=new CursorResolver(recipes);
        var config=ModContent.GetInstance<WikiClientConfig>();
        string bookmarkPath=Path.Combine(Main.SavePath,"ModConfigs","TerrariaInGameWiki_bookmarks.json");
        try{new AgentJournal(directory,bookmarkPath).Recover();}
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {mod.Logger.Warn("Wiki Agent 事务待恢复，保留记录以免覆盖已有数据。");}
        var history=new WikiHistoryManager(Repository,config.MaxHistoryEntries,bookmarkPath);
        history.Navigated+=entry=>OnEntryNavigated?.Invoke(entry);
        Pages=history;
        Cache=new(Path.Combine(Main.SavePath,"TerrariaInGameWiki","Cache"));
        var registry=ModWikiRegistry.Load(Path.Combine(Main.SavePath,"TerrariaInGameWiki","custom_mod_wikis.json"),message=>mod.Logger.Warn(message));
        online=new MediaWikiOnlineProvider(Cache,Repository,()=>ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback,
            registry,message=>mod.Logger.Info(message),null);
        Progression=new ProgressionAdvisor(Repository,TerrariaProgress.Capture,pinyin);
        todos=new TodoService(directory,Repository,TerrariaInventory.Create(),Progression,message=>mod.Logger.Warn(message));
        todos.RouteInventory = PlanningMaterials;
        planner=new PlannerService(directory,Repository,todos,message=>mod.Logger.Warn(message));
        int gameThread=Environment.CurrentManagedThreadId;
        void CheckGameThread()
        {
            if(Environment.CurrentManagedThreadId!=gameThread)
                throw new InvalidOperationException("请在游戏主线程采集摘要或应用提案。");
        }
        workshop=new TerrariaWorkshopStorage(recipes.StationIds);
        aiPlanner=new(directory,Repository,SearchEngine,planner,todos,()=>TerrariaAiContext.Capture(worldKey,this),()=>worldKey,CheckGameThread,agent:new AgentEnvironment(directory,Repository,SearchEngine,planner,todos,history,TileDisplayName,true,msg=>mod.Logger.Warn(msg)){GetBackpack=TerrariaInventory.Backpack,GetWorkstationStorage=()=>workshop.Capture(ModContent.GetInstance<WikiClientConfig>().CombineWorldWorkstations)});
        aiPlanner.Agent.Library=Library;
        aiPlanner.Agent.OnlineLookup=(query,token)=>online.FetchAsync(new(Title:query),token);
        aiPlanner.Agent.GetWorkshopAsync=token=>workshop.CaptureAsync(ModContent.GetInstance<WikiClientConfig>().CombineWorldWorkstations,Agent.Dispatcher,token);
        FieldTranslator=new(Terms,aiPlanner);
        NewMods=new(directory,aiPlanner.CompleteRawAsync,WikiArticleLanguage.Parse(Terraria.Localization.Language.ActiveCulture.Name));
        loadedMods=activeItems.Mods.Keys.ToArray();
        Insights=new(directory);
        Translator=new WikiTranslationService(directory,aiPlanner,msg=>mod.Logger.Warn(msg));
    }
    internal void SelectWorld(string? key)
    {
        if(key==null)PauseNewMods();
        scanLifetime.Cancel();scanLifetime.Dispose();scanLifetime=new();pendingWorldScan=null;
        cachedWorkshop=null;combinedMaterials=null;lastPersonal=null;magicWatch=null;
        Field.Load(key);
        todos.LoadWorld(key);
        planner.LoadWorld(key);
        Insights.Cancel();
        aiPlanner.WorldChanged();
        worldKey=key;
        todos.NotifyWorldChanged();
        planner.NotifyWorldChanged();
    }
    public IReadOnlyList<SearchHit> Search(string query,WikiEntryKind? kind=null,string? sourceMod=null,int limit=50)
    {
        if(!ModContent.GetInstance<WikiClientConfig>().ShowModContent)
        {
            if(sourceMod is not null && !string.Equals(sourceMod,"Terraria",StringComparison.OrdinalIgnoreCase)) return [];
            sourceMod="Terraria";
        }
        return SearchEngine.Search(query,kind,sourceMod,limit);
    }
    public WikiEntry? NavigateTo(WikiLinkTarget target) => History.NavigateTo(target);
    public IReadOnlyList<SearchHit> GetCurrentStageRecommendations(int limit=24,WorldProgressSnapshot? progress=null) =>
        Progression.GetCurrentStageRecommendations(limit,progress);
    public IReadOnlyList<SearchHit> Browse(string query,WikiBrowseCategory category,string? sourceMod=null,int limit=120) =>
        SearchEngine.Browse(query,category,sourceMod,limit);
    public Task<WikiEntry?> TryEnrichOnlineAsync(WikiEntry entry,CancellationToken cancellationToken=default) =>
        online.TryEnrichOnlineAsync(entry,cancellationToken);
    public Task<OnlineLookupResult> TryEnrichOnlineDetailedAsync(WikiEntry entry,CancellationToken cancellationToken=default) =>
        online.TryEnrichOnlineDetailedAsync(entry,cancellationToken);
    public WikiIconRef ResolveIcon(WikiIconRef icon)
    {
        if(icon.ModFullName is not string name) return icon;
        int? id=icon.Kind switch
        {
            WikiIconKind.Item when ModContent.TryFind<ModItem>(name,out var item) => item.Type,
            WikiIconKind.Npc when ModContent.TryFind<ModNPC>(name,out var npc) => npc.Type,
            WikiIconKind.Buff when ModContent.TryFind<ModBuff>(name,out var buff) => buff.Type,
            WikiIconKind.Tile when ModContent.TryFind<ModTile>(name,out var tile) => tile.Type,
            _ => null
        };
        return icon with { VanillaId=null, RuntimeId=id };
    }
    public void RequestToggle() => OnToggleWikiRequested?.Invoke();
    public void RequestQuickSearch() => OnQuickSearchRequested?.Invoke();
    public void RequestInspect()
    {
        if(Context.ResolveUnderCursor() is {} hit) OnInspectRequested?.Invoke(hit);
        else if(!Main.dedServ && !Main.gameMenu)
            Main.NewText(WikiL10n.T(
                "[百科] 未找到目标。请指向快捷栏、背包物品、掉落物、怪物、NPC、物块或增益。",
                "[Wiki] Point at a hotbar or inventory item, drop, enemy, NPC, tile or buff."), new Color(168, 206, 255));
    }
}

public sealed class WikiSystem : ModSystem
{
    private bool initialize;
    private bool worldChanged;
    public static event Action<WikiFacade>? Ready;
    public override void PostSetupRecipes() => initialize=!Main.dedServ;
    public override void OnWorldLoad()=>worldChanged=true;
    public override void OnWorldUnload()
    {
        worldChanged=false;
        WikiFacade.Instance?.SelectWorld(null);
        UI.WindowLayoutStore.Flush();
    }
    public override void UpdateUI(GameTime gameTime)
    {
        if(Main.dedServ || Main.gameMenu || Main.ItemDropsDB is null)return;
        WikiFacade.Instance?.CommitModTranslations();
        if(!worldChanged && !initialize){WikiFacade.Instance?.Agent.Dispatcher.Pump();return;}
        var world=Main.ActiveWorldFileData;
        string? key=world is not null && world.UniqueId!=Guid.Empty ? world.UniqueId.ToString("N") : Main.worldName;
        if(string.IsNullOrWhiteSpace(key)) return;
        bool first=initialize;
        if(first) WikiFacade.Instance=new WikiFacade(Mod);
        if(WikiFacade.Instance is not {} facade) return;
        facade.SelectWorld(key);
        initialize=false;
        worldChanged=false;
        if(first) Ready?.Invoke(facade);
    }
    public override void Unload()
    {
        UI.WindowLayoutStore.Flush();
        WikiFacade.Instance?.CloseAiPlanner();
        WikiFacade.Instance=null;
        Ready=null;
    }
}
