using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using ReLogic.OS;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiMainUIState : UIState
{
    public enum MainTab { Wiki, Progression, Todo, Planner, Ai, Settings, QuickAi, More }
    private enum FilterMode { All, Guides, Weapons, Equipment, Items, Bosses, Npcs, WorldAndMechanics, Bookmarks }
    private enum OnlineFetchState { Idle, Loading, Loaded, Unavailable, Disabled }
    [Flags] private enum ResizeEdge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    private sealed record EnrichCompletion(CancellationToken Token, string EntryId, OnlineLookupResult Result);
    private sealed record OnlineNavCompletion(int Generation, WikiLinkTarget Target, WikiEntry? Found);

    private WikiFacade? facade;
    private WikiEntry? currentEntry;
    private MainTab activeTab = MainTab.Wiki;
    private string? hintBeforeChat;
    private FilterMode filterMode = FilterMode.All;
    private string? selectedSourceMod;
    private string? pickerQuery,pickerSource;
    private const string SearchHint="名称、拼音、@模组、#说明";
    private string SearchLabel=>WikiUi.T(SearchHint,"Name / @mod / #effect");
    private string statusHint = WikiUi.T("支持拼音首字母(tlr)与空格多词","Use initials or space-separated keywords");
    private int totalEntryCount;
    private int offlineEntryCount;

    private OnlineFetchState onlineFetchState = OnlineFetchState.Idle;
    private string? onlineDetailMessage;
    private WikiEntry? expandedArticle;
    private bool parallelText;
    private bool preferOriginalTranslation;
    private WikiEntry? displayedForCompanion;
    internal WikiEntry? CompanionPage=>activeTab==MainTab.Wiki && currentEntry!=null?displayedForCompanion:null;
    private CancellationTokenSource? enrichCts;
    private readonly ConcurrentQueue<EnrichCompletion> pendingEnrichCompletions = new();
    private readonly ConcurrentQueue<OnlineNavCompletion> pendingOnlineNavs = new();
    private readonly List<CollapsibleSectionCard> currentSectionCards = [];

    private UIElement windowRoot = null!;
    private UIElement wikiContainer = null!;
    private ProgressionAdvisorView progressionView = null!;
    private TodoManagerView todoView = null!;
    private PlannerCanvasView plannerView = null!;

    private VanillaSearchInput searchInput = null!;
    private SmoothScrollList searchList = null!;
    private UIScrollbar searchScrollbar = null!;
    private SmoothScrollList detailList = null!;
    private UIScrollbar detailScrollbar = null!;
    private ExplorationTrailSidebar trailSidebar = null!;
    private bool nextNavigationIsLink;

    private long lastAiWait=-1;
    private readonly List<VanillaPillButton> tabButtons = [];
    private readonly List<VanillaPillButton> filterButtons = [];
    private VanillaIconButton homeButton = null!;
    private VanillaIconButton backButton = null!;
    private VanillaIconButton forwardButton = null!;
    private VanillaIconButton liteButton=null!,moreButton=null!;
    private MainTab lastAiTab=MainTab.Ai;
    private VanillaIconButton modFilterButton = null!;
    private VanillaIconButton aiButton = null!;
    private VanillaIconButton maximizeButton = null!;
    private VanillaIconButton closeButton = null!;

    private AdventureChatView chatPage=null!,quickAiPage=null!;
    private WikiSettingsView configPage=null!;
    internal ExplorationTrailSidebar AgentTrailView=>trailSidebar;
    internal string PageName=>activeTab switch{MainTab.Wiki=>"encyclopedia",MainTab.Todo=>"todo",MainTab.Planner=>"planner",
        MainTab.Progression=>"progression",MainTab.Ai=>"ai",MainTab.QuickAi=>"quick_ai",MainTab.Settings=>"settings",MainTab.More=>"more",_=>"encyclopedia"};
    internal string? DisplayedEntry=>currentEntry?.Id;
    internal bool ShowsChat=>activeTab==MainTab.Ai;
    internal bool ShowsQuickAi=>activeTab==MainTab.QuickAi;
    internal bool ShowsPlanner=>activeTab==MainTab.Planner;
    private bool draggingWindow;
    private Vector2 dragOffset;
    private bool isMaximized;
    private float restoreX = 100f;
    private float restoreY = 80f;
    private float restoreWidth = 1080f;
    private float restoreHeight = 650f;

    private ResizeEdge activeResizeEdge;
    private ResizeEdge hoverResizeEdge;
    private Vector2 resizeStartMouse;
    private Rectangle resizeStartRect;

    private bool draggingSplitter;
    private float splitterStartMouseX;
    private float splitterStartTrailWidth;

    private bool prevMouseLeft;
    private bool prevKeyUp;
    private bool prevKeyDown;
    private int keyboardSearchIndex = -1;
    private const int SearchPageSize = PlayerSearchResults.PageSize;
    private int searchPage;
    private PlayerSearchResults results = PlayerSearchResults.Empty;
    private VanillaIconButton previousResults = null!, nextResults = null!;
    private double lastHeaderClickTime;
    private bool windowPositioned;

    private float panelWidth = 1080f;
    private float panelHeight = 650f;
    private float lastDetailContentWidth = -1f;
    private const float SidebarWidth = 258f;
    private const float HeaderHeight = 44f;
    private const float FooterHeight = 26f;
    private const float SearchListTop = 200f;
    private const float SplitterWidth = 8f;
    private static float MinWindowWidth => Math.Min(860f, Math.Max(1f, Main.screenWidth - 16f));
    private static float MinWindowHeight => Math.Min(500f, Math.Max(1f, Main.screenHeight - 16f));

    public bool IsSearchFocused =>
        WikiTextField.Active != null || termAliases?.Focused==true || termName?.Focused==true || chatPage?.Focused==true || quickAiPage?.Focused==true || configPage?.Focused==true || searchInput?.Focused == true ||
        todoView?.IsAnyInputFocused == true ||
        plannerView?.IsAnyInputFocused == true;

    public bool TryCancelTransientMode()
    {
        if (windowPrompt != null) { DismissWindowPrompt(); return true; }
        if(activeTab==MainTab.Wiki && sheet!=Sheet.None){OpenSheet(Sheet.None);return true;}
        if(activeTab==MainTab.Wiki && (editorId!=null || confirmation!=null || incoming!=null || removingPack)){
            if(editorId!=null)LeaveGuide();
            confirmation=null;incoming=null;removingPack=false;RebuildDetailView();return true;
        }
        if (trailSidebar?.HasPendingGhost == true)
        {
            trailSidebar.CancelPendingGhost();
            statusHint = WikiUi.T("已取消自由放置虚影。","Placement cancelled.");
            return true;
        }
        if (activeTab == MainTab.Wiki && trailSidebar?.ClosePreview() == true) return true;
        if (todoView?.TryCancelTransientMode() == true)
            return true;
        if (plannerView?.TryCancelTransientMode() == true)
            return true;
        return false;
    }

    internal void FocusChatBoard(string[] nodes,Action returnToChat)
    {
        SwitchTab(MainTab.Planner);
        plannerView.FocusChatChange(nodes,returnToChat);
    }

    public void FocusPlannerAndFit()
    {
        SwitchTab(MainTab.Planner);
        plannerView?.FitAllNodes();
    }

    internal bool CheckRecipePreview(RecipeBuild job,ref int count)=>plannerView.CheckRecipePreview(job,ref count);
    internal void ClearRecipePreview()=>plannerView?.ClearRecipePreview();

    internal void FocusRecipePlan(IReadOnlyList<PlannerNode> nodes)
    {
        SwitchTab(MainTab.Planner);
        plannerView.FocusRecipePlan(nodes);
    }

    private void ConvertTodoTaskToPlanner(TodoTask task)
    {
        if (facade is null)
            return;

        var nodes = new List<PlannerImportNode>(1 + task.SubTasks.Count);
        var edges = new List<PlannerImportEdge>(task.SubTasks.Count);

        const string rootKey = "root";
        nodes.Add(new PlannerImportNode(
            rootKey,
            task.Title,
            task.Icon,
            task.LinkTarget,
            task.TargetItemId,
            task.TargetNpcId,
            task.RequiredCount,
            task.Note) {SelectedRecipe=task.SelectedRecipe,MaterialRequirement=task.MaterialRequirement});

        var subKeys = new HashSet<string>(task.SubTasks.Select(s => s.Id), StringComparer.Ordinal);
        foreach (TodoSubTask sub in task.SubTasks)
        {
            nodes.Add(new PlannerImportNode(
                sub.Id,
                sub.Title,
                sub.Icon,
                sub.LinkTarget,
                sub.TargetItemId,
                sub.TargetNpcId,
                sub.RequiredCount,
                sub.Note) {SelectedRecipe=sub.SelectedRecipe,MaterialRequirement=sub.MaterialRequirement});

            string parentKey = !string.IsNullOrEmpty(sub.ParentSubTaskId) && subKeys.Contains(sub.ParentSubTaskId)
                ? sub.ParentSubTaskId
                : rootKey;
            edges.Add(new PlannerImportEdge(sub.Id, parentKey, PlannerEdgeStyle.Arrow, ""));
        }

        PlannerBoard created = facade.Planner.CreateBoardFromSubgraph(task.Title, nodes, edges, verticalLayout: true);
        SwitchTab(MainTab.Planner);
        plannerView.FitAllNodes();
        statusHint = WikiUi.Format("已将待办树「{0}」（共 {1} 个节点）一键转为规划板！","Converted {0} to a board with {1} nodes.",task.Title,created.Nodes.Count);
    }

    public event Action<WikiLinkTarget>? OnKeyword;
    internal Rectangle Bounds=>windowRoot.GetDimensions().ToRectangle();
    internal bool IsMaximized=>isMaximized;
    internal void PlaceKeyword(WikiLinkTarget target)=>plannerView.BeginKeywordPlacement(target);
    public event Action? OnCloseRequested;
    public event Action? OnOpenAiPlannerRequested;
    public event Action<PlannerNode?>? OnOpenAiPlannerNodeRequested;

    public override void OnInitialize()
    {
        windowRoot = new UIElement();
        windowRoot.Width.Set(panelWidth, 0f);
        windowRoot.Height.Set(panelHeight, 0f);
        Append(windowRoot);

        homeButton = new VanillaIconButton(WikiUi.T("首页", "Home"), WikiUi.T("返回百科欢迎界面", "Return to Wiki home screen"), () =>
        {
            SwitchTab(MainTab.Wiki);
            ShowWelcomeScreen();
            SoundEngine.PlaySound(SoundID.MenuTick);
        });
        homeButton.Left.Set(10f, 0f);
        homeButton.Top.Set(8f, 0f);
        homeButton.Width.Set(44f, 0f);
        homeButton.Height.Set(28f, 0f);
        windowRoot.Append(homeButton);

        backButton = new VanillaIconButton("←", WikiUi.T("后退", "Back"), () =>
        {
            if (facade?.History.CanGoBack != true)return;
            if (facade.History.GoBack() is null && facade.History.CurrentEntryId is null)
                ShowWelcomeScreen();
            SwitchTab(MainTab.Wiki);
            SoundEngine.PlaySound(SoundID.MenuTick);
            UpdateNavButtons();
        });
        backButton.Left.Set(58f, 0f);
        backButton.Top.Set(8f, 0f);
        backButton.Width.Set(28f, 0f);
        backButton.Height.Set(28f, 0f);
        windowRoot.Append(backButton);

        forwardButton = new VanillaIconButton("→", WikiUi.T("前进", "Forward"), () =>
        {
            if (facade?.History.CanGoForward != true)return;
            if (facade.History.GoForward() is null && facade.History.CurrentEntryId is null)
                ShowWelcomeScreen();
            SwitchTab(MainTab.Wiki);
            SoundEngine.PlaySound(SoundID.MenuTick);
            UpdateNavButtons();
        });
        forwardButton.Left.Set(90f, 0f);
        forwardButton.Top.Set(8f, 0f);
        forwardButton.Width.Set(28f, 0f);
        forwardButton.Height.Set(28f, 0f);
        windowRoot.Append(forwardButton);

        AddMainTabButtons();

        aiButton = new VanillaIconButton(WikiUi.T("⚙ 配置", "⚙ Config"), WikiUi.T("百科与 AI 设置", "Wiki & AI Settings"), ()=>SwitchTab(MainTab.Settings));
        aiButton.Top.Set(8f, 0f);
        aiButton.Width.Set(52f, 0f);
        aiButton.Height.Set(28f, 0f);
        aiButton.HighlightGold = false;
        windowRoot.Append(aiButton);
        void Utility(VanillaIconButton button)
        {
            button.Top.Set(8f,0);button.Height.Set(28f,0);
            windowRoot.Append(button);
        }
        moreButton=new VanillaIconButton(WikiUi.T("更多","More"),WikiUi.T("翻译、资料库与运行诊断","Translation, library and diagnostics"),()=>SwitchTab(MainTab.More));
        liteButton=new VanillaIconButton(WikiUi.T("轻便","Lite"),WikiUi.T("切换轻便模式 · 在配置的按钮页自定义","Toggle Lite mode. Customize in Config → Buttons."),()=>{
            statusHint=configPage.ToggleLite();
            liteButton.HighlightGold=WikiButtonsUI.Light;
        }){StateColors=true};
        Utility(moreButton);
        Utility(liteButton);

        modFilterButton = new VanillaIconButton(WikiUi.T("来源:全部", "Mod: All"), WikiUi.T("点击切换筛选来源（原版 / 已装模组）", "Click to filter by source mod (Vanilla / Installed Mods)"), ToggleSourcePicker);
        previousResults = new VanillaIconButton("<", WikiUi.T("上一页 · PageUp", "Previous page · PageUp"), () => ChangeSearchPage(-1));
        nextResults = new VanillaIconButton(">", WikiUi.T("下一页 · PageDown", "Next page · PageDown"), () => ChangeSearchPage(1));
        foreach (var button in new[] { previousResults, nextResults })
        {
            button.Top.Set(174, 0);
            button.Width.Set(29, 0);
            button.Height.Set(21, 0);
        }
        previousResults.Left.Set(10, 0);
        nextResults.Left.Set(SidebarWidth - 35, 0);
        modFilterButton.Left.Set(10f, 0f);
        modFilterButton.Top.Set(140f, 0f);
        modFilterButton.Width.Set(SidebarWidth - 16f, 0f);
        modFilterButton.Height.Set(30f, 0f);
        modFilterButton.OnRightClick+=(_,_)=>{if((results.Source?.Id??selectedSourceMod) is {} id)ShowModHome(id);};

        maximizeButton = new VanillaIconButton(WikiUi.T("全屏", "Fullscreen"), WikiUi.T("切换全屏与窗口，也可双击顶栏空白处。", "Toggle fullscreen or double-click the title bar."), ToggleMaximize);
        maximizeButton.Top.Set(8f, 0f);
        maximizeButton.Width.Set(44f, 0f);
        maximizeButton.Height.Set(28f, 0f);
        windowRoot.Append(maximizeButton);

        closeButton = new VanillaIconButton("×", WikiUi.T("关闭百科", "Close Wiki"), () => OnCloseRequested?.Invoke());
        closeButton.Top.Set(8f, 0f);
        closeButton.Width.Set(28f, 0f);
        closeButton.Height.Set(28f, 0f);
        windowRoot.Append(closeButton);
        LayoutTabs();

        // Wiki tab container
        wikiContainer = new UIElement();
        wikiContainer.Top.Set(HeaderHeight + 2f, 0f);
        windowRoot.Append(wikiContainer);

        searchInput = new VanillaSearchInput {
            HintWhileFocused = true,
            ShowSearchIcon = true,
            Placeholder = SearchLabel
        };
        searchInput.Left.Set(10f, 0f);
        searchInput.Top.Set(8f, 0f);
        searchInput.Width.Set(SidebarWidth - 16f, 0f);
        searchInput.OnTextChanged += _ => RefreshSearchResults();
        searchInput.OnSubmitted += _ => OpenFirstSearchResult();
        searchInput.OnPageRequested += ChangeSearchPage;
        wikiContainer.Append(searchInput);

        AddPlanBFilterChips();
        wikiContainer.Append(modFilterButton);
        wikiContainer.Append(previousResults);
        wikiContainer.Append(nextResults);

        searchList = new SmoothScrollList { ManualSortMethod = static _ => { } };
        searchList.Left.Set(10f, 0f);
        searchList.Top.Set(SearchListTop, 0f);
        searchList.Width.Set(SidebarWidth - 36f, 0f);
        searchList.ListPadding = 4f;
        wikiContainer.Append(searchList);

        searchScrollbar = new UIScrollbar();
        searchScrollbar.Left.Set(SidebarWidth - 22f, 0f);
        searchScrollbar.Top.Set(SearchListTop + 2f, 0f);
        searchScrollbar.Width.Set(18f, 0f);
        searchList.SetScrollbar(searchScrollbar);
        wikiContainer.Append(searchScrollbar);

        // A long mod homepage must keep its authored section order, even above 16 rows.
        detailList = new SmoothScrollList { ManualSortMethod = static _ => { } };
        detailList.Left.Set(SidebarWidth + 12f, 0f);
        detailList.Top.Set(WindowBarHeight + 8f, 0f);
        detailList.ListPadding = 8f;
        wikiContainer.Append(detailList);

        detailScrollbar = new UIScrollbar();
        detailScrollbar.Top.Set(WindowBarHeight + 10f, 0f);
        detailScrollbar.Width.Set(20f, 0f);
        detailList.SetScrollbar(detailScrollbar);
        wikiContainer.Append(detailScrollbar);

        trailSidebar = new ExplorationTrailSidebar(
            onJumpToEntry: target => NavigateInternal(target, fromLink: false),
            onSaveAsNewBoard: subgraph =>
            {
                if (facade is null) return;
                PlannerBoard created = subgraph.SaveTo(facade.Planner);
                SwitchTab(MainTab.Planner);
                plannerView.FitAllNodes();
                statusHint = WikiUi.Format("已新建规划板「{0}」 · {1} 个节点","Created {0} · {1} nodes",created.Name,created.Nodes.Count);
            },
            onPasteToPlanner: subgraph =>
            {
                SwitchTab(MainTab.Planner);
                plannerView.BeginPasteSubgraph(subgraph);
            },
            onLayoutChanged: () =>
            {
                ApplyWindowGeometry(centerOnScreen: false);
                SaveWindowLayout();
            },
            onSizeTierChanged: _ => SaveWindowLayout(),
            onStatusMessage: msg => statusHint = msg,
            isAnyInputFocused: () => IsSearchFocused);
        AdventureLayout.Place(wikiContainer,windowBar,SidebarWidth+12,4,1,26);
        comparison.SetScrollbar(comparisonScroll);
        trailSidebar.Top.Set(WindowBarHeight + 2f, 0f);
        wikiContainer.Append(trailSidebar);

        progressionView = new ProgressionAdvisorView(
            onNavigateToWiki: target => OnKeyword?.Invoke(target),
            onStatusMessage: msg => statusHint = msg,
            onSwitchToPlanner: () => SwitchTab(MainTab.Planner));
        progressionView.AskOutfit=AskOutfit;
        progressionView.Top.Set(HeaderHeight + 2f, 0f);

        todoView = new TodoManagerView(
            onNavigateToWiki: target => OnKeyword?.Invoke(target),
            onStatusMessage: msg => statusHint = msg,
            onConvertToPlanner: ConvertTodoTaskToPlanner);
        todoView.Top.Set(HeaderHeight + 2f, 0f);

        plannerView = new PlannerCanvasView(
            onNavigateToWiki: target => { SwitchTab(MainTab.Wiki); NavigateTo(target); },
            onStatusMessage: msg => statusHint = msg);
        chatPage=new AdventureChatView(AiChatMode.FullK,target=>OnKeyword?.Invoke(target),()=>SwitchTab(MainTab.Settings),
            ()=>currentEntry==null?"":WikiUi.T("当前百科词条：","Current entry: ")+currentEntry.Title+" "+currentEntry.Summary[..Math.Min(160,currentEntry.Summary.Length)],
            onToggleMode:()=>SwitchTab(MainTab.QuickAi),
            toggleLabel:WikiUi.T("⇄ 快速模式","⇄ Quick"));
        quickAiPage=new AdventureChatView(AiChatMode.QuickTab,target=>OnKeyword?.Invoke(target),()=>SwitchTab(MainTab.Settings),()=>"",
            onToggleMode:()=>{if(FullAiWait>0)statusHint=WikiUi.T(WikiUi.T("完整 AI 冷却中：","Full AI cooldown: ")+AiVisitLimit.Countdown(FullAiWait),"Full AI cooldown: "+AiVisitLimit.Countdown(FullAiWait));else SwitchTab(MainTab.Ai);},
            toggleLabel:WikiUi.T("⇄ 完整模式","⇄ Full"));
        chatPage.OfflineGuide=quickAiPage.OfflineGuide=()=>SwitchTab(MainTab.Progression);
        quickAiPage.Top.Set(HeaderHeight+2,0);
        configPage=new WikiSettingsView(more=>SwitchTab(more?MainTab.More:MainTab.Settings));
        configPage.VisitEntry=id=>{SwitchTab(MainTab.Wiki);NavigateTo(new(EntryId:id));};
        configPage.PlanEntry=id=>{
            if(WikiButtonsUI.Has(WikiButton.BuildTree)&&facade?.Repository.GetById(id) is {} entry)GenerateCurrentEntryPlanTree(entry);
        };
        configPage.Question=prompt=>{
            if(FullAiWait>0){statusHint=WikiUi.T("完整 AI 暂不可用，请稍后再试。","Full AI is on cooldown. Try later.");return;}
            AskOutfit(prompt);
        };
        chatPage.Top.Set(HeaderHeight+2,0);configPage.Top.Set(HeaderHeight+2,0);
        plannerView.OnSizeTierChanged += _ => SaveWindowLayout();
        plannerView.OnOpenAiPlannerRequested += () => OnOpenAiPlannerRequested?.Invoke();
        plannerView.OnOpenAiPlannerNodeRequested += node => OnOpenAiPlannerNodeRequested?.Invoke(node);
        plannerView.Top.Set(HeaderHeight + 2f, 0f);

        ApplyWindowGeometry(centerOnScreen: true);
    }

    private void AddMainTabButtons()
    {
        (MainTab Tab,string Label,int Item)[] tabs =
        [
            (MainTab.Wiki, WikiUi.T("百科检索","Wiki"), ItemID.Book),
            (MainTab.Planner, WikiUi.T("规划板","Planner"), ItemID.GPS),
            (MainTab.Progression, WikiUi.T("时期推荐","Tier Guide"), ItemID.Compass),
            (MainTab.Todo, WikiUi.T("待办任务","Todo"), ItemID.GoldWatch),
            (MainTab.Ai, "AI", ItemID.CrystalBall)
        ];
        foreach(var (tab,label,item) in tabs)
        {
            MainTab captured = tab;
            var btn = new VanillaPillButton(label, () =>
            {
                SwitchTab(captured==MainTab.Ai ? (FullAiWait>0?MainTab.QuickAi:lastAiTab) : captured);
                SoundEngine.PlaySound(SoundID.MenuTick);
            });
            btn.Top.Set(8f,0);
            btn.Height.Set(28f,0);
            btn.Tag=captured;
            btn.NavIcon=new WikiIconRef(WikiIconKind.Item,item);
            tabButtons.Add(btn);
            if(ShowTab(tab,WikiButtonsUI.Visible,AdventureChat.Settings.AiEnabled))windowRoot.Append(btn);
        }
        UpdateTabHighlights();
    }

    internal void OpenButtonSettings()
    {
        SwitchTab(MainTab.Settings);
        configPage.OpenButtons();
    }

    internal void OpenAppearanceSettings()
    {
        SwitchTab(MainTab.Settings);
        configPage.OpenAppearance();
    }

    private WikiButton? previousButtons;
    private bool previousAi,previousReady;
    private AiPlannerSettings? checkedSettings;
    private static bool ShowTab(MainTab tab,WikiButton visible,bool ai)=>tab switch{
        MainTab.Progression=>(visible&WikiButton.Progression)!=0,
        MainTab.Todo=>(visible&WikiButton.Todo)!=0,
        MainTab.Planner=>(visible&WikiButton.Planner)!=0,
        MainTab.Ai=>ai && (visible&WikiButton.Ai)!=0,
        MainTab.QuickAi=>ai && (visible&WikiButton.QuickAi)!=0,
        _=>true
    };

    private void SyncButtons()
    {
        var visible=WikiButtonsUI.Visible;
        var settings=AdventureChat.Settings;
        if(previousButtons==visible && ReferenceEquals(checkedSettings,settings))return;
        checkedSettings=settings;
        bool ai=settings.AiEnabled;
        bool ready=ai && WikiTranslateBarElement.Ready;
        if(previousButtons==visible && previousAi==ai && previousReady==ready)return;
        bool refresh=previousButtons.HasValue;
        previousButtons=visible;previousAi=ai;previousReady=ready;
        if(!ai && (ShowsChat || ShowsQuickAi))SwitchTab(MainTab.Wiki);
        foreach(var button in tabButtons){
            bool show=ShowTab((MainTab)button.Tag!,visible,ai);
            if(show && button.Parent==null)windowRoot.Append(button);
            else if(!show && button.Parent!=null)button.Remove();
        }
        LayoutTabs();
        foreach(var button in tabButtons)if(button.Parent!=null)button.Recalculate();
        if(!refresh || facade==null || editorId!=null)return;
        if(!ShowSheet(sheet))CloseSheet();
        if(!WikiButtonsUI.Has(WikiButton.Insight))confirmingInsight=null;
        if(sheet==Sheet.Notes && termName!=null)draftText=termName.Text;
        float position=detailScrollbar.ViewPosition;
        RebuildDetailView(currentSectionCards.Select(c=>c.Collapsed).ToArray());
        detailScrollbar.ViewPosition=position;
    }

    public void SwitchTab(MainTab tab)
    {
        if (tab != MainTab.Wiki) DismissWindowPrompt();
        if (activeTab == tab && GetTabElement(tab).Parent is not null)
            return;

        WikiHover.Clear();
        if((tab is MainTab.Ai or MainTab.QuickAi) && !AdventureChat.Settings.AiEnabled)return;
        if(tab==MainTab.Ai && FullAiWait>0)return;
        if(ShowsChat)chatPage.Blur();
        if(ShowsQuickAi)quickAiPage.Blur();
        if(tab is MainTab.QuickAi or MainTab.Ai)lastAiTab=tab;
        if(activeTab is MainTab.Settings or MainTab.More)configPage.Leave();
        if(activeTab==MainTab.Planner){plannerView.CancelKeywordPlacement();plannerView.ClearChatReturn();}
        BlurSearch();
        if(tab is MainTab.Ai or MainTab.QuickAi)
        {
            if(activeTab is not (MainTab.Ai or MainTab.QuickAi))hintBeforeChat=statusHint;
            statusHint=tab==MainTab.Ai
                ?WikiUi.T("试试问「打下个 Boss，我还缺什么？」","Try asking “What do I need for the next boss?”")
                :WikiUi.T("试试问「铁锭能做什么？」","Try asking “What can I make with iron bars?”");
        }
        else if(hintBeforeChat!=null)
        {
            statusHint=hintBeforeChat;
            hintBeforeChat=null;
        }
        activeTab = tab;
        tipUntil=0;
        if(tab==MainTab.Planner && WikiButtonsUI.Reading.Hint("planner"))
            ReaderTip(WikiUi.T("右键拖动框选 · Ctrl+Z 撤销 · Ctrl+Y 重做","Right-drag to select · Ctrl+Z undo · Ctrl+Y redo"));
        if(tab==MainTab.Progression)statusHint=WikiUi.T("悬停查看材料与来源，右键查看百科。","Hover for materials and sources. Right-click to open the wiki.");
        if(tab==MainTab.Todo)statusHint=WikiUi.T("置顶需要追踪的任务，开启边角待办即可在游戏中查看。","Pin a task and turn on the HUD to see its materials while playing.");
        if(tab==MainTab.Planner)statusHint=WikiUi.T("悬停高亮路线，点击标签定位，按 F 高亮下一步。","Hover to trace a path, click a label to zoom in, or press F to highlight next steps.");
        if(tab==MainTab.More)statusHint=WikiUi.T("翻译、资料库与运行诊断","Translation, library and diagnostics");
        if(tab==MainTab.Settings)statusHint=WikiUi.T("本地检索、规划板和待办无需 AI。","Search, planning and tasks work without AI.");
        if(tab==MainTab.Wiki && currentEntry==null && guideMod==null)statusHint=StartHint();
        if(tab==MainTab.Wiki && currentEntry!=null && guideMod==null && sheet==Sheet.None)
            statusHint=EntryHint(currentEntry);
        UpdateTabHighlights();

        wikiContainer.Remove();
        progressionView.Remove();
        todoView.Remove();
        plannerView.Remove();chatPage.Remove();quickAiPage.Remove();configPage.Remove();
        if(tab is MainTab.Settings or MainTab.More)configPage.Open(tab==MainTab.More);

        windowRoot.Append(GetTabElement(tab));
        if (tab == MainTab.Progression)
            progressionView.Refresh(syncToCurrentStage: false);
        else if (tab == MainTab.Todo)
            todoView.RebuildTasks();

        ApplyWindowGeometry(centerOnScreen: false);
        // Background-tab saving leaves the current reader in place. Fit only
        // its newly saved board, and only once real canvas dimensions exist.
        if(tab==MainTab.Planner && pendingTrailFit is {} saved)
        {
            pendingTrailFit=null;
            if(facade?.Planner.ActiveBoardId==saved)plannerView.FitAllNodes();
        }
    }

    private UIElement GetTabElement(MainTab tab) => tab switch
    {
        MainTab.Ai => chatPage,
        MainTab.QuickAi => quickAiPage,
        MainTab.Settings or MainTab.More => configPage,
        MainTab.Progression => progressionView,
        MainTab.Todo => todoView,
        MainTab.Planner => plannerView,
        _ => wikiContainer
    };

    private void LayoutTabs()
    {
        // Keep utility buttons in place when switching window modes.
        static float Width(string text,float min)=>Math.Max(min,MathF.Ceiling(VanillaWikiTheme.MeasureText(text,.69f).X)+9);
        float home=Width(homeButton.Label,44);
        homeButton.Width.Set(home,0);
        backButton.Left.Set(home+14,0);
        forwardButton.Left.Set(home+46,0);
        float left=home+82,right=panelWidth-8;
        void Align(VanillaIconButton button,float width)
        {
            right-=width;
            button.Width.Set(width,0);
            button.Left.Set(right,0);
            right-=4;
        }
        Align(closeButton,28);
        Align(maximizeButton,Width(WikiUi.T("窗口","Window"),Width(WikiUi.T("全屏","Fullscreen"),46)));
        Align(aiButton,Width(aiButton.Label,52));
        Align(liteButton,Width(liteButton.Label,54));
        Align(moreButton,Width(moreButton.Label,48));

        var shown=tabButtons.Where(t=>t.Parent!=null).ToArray();
        if(shown.Length==0)return;
        float WidthFor(VanillaPillButton btn)=>Width(btn.Label,(MainTab)btn.Tag! switch
        {
            MainTab.Planner=>66,MainTab.Ai when btn.Disabled=>112,
            MainTab.Progression=>82,_=>74
        });
        float available=right-left-5*shown.Length-28; // leave a grip beside the last tab
        float plain=shown.Sum(WidthFor);
        bool wide=panelWidth>=1010 && available>=plain+24*shown.Length;
        float ratio=Math.Clamp(available/Math.Max(1f,plain+(wide?26:0)*shown.Length),.2f,1f);
        foreach(var btn in shown)
        {
            float w=(WidthFor(btn)+(wide?26:0))*ratio;
            btn.ShowNavIcon=wide;
            btn.Left.Set(left,0);
            btn.Width.Set(w,0);
            left+=w+5;
        }
    }

    private void UpdateTabHighlights()
    {
        if (moreButton != null) moreButton.HighlightGold=activeTab==MainTab.More;
        if (aiButton != null) aiButton.HighlightGold = activeTab == MainTab.Settings;
        foreach (VanillaPillButton btn in tabButtons)
            btn.Selected = btn.Tag is MainTab t && (t == activeTab || t==MainTab.Ai && ShowsQuickAi);
    }

    private void AddPlanBFilterChips()
    {
        // Plan B: clean 3x3 flat category grid (tall enough for crisp CJK centering!)
        (FilterMode Mode, string Label)[] chips =
        [
            (FilterMode.All, WikiUi.T("全部", "All")),
            (FilterMode.Guides, WikiUi.T("攻略", "Guides")),
            (FilterMode.Weapons, WikiUi.T("武器", "Weapons")),
            (FilterMode.Equipment, WikiUi.T("装备", "Gear")),
            (FilterMode.Items, WikiUi.T("物品", "Items")),
            (FilterMode.Bosses, "Boss"),
            (FilterMode.Npcs, "NPC"),
            (FilterMode.WorldAndMechanics, WikiUi.T("世界/机制", "World")),
            (FilterMode.Bookmarks, WikiUi.T("★收藏", "★Saved"))
        ];

        float totalW = SidebarWidth - 16f;
        float gap = 4f;
        float colW = (totalW - gap * 2f) / 3f;
        float rowH = 26f;

        for (int i = 0; i < chips.Length; i++)
        {
            int row = i / 3;
            int col = i % 3;
            FilterMode captured = chips[i].Mode;
            var btn = new VanillaPillButton(chips[i].Label, () =>
            {
                filterMode = captured;
                UpdateFilterChipHighlights();
                RefreshSearchResults();
                SoundEngine.PlaySound(SoundID.MenuTick);
            });
            btn.Left.Set(10f + col * (colW + gap), 0f);
            btn.Top.Set(48f + row * (rowH + 4f), 0f);
            btn.Width.Set(colW, 0f);
            btn.Height.Set(rowH, 0f);
            btn.Tag = captured;
            filterButtons.Add(btn);
            wikiContainer.Append(btn);
        }
        UpdateFilterChipHighlights();
    }

    public void BindFacade(WikiFacade wikiFacade)
    {
        if(facade!=null)facade.Todos.Changed-=RefreshEntryPins;
        facade = wikiFacade;
        facade.Todos.Changed+=RefreshEntryPins;
        totalEntryCount = 0;
        offlineEntryCount = 0;
        foreach (WikiEntry e in facade.Repository.GetAllSummaries())
        {
            totalEntryCount++;
            if (e.Source.Origin == WikiOrigin.Offline && e.Sections.Count > 0)
                offlineEntryCount++;
        }

        trailSidebar.BindFacade(wikiFacade);
        progressionView.BindFacade(wikiFacade);
        todoView.BindFacade(wikiFacade);
        plannerView.BindFacade(wikiFacade);

        RefreshSearchResults();

        if (currentEntry is null)
            ShowWelcomeScreen();
        UpdateNavButtons();
    }

    public void UnbindFacade()
    {
        if(facade!=null)facade.Todos.Changed-=RefreshEntryPins;
        CancelPendingEnrich();
        todoView?.Unbind();
        plannerView?.Unbind();
        facade = null;
    }

    private static long FullAiWait=>AiVisitPlayer.Current?.WaitSeconds(AiVisitPlayer.Now)??0;
    public void OnOpened(bool autoFocusSearch = false)
    {
        if(ShowsChat && (FullAiWait>0 || !AdventureChat.Settings.AiEnabled))SwitchTab(MainTab.Wiki);
        if (!windowPositioned)
        {
            WindowLayoutState saved = WindowLayoutStore.Load();
            trailSidebar.Collapsed = saved.TrailCollapsed;
            // Migrate the old fixed default; never shrink a custom width on a narrow window.
            bool auto = saved.AutoTrailWidth ?? (!saved.HasSavedBounds || Math.Abs(saved.TrailWidth-268f)<.5f);
            trailSidebar.ManualWidth = auto ? null : saved.TrailWidth;
            trailSidebar.SizeTier = saved.TrailSizeTier;
            plannerView.SizeTier = saved.PlannerSizeTier;

            if (saved.HasSavedBounds)
            {
                restoreWidth = Math.Clamp(saved.RestoreWidth, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
                restoreHeight = Math.Clamp(saved.RestoreHeight, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));
                restoreX = Math.Clamp(saved.RestoreX, 8f, Math.Max(8f, Main.screenWidth - restoreWidth - 8f));
                restoreY = Math.Clamp(saved.RestoreY, 8f, Math.Max(8f, Main.screenHeight - restoreHeight - 8f));
                isMaximized = saved.IsMaximized;

                if (isMaximized)
                {
                    SetFullscreenBounds();
                }
                else
                {
                    panelWidth = Math.Clamp(saved.Width, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
                    panelHeight = Math.Clamp(saved.Height, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));
                    windowRoot.Left.Set(Math.Clamp(saved.X, 8f, Math.Max(8f, Main.screenWidth - panelWidth - 8f)), 0f);
                    windowRoot.Top.Set(Math.Clamp(saved.Y, 8f, Math.Max(8f, Main.screenHeight - panelHeight - 8f)), 0f);
                }
                UpdateMaximizeButtonLabel();
                ApplyWindowGeometry(centerOnScreen: false);
            }
            else
            {
                float scale = ModContent.GetInstance<WikiClientConfig>()?.DefaultPanelScale ?? 1f;
                panelWidth = Math.Clamp(1080f * scale, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 28f));
                panelHeight = Math.Clamp(650f * scale, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 28f));
                restoreWidth = panelWidth;
                restoreHeight = panelHeight;
                ApplyWindowGeometry(centerOnScreen: true);
                restoreX = windowRoot.Left.Pixels;
                restoreY = windowRoot.Top.Pixels;
            }
            windowPositioned = true;
        }
        else
        {
            ApplyWindowGeometry(centerOnScreen: false);
        }

        RestoreSearchPage(searchPage,searchScrollbar.ViewPosition);
        if (currentEntry is null && activeTab == MainTab.Wiki && guideMod == null)
            ShowWelcomeScreen();
        else if (activeTab == MainTab.Progression)
            progressionView.Refresh(syncToCurrentStage: false);
        else if (activeTab == MainTab.Todo)
            todoView.RebuildTasks();

        if (autoFocusSearch && activeTab == MainTab.Wiki)
        {
            Main.clrInput();
            searchInput.Focus();
        }
    }

    public void OnClosed()
    {
        DismissWindowPrompt();
        navigationGeneration++;
        if(activeTab==MainTab.QuickAi)quickAiPage.Blur();
        plannerView?.ClearChatReturn();
        plannerView?.CancelKeywordPlacement();
        if(activeTab is MainTab.Settings or MainTab.More)configPage.Leave();
        CancelPendingEnrich();
        BlurSearch();
        draggingWindow = false;
        activeResizeEdge = ResizeEdge.None;
        draggingSplitter = false;
        SaveWindowLayout();
    }

    private void ToggleMaximize()
    {
        if (isMaximized)
        {
            isMaximized = false;
            panelWidth = Math.Clamp(restoreWidth, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
            panelHeight = Math.Clamp(restoreHeight, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));
            windowRoot.Left.Set(Math.Clamp(restoreX, 8f, Math.Max(8f, Main.screenWidth - panelWidth - 8f)), 0f);
            windowRoot.Top.Set(Math.Clamp(restoreY, 8f, Math.Max(8f, Main.screenHeight - panelHeight - 8f)), 0f);
        }
        else
        {
            restoreX = windowRoot.Left.Pixels;
            restoreY = windowRoot.Top.Pixels;
            restoreWidth = panelWidth;
            restoreHeight = panelHeight;
            isMaximized = true;
        }

        UpdateMaximizeButtonLabel();
        ApplyWindowGeometry(centerOnScreen: false);
        SaveWindowLayout();
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void UpdateMaximizeButtonLabel()
    {
        if (maximizeButton is not null)
            maximizeButton.Label = isMaximized ? WikiUi.T("窗口","Window") : WikiUi.T("全屏","Fullscreen");
    }

    private void SaveWindowLayout()
    {
        if (!windowPositioned || windowRoot is null)
            return;

        float curX = isMaximized ? restoreX : windowRoot.Left.Pixels;
        float curY = isMaximized ? restoreY : windowRoot.Top.Pixels;
        float curW = isMaximized ? restoreWidth : panelWidth;
        float curH = isMaximized ? restoreHeight : panelHeight;

        WindowLayoutState existing = WindowLayoutStore.Load();
        WindowLayoutStore.Save(existing with
        {
            HasSavedBounds = true,
            X = curX,
            Y = curY,
            Width = curW,
            Height = curH,
            IsMaximized = isMaximized,
            RestoreX = curX,
            RestoreY = curY,
            RestoreWidth = curW,
            RestoreHeight = curH,
            TrailWidth = trailSidebar?.ManualWidth ?? trailSidebar?.ExpandedWidth ?? 324f,
            AutoTrailWidth = trailSidebar?.ManualWidth == null,
            TrailCollapsed = trailSidebar?.Collapsed ?? false,
            TrailSizeTier = trailSidebar?.SizeTier ?? 2,
            PlannerSizeTier = plannerView?.SizeTier ?? 2
        });
    }

    public void BlurSearch()
    {
        BlurTerms();
        searchInput?.Blur();
        todoView?.BlurInput();
        plannerView?.BlurInput();chatPage?.Blur();quickAiPage?.Blur();
    }

    public void ShowStatusMessage(string message) => statusHint = message;

    internal void SetupTranslation()=>AskOutfit("");
    internal void RefreshTranslation()
    {
        configPage.RefreshTranslation();
        if(currentEntry==null)return;
        float position=detailScrollbar.ViewPosition;
        preferOriginalTranslation=false;
        RebuildDetailView(currentSectionCards.Select(card=>card.Collapsed).ToArray());
        detailScrollbar.ViewPosition=position;
    }
    private void AskOutfit(string prompt)
    {
        var settings=AdventureChat.Settings;
        if(!settings.AiEnabled || !AiPlannerService.IsConfigured(settings) || prompt.Length==0)
        {
            SwitchTab(MainTab.Settings);
            configPage.OpenConnection();
            return;
        }
        if(FullAiWait>0)
        {
            SwitchTab(MainTab.QuickAi);
            quickAiPage.PrepareLoadout(prompt);
            return;
        }
        SwitchTab(MainTab.Ai);
        chatPage.PrepareLoadout(prompt);
    }

    public void ShowWelcomeScreen()
    {
        RememberReading();
        navigationGeneration++;
        facade?.Pages.VisitHome();
        LeaveGuide();
        CancelPendingEnrich();
        currentEntry = null;
        LayoutWindowBar();
        UpdateNavButtons();
        UpdateSearchSelectionHighlight();
        RebuildWelcomeView();
        statusHint = StartHint();
    }

    private static string StartHint()
    {
        if(!WikiButtonsUI.Has(WikiButton.BuildTree))
            return WikiUi.T("按名称搜索，查配方、掉落和用途。","Search recipes, drops and uses by name.");
        if(!WikiButtonsUI.Has(WikiButton.TrackRecipe))
            return WikiUi.T("搜「火把」，点「生成规划图」展开合成树。","Search for Torch and click Build tree to see its ingredients.");
        return WikiUi.T("先查一件物品，点击「生成规划图」看合成树，或用「+追踪配方」追踪材料。",
            "Pick an item. Build tree maps its ingredients. + Recipe tracks them in your task list.");
    }

    public void NavigateTo(WikiLinkTarget target) => NavigateInternal(target, fromLink: true);

    private void NavigateInternal(WikiLinkTarget target, bool fromLink)
    {
        if (facade is null)
            return;
        if (activeTab != MainTab.Wiki)
            SwitchTab(MainTab.Wiki);

        int generation = ++navigationGeneration;
        nextNavigationIsLink = fromLink;
        WikiEntry? entry = facade.NavigateTo(target);
        // History.Navigated synchronously calls ShowEntry, including on back/forward.
        if (entry is not null) return;
        nextNavigationIsLink = false;

        if (ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback && !string.IsNullOrWhiteSpace(target.Title))
        {
            statusHint = WikiUi.Format("本地未收录「{0}」，正在尝试联网查找...","Looking up {0} online…",target.Title);
            WikiFacade captured = facade;
            _ = Task.Run(async () =>
            {
                try
                {
                    WikiEntry? onlineEntry = await captured.Online.FetchAsync(target).ConfigureAwait(false);
                    pendingOnlineNavs.Enqueue(new OnlineNavCompletion(generation, target, onlineEntry));
                }
                catch
                {
                    pendingOnlineNavs.Enqueue(new OnlineNavCompletion(generation, target, null));
                }
            });
            return;
        }

        statusHint = $"未找到目标词条：{target.Title ?? WikiUi.T("未知词条","Unknown entry")}";
    }

    private string EntryHint(WikiEntry entry)=>WikiUi.Format("当前：{0}  ·  {1}（{2}）  ·  库容 {3}","{0}  ·  {1} ({2})  ·  {3} entries",
        entry.Title,entry.Source.Origin==WikiOrigin.Offline?WikiUi.T("离线","Offline"):VanillaWikiTheme.GetOriginLabel(entry.Source.Origin),entry.SourceMod,totalEntryCount);

    public void ShowEntry(WikiEntry entry)
    {
        DismissWindowPrompt();
        RememberReading();
        navigationGeneration++;
        LeaveGuide();
        CancelPendingEnrich();
        bool fromLink = nextNavigationIsLink;
        nextNavigationIsLink = false;
        currentEntry = entry;
        revealTools=false;
        if(!WikiUISystem.ApplyingAgentPage && entry.RuntimeData?.Item!=null)
        {
            var prefs=WikiButtonsUI.Reading;
            prefs.Visit();
            if(!fromLink && !practicing && prefs.Hint("lookup"))
                ReaderTip(WikiUi.Format("鼠标指向背包或快捷栏物品，按 {0} 直接查词。","Point at an inventory or hotbar item and press {0} to inspect.",WikiKeybinds.Label("InspectUnderCursor")));
        }
        LayoutWindowBar();
        expandedArticle=null;
        parallelText=false;
        preferOriginalTranslation = false;
        if(!WikiUISystem.ApplyingAgentPage)trailSidebar?.RecordVisit(entry, fromLink);
        onlineFetchState = entry.Sections.Count > 0 ? OnlineFetchState.Loaded : OnlineFetchState.Idle;
        statusHint = EntryHint(entry);
        UpdateNavButtons();
        RebuildDetailView();
        UpdateSearchSelectionHighlight();

        if (!WikiUISystem.ApplyingAgentPage && entry.Sections.Count == 0)
            TriggerOnlineEnrich(entry, isManualRetry: false);
        ResumeReading();
        detailList.SyncToScrollbar();
    }

    private void CancelPendingEnrich()
    {
        if (enrichCts is not null)
        {
            try { enrichCts.Cancel(); } catch { }
            enrichCts.Dispose();
            enrichCts = null;
        }
        while (pendingEnrichCompletions.TryDequeue(out _)) { }
    }

    private bool manualRefresh;
    private long enrichStarted;
    private void TriggerOnlineEnrich(WikiEntry targetEntry, bool isManualRetry)
    {
        if (facade is null)
            return;

        if (!ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback)
        {
            onlineFetchState = OnlineFetchState.Disabled;
            if (isManualRetry)
            {
                statusHint = WikiUi.T("已在模组配置中关闭联网兜底（EnableOnlineFallback）。","Online fallback disabled in settings.");
                RebuildDetailView();
            }
            return;
        }

        CancelPendingEnrich();
        if(isManualRetry)RememberReading();
        onlineFetchState = OnlineFetchState.Loading;
        onlineDetailMessage = null;
        if(isManualRetry)statusHint=WikiUi.T("正在刷新此词条…","Refreshing this entry…");
        RebuildDetailView();
        if(isManualRetry)ResumeReading();

        var cts = new CancellationTokenSource();
        enrichCts = cts;
        manualRefresh=isManualRetry;
        enrichStarted=Environment.TickCount64;
        CancellationToken token = cts.Token;
        WikiFacade capturedFacade = facade;

        _ = Task.Run(async () =>
        {
            try
            {
                OnlineLookupResult lookup = await (isManualRetry ? capturedFacade.RefreshArticleAsync(targetEntry,token) : capturedFacade.TryEnrichOnlineDetailedAsync(targetEntry, token)).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    pendingEnrichCompletions.Enqueue(new EnrichCompletion(token,targetEntry.Id, lookup));
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                if (!token.IsCancellationRequested)
                    pendingEnrichCompletions.Enqueue(new EnrichCompletion(token,targetEntry.Id, new OnlineLookupResult(OnlineLookupStatus.NetworkOrRateLimited, targetEntry, WikiUi.T("联网查询发生异常，已保留实时数据。","Online lookup failed. Showing game data."))));
            }
        }, token);
    }

    private void ProcessPendingOnlineCompletions()
    {
        while (pendingEnrichCompletions.TryDequeue(out EnrichCompletion? completion))
        {
            if (completion.Token.IsCancellationRequested || editorId!=null || currentEntry is null || completion.EntryId != currentEntry.Id)
                continue;

            RememberReading();
            OnlineLookupResult res = completion.Result;
            ArticleTools.Record(currentEntry.SourceMod,res,enrichStarted);
            if (res.Status == OnlineLookupStatus.Success && res.Entry is { } enriched && enriched.Sections.Count > 0)
            {
                bool original=ReferenceEquals(expandedArticle,currentEntry);
                currentEntry = facade?.Repository.GetById(enriched.Id) is {Names:not null} localized
                    ?localized with {Summary=enriched.Summary,Sections=enriched.Sections,Source=enriched.Source}:enriched;
                expandedArticle=original ? currentEntry : null;
                onlineFetchState = OnlineFetchState.Loaded;
                onlineDetailMessage = null;
                if(manualRefresh)statusHint=res.FallbackPreserved
                    ? WikiUi.T("未找到更新的中文正文，保留已有中文。","Kept the cached Chinese article.")
                    : WikiUi.T("词条已刷新","Article refreshed");
                RebuildDetailView();
            }
            else if (res.Status == OnlineLookupStatus.Disabled)
            {
                onlineFetchState = OnlineFetchState.Disabled;
                onlineDetailMessage = res.Message;
                statusHint = res.Message;
                RebuildDetailView();
            }
            else
            {
                onlineFetchState = OnlineFetchState.Unavailable;
                onlineDetailMessage = string.IsNullOrWhiteSpace(res.Message)
                    ? WikiUi.T("未能从官方 wiki.gg 获取到对应正文，已保留可读取的游戏数据。","No matching wiki.gg page. Showing game data.")
                    : res.Message;
                if(manualRefresh)statusHint=WikiUi.T("刷新失败，已保留当前内容。","Refresh failed. Keeping the current content.");
                RebuildDetailView();
            }
            ResumeReading();
        }

        while (pendingOnlineNavs.TryDequeue(out OnlineNavCompletion? nav))
        {
            if (nav.Generation != navigationGeneration) continue;
            if (nav.Found is { } found)
            {
                SwitchTab(MainTab.Wiki);
                ShowEntry(found);
            }
            else
            {
                statusHint = $"未在本地或联网 Wiki 中找到词条：{nav.Target.Title ?? WikiUi.T("未知词条","Unknown entry")}";
            }
        }
    }

    private void ToggleSourcePicker()
    {
        if(facade==null)return;
        if(pickerQuery!=null)
        {
            string restore=pickerQuery;
            pickerQuery=null;pickerSource=null;searchInput.Placeholder=SearchLabel;
            searchInput.SetText(restore,false);
        }
        else
        {
            pickerQuery=searchInput.Text;
            pickerSource=results.Source?.Id ?? selectedSourceMod;
            pickerKeywords=results.IsModQuery?results.Keywords:searchInput.Text;
            searchInput.Placeholder=WikiUi.T("搜索模组名，点击下方选择","Find a mod");
            searchInput.SetText("",false);
        }
        RefreshSearchResults();
        searchInput.Focus();
    }
    private string pickerKeywords="";
    private void ChooseSource(ModSource source)
    {
        if(pickerQuery!=null)
        {
            selectedSourceMod=source.Id==""?null:source.Id;
            pickerQuery=null;pickerSource=null;
            searchInput.Placeholder=SearchLabel;
            searchInput.SetText(pickerKeywords,false);
            RefreshSearchResults();
        }
        else searchInput.SetText(results.Select(source));
        if(source.Id is not ("" or "Terraria") && string.IsNullOrWhiteSpace(results.Keywords))ShowModHome(source.Id);
        else if(guideMod!=null)ShowWelcomeScreen();
        searchInput.Focus();
    }

    private void UpdateModFilterLabel()
    {
        if(modFilterButton==null)return;
        var source=results.Source??facade?.SearchIndex.Source(pickerQuery!=null?pickerSource:selectedSourceMod);
        bool picking=pickerQuery!=null;
        modFilterButton.Label=picking?WikiUi.T("取消选择","Cancel")
            :results.Choices.Length>0?WikiUi.T("选择模组","Select mod")
            :source==null?WikiUi.T("全部来源","All sources")
            :source.Id=="Terraria"?WikiUi.T("原版","Vanilla"):source.Name;
        modFilterButton.SourceIcon=picking?"":source?.Id??"";
        modFilterButton.HighlightGold=source!=null || results.IsModQuery;
        int pages=Math.Max(1,(results.Count+SearchPageSize-1)/SearchPageSize);
        int matches=results.MatchCount<0?results.Count:results.MatchCount;
        modFilterButton.Caption=matches==1?WikiUi.T("1 条    ·    第 1 / 1 页","1 result   ·   1 / 1"):
            WikiUi.Format("{0} 条    ·    第 {1} / {2} 页","{0} results   ·   {1} / {2}",matches,searchPage+1,pages);
        modFilterButton.Tooltip=(source==null?"":$"{source.Name}  @{source.Id}\n")+
            WikiUi.T("左键选择来源，右键进入模组首页。试试 @灾厄 #移动速度","Choose source. Right-click for mod home. Try @mod #speed.");
        previousResults.Enabled = searchPage > 0;
        nextResults.Enabled = searchPage + 1 < pages;
    }

    private void ChangeSearchPage(int direction)
    {
        int next = searchPage + direction;
        if (next < 0 || next * SearchPageSize >= results.Count) return;
        searchPage = next;
        RenderSearchPage();
    }

    private void UpdateFilterChipHighlights()
    {
        foreach (VanillaPillButton btn in filterButtons)
            btn.Selected = btn.Tag is FilterMode m && m == filterMode;
    }

    // A context click must target the clicked row, even if another entry is open.
    private void ToggleEntryBookmark(WikiEntry entry)
    {
        if(facade==null)return;
        // Legacy non-item bookmarks remain removable from the results list.
        if(entry.Kind!=WikiEntryKind.Item && !facade.History.IsBookmarked(entry.Id))return;
        bool saved;
        try{saved=facade.History.ToggleBookmark(entry.Id);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            statusHint=WikiUi.T("无法保存收藏，请检查本地文件权限。","Could not save bookmarks. Check file permissions.");
            return;
        }
        SoundEngine.PlaySound(SoundID.MenuTick);
        UpdateNavButtons();
        if(filterMode==FilterMode.Bookmarks)
        {
            float offset=searchScrollbar.ViewPosition;
            int page=searchPage;
            RefreshSearchResults();
            int last=Math.Max(0,(results.Count-1)/SearchPageSize);
            if(Math.Min(page,last)>0){searchPage=Math.Min(page,last);RenderSearchPage();}
            searchScrollbar.ViewPosition=offset;
            searchList.SyncToScrollbar();
        }
        if(currentEntry==null && guideMod==null)RebuildWelcomeView();
        statusHint=saved?WikiUi.Format("已收藏：{0}","Saved: {0}",entry.Title)
            :WikiUi.Format("已取消收藏：{0}","Removed bookmark: {0}",entry.Title);
    }

    private void UpdateNavButtons()
    {
        if (backButton is null || forwardButton is null)
            return;
        backButton.Enabled = facade?.History.CanGoBack == true;
        forwardButton.Enabled = facade?.History.CanGoForward == true;
    }

    internal static string TileCaption(SearchHit hit)=>(hit.Expanded?"▼ ":"▶ ")+WikiUi.Format("{0} 种图格","{0} tile variants",hit.TileVariants)+" · "+global::TerrariaInGameWiki.UI.GuideText.ModName(hit.SourceMod);
    private readonly TileGroups tileGroups=new();
    private void ToggleTiles(SearchHit hit)
    {
        float offset=searchScrollbar.ViewPosition;
        results=tileGroups.Toggle(hit.EntryId);
        RenderSearchPage();
        searchScrollbar.ViewPosition=offset;
        searchList.SyncToScrollbar();
    }
    private void RefreshSearchResults()
    {
        if (facade is null || searchList is null)
            return;

        string query = searchInput?.Text?.Trim() ?? "";
        var category = filterMode switch
        {
            FilterMode.Guides => WikiBrowseCategory.Guides,
            FilterMode.Weapons => WikiBrowseCategory.Weapons,
            FilterMode.Equipment => WikiBrowseCategory.Equipment,
            FilterMode.Items => WikiBrowseCategory.Items,
            FilterMode.Bosses => WikiBrowseCategory.Bosses,
            FilterMode.Npcs => WikiBrowseCategory.Npcs,
            FilterMode.WorldAndMechanics => WikiBrowseCategory.WorldAndMechanics,
            _ => WikiBrowseCategory.All
        };
        if(pickerQuery!=null)
        {
            var options=facade.SearchIndex.Sources(query.TrimStart('@','＠'));
            if(query.Length==0)options=[new("",WikiUi.T("全部来源","All sources"),options.Sum(o=>o.Count)),..options];
            results=new([],options,null,pickerKeywords,true);
        }
        else results = tileGroups.Reset(facade.SearchIndex.BrowseForPlayer(query, category, selectedSourceMod,
            filterMode == FilterMode.Bookmarks ? facade.History.GetBookmarks() : null),filterMode!=FilterMode.Bookmarks);
        searchPage = 0;
        RenderSearchPage();
    }

    private void RenderSearchPage()
    {
        if (facade == null) return;
        UpdateModFilterLabel();
        searchList.Clear();
        keyboardSearchIndex = -1;
        int start = searchPage * SearchPageSize;
        var rows = new List<UIElement>();
        for (int i = start; i < Math.Min(start + SearchPageSize, results.Count); i++)
        {
            if (results.Choices.Length > 0)
            {
                var choice = results.Choices[i];
                var option=new SearchResultRow(choice,()=>ChooseSource(choice)){
                    ActiveSource=choice.Id==(pickerSource??selectedSourceMod??"") };
                option.OnRightClick+=(_,_)=>{ChooseSource(choice);ShowModHome(choice.Id);};
                rows.Add(option);
                continue;
            }
            var hit = results.Hits[i];
            if(hit.TileVariants>0)
            {
                rows.Add(new SearchResultRow(hit,false,false,()=>ToggleTiles(hit)));
                continue;
            }
            var entry=facade.Repository.GetById(hit.EntryId);
            if(entry?.RuntimeData?.Tile?.PlacedBy.FirstOrDefault() is >0 and int placed &&
                facade.Repository.ResolveLink(new(ItemId:placed)) is {} tileItem && tileItem.Title!=hit.Title)
                hit=hit with { EnglishTitle=tileItem.Title };
            bool offline = entry?.Source.Origin == WikiOrigin.Offline;
            var row=new SearchResultRow(hit, offline, hit.EntryId == currentEntry?.Id, () =>
                NavigateInternal(new WikiLinkTarget(EntryId: hit.EntryId), fromLink: false))
                { ShowInitial=i==start || results.Hits[i-1].InitialLetter!=hit.InitialLetter };
            row.OnRightClick+=(_,_)=>{if(facade.Repository.GetById(hit.EntryId) is {} e)ToggleEntryBookmark(e);};
            rows.Add(row);
        }
        if (rows.Count == 0)
        {
            bool canReset=pickerQuery==null && (filterMode!=FilterMode.All ||
                (selectedSourceMod!=null && !results.IsModQuery));
            string hint=canReset?WikiUi.T("当前筛选下没有结果。","No matches with these filters."):results.EmptyHint;
            var empty = new InlineFlowElement([new TextInline(hint, HexColor: "#A4B3D6")], NavigateTo, 0.78f);
            empty.Reflow(SidebarWidth - 46f);
            rows.Add(empty);
            if(canReset)
            {
                var reset=new VanillaIconButton(WikiUi.T("清除筛选","Clear filters"),
                    WikiUi.T("保留搜索文字，重新查找","Keep your search and try again"),()=>{
                        filterMode=FilterMode.All;
                        if(!results.IsModQuery)selectedSourceMod=null;
                        UpdateFilterChipHighlights();
                        RefreshSearchResults();
                        searchInput.Focus();
                    });
                reset.Width.Set(-4f,1f);
                reset.Height.Set(30f,0);
                rows.Add(reset);
            }
        }
        searchList.AddRange(rows);
        searchList.Recalculate();
        searchScrollbar.ViewPosition = 0;
        searchList.SyncToScrollbar();
    }

    private void UpdateSearchSelectionHighlight()
    {
        if (searchList is null)
            return;
        foreach (UIElement item in searchList)
        {
            if (item is SearchResultRow row)
                row.Selected = row.EntryId != null && row.EntryId == currentEntry?.Id;
        }
    }

    private void OpenFirstSearchResult()
    {
        if (searchList is null)
            return;
        List<SearchResultRow> rows = searchList.OfType<SearchResultRow>().ToList();
        if(keyboardSearchIndex<0 && results.IsModQuery && results.Source is {Id:not "Terraria"} mod &&
            string.IsNullOrEmpty(results.Keywords) && pickerQuery==null){
            ShowModHome(mod.Id);return;
        }
        if (rows.Count == 0)
            return;
        int idx = (keyboardSearchIndex >= 0 && keyboardSearchIndex < rows.Count) ? keyboardSearchIndex : 0;
        if (rows[idx].EntryId is not { } id)
        {
            rows[idx].ActivateResult();
            return;
        }
        NavigateTo(new WikiLinkTarget(EntryId: id));
        searchInput.Blur();
    }

    private void RebuildWelcomeView()
    {
        if (detailList is null || facade is null)
            return;

        detailList.Clear();
        currentSectionCards.Clear();
        detailScrollbar.ViewPosition = 0f;

        detailList.Add(new WelcomeBannerCard(totalEntryCount, offlineEntryCount));
        if(WikiButtonsUI.Reading.OfferTour && facade.Repository.ResolveLink(new(ItemId:ItemID.IronBar)) is {} sample)
            Commands(2,(WikiUi.T("试一试 · 查铁锭配方","Try it · Iron Bar"),()=>{
                filterMode=FilterMode.All;
                pickerQuery=pickerSource=selectedSourceMod=null;
                searchInput.Placeholder=SearchLabel;
                searchInput.SetText(sample.Title,false);
                UpdateFilterChipHighlights();
                RefreshSearchResults();
                searchInput.Blur();
                practicing=true;
                NavigateTo(new(EntryId:sample.Id));
            }),(WikiUi.T("跳过引导","Skip tour"),()=>{
                practicing=false;
                WikiButtonsUI.Reading.FinishTour();RebuildWelcomeView();
            }));
        if(WikiButtonsUI.Has(WikiButton.Planner) && facade.BoardEditor.ResumeTarget is {} resume)
            Commands(1,(WikiUi.Format("继续规划  ·  {0}","Resume  ·  {0}",resume.Name),()=>{
                if(facade.Planner.ActiveBoardId!=resume.Id && !facade.Planner.SwitchBoard(resume.Id))return;
                SwitchTab(MainTab.Planner);
                plannerView.ResumeCamera();
            }));
        if(WikiButtonsUI.Has(WikiButton.FieldGuide) && Book.Goal is {} pin && facade.Repository.GetById(pin) is {} goal)
            Commands(1,(WikiUi.T("追踪目标   ›   ","Goal   ›   ")+goal.Title,()=>NavigateTo(new(EntryId:pin))));
        if(WikiButtonsUI.Has(WikiButton.Progression|WikiButton.Planner|WikiButton.Todo))
        {
            string stage="";
            if(WikiButtonsUI.Has(WikiButton.Progression)){
                var snap=facade.Progression.CaptureCurrentProgress();
                stage=ProgressionAdvisorView.StageName(facade.Progression.GetStageRecommendation(snap.CurrentStage,snap).Stage);
            }
            detailList.Add(new WelcomeShortcutsGrid(
                currentStageHeading: stage,
                pinnedTodoCount: facade.Todos.GetPinnedTasks().Count(t => !t.IsCompleted),
                plannerNodeCount: facade.Planner.CurrentBoard.Nodes.Count,
                onOpenStage: () => SwitchTab(MainTab.Progression),
                onOpenClassSetups: () => NavigateTo(new WikiLinkTarget(EntryId: "wiki:指南:职业设置", Title: "指南:职业设置")),
                onOpenPlanner: () => SwitchTab(MainTab.Planner),
                onOpenTodo: () => SwitchTab(MainTab.Todo)));
        }

        // Recent & Bookmarks quick jump
        List<WikiInline> quickLinks = [];
        IReadOnlyList<string> bookmarks = facade.History.GetBookmarks();
        if (bookmarks.Count > 0)
        {
            quickLinks.Add(new TextInline(WikiUi.T("★ 收藏夹  ","★ Favorites  "), Bold: true, HexColor: "#FFE745"));
            foreach (string id in bookmarks.Take(8))
            {
                if (facade.Repository.GetById(id) is { } e)
                {
                    quickLinks.Add(new LinkInline(e.Title, new WikiLinkTarget(EntryId: e.Id), e.PrimaryIcon));
                    quickLinks.Add(new TextInline("   "));
                }
            }
            quickLinks.Add(new TextInline("\n"));
        }

        IReadOnlyList<string> recent = facade.History.RecentHistory;
        if (recent.Count > 0)
        {
            quickLinks.Add(new TextInline(WikiUi.T("最近浏览  ","Recent  "), Bold: true, HexColor: "#9FCDF0"));
            foreach (string id in recent.Take(8))
            {
                if (facade.Repository.GetById(id) is { } e)
                {
                    quickLinks.Add(new LinkInline(e.Title, new WikiLinkTarget(EntryId: e.Id), e.PrimaryIcon));
                    quickLinks.Add(new TextInline("   "));
                }
            }
        }

        if (quickLinks.Count > 0)
            detailList.Add(new CollapsibleSectionCard(WikiUi.T("收藏与历史","Favorites & recent"), false, [new InlineFlowElement(quickLinks, NavigateTo, 0.80f)], ReflowDetailList));

        detailList.Add(new CollapsibleSectionCard(WikiUi.T("快捷键与搜索", "Shortcuts & search"), false,
            [new WelcomeHints()], ReflowDetailList));
        RecentButtons();

        lastDetailContentWidth = -1f;
        ReflowDetailList();
    }

    private void RebuildDetailView(bool[]? collapsed = null, string? translationNotice = null)
    {
        if (detailList is null)
            return;

        detailList.Clear();
        currentSectionCards.Clear();
        detailScrollbar.ViewPosition = 0f;
        if(guideMod is {} id){DrawModHome(id);return;}
        if(sheet!=Sheet.None && currentEntry is {RuntimeData.Item:{} inspect} focus){DrawSheet(focus,inspect);ReflowDetailList();return;}
        if(editorId!=null && currentEntry is {} editing){BlurTerms();DrawTerms(editing);return;}

        if (currentEntry is null)
        {
            RebuildWelcomeView();
            return;
        }

        WikiEntry capturedEntry = currentEntry;
        var translation = facade?.Translator.Inspect(capturedEntry);
        var cachedTrans = translation?.Entry;
        var view=facade==null ? new LocalArticle.View(capturedEntry) :
            LocalArticle.Present(capturedEntry,translation,facade.Repository,facade.PlanningMaterials,facade.TileDisplayName,
                ReferenceEquals(expandedArticle,capturedEntry),preferOriginalTranslation);
        bool canPair=translation?.Entry!=null || view.ToggleLabel!=null;
        var displayEntry=parallelText && canPair
            ? ArticleReview.Compare(LocalArticle.Present(capturedEntry,translation,facade!.Repository,facade.PlanningMaterials,facade.TileDisplayName).Entry,capturedEntry)
            : view.Entry;
        bool brief=view.Brief && !parallelText;
        displayedForCompanion=displayEntry;

        var headerCard = new EntryHeaderCard(
            displayEntry,
            onAddTodo: () => AddCurrentEntryToTodo(capturedEntry, expandRecipe: false),
            onTrackRecipe: () => AddCurrentEntryToTodo(capturedEntry, expandRecipe: true),
            onGenerateTree: () => GenerateCurrentEntryPlanTree(capturedEntry),
            onBookmark: () => ToggleEntryBookmark(capturedEntry),
            onEditTerms: WikiButtonsUI.Has(WikiButton.EditTerms) && facade?.Terms.Raw.ContainsKey(capturedEntry.Id)==true
                ? () => OpenTerms(capturedEntry) : null);
        detailList.Add(headerCard);
        if(PracticingHere)
        {
            GuideText(WikiUi.T("找到合成方式，左键点铁矿速览，或右键打开它的词条。","In Recipes, left-click Iron Ore to preview it, or right-click to open its entry."),Gold);
            Commands(2,(WikiUi.T("定位合成方式","Find recipes"),()=>{
                if(detailList.OfType<CollapsibleSectionCard>().FirstOrDefault(c=>c.ContainsRecipes) is {} recipe)
                    JumpToSection(recipe);
            }),(WikiUi.T("结束引导","End tour"),FinishPractice));
        }
        RefreshEntryPins();

        if(!parallelText && view.ToggleLabel is {} label)
        {
            detailList.Add(new WikiMainUIState.GuideRow(1,(label,()=>{
                expandedArticle=brief?capturedEntry:null;
                RebuildDetailView();
            })));
        }
        WikiTranslateBarElement? bar = null;
        if (facade is not null && translation is { Total: > 0 } && (cachedTrans != null || WikiTranslationService.NeedsTranslation(capturedEntry)))
        {
            bar = new WikiTranslateBarElement(facade,capturedEntry,translation,view.Translated,(nowTranslated,notice) =>
            {
                if (!ReferenceEquals(currentEntry,capturedEntry)) return;
                float position = detailScrollbar.ViewPosition;
                preferOriginalTranslation = !nowTranslated;
                parallelText=false;
                RebuildDetailView(currentSectionCards.Select(card=>card.Collapsed).ToArray(),notice);
                detailScrollbar.ViewPosition = position;
            },translationNotice,brief);
            detailList.Add(bar);
        }
        detailList.Add(ArticleTools.Row(capturedEntry,onlineFetchState.ToString(),
            onlineFetchState==OnlineFetchState.Loading ? null : ()=>TriggerOnlineEnrich(capturedEntry,true),
            parallelText,canPair ? ()=>{ parallelText=!parallelText; RebuildDetailView(); } : null, msg=>{tipUntil=0;statusHint=msg;},translation?.Entry!=null));
        AddModTools(brief ? displayEntry : capturedEntry);

        for (int i=0; i<displayEntry.Sections.Count; i++)
        {
            var section = displayEntry.Sections[i];
            if (collapsed != null && i < collapsed.Length) section = section with { DefaultCollapsed = collapsed[i] };
            var card = RichTextFlowRenderer.CreateSectionCard(section, NavigateTo, ReflowDetailList);
            if(!brief)bar?.Attach(card,i);
            currentSectionCards.Add(card);
        }

        if (currentSectionCards.Count >= 3)
            detailList.Add(new SectionTocBar(currentSectionCards, JumpToSection));

        AddMaterialTools(displayEntry);
        foreach (UIElement card in RuntimeDataCardBuilder.BuildCards(displayEntry, OpenFromTrailSlot, ReflowDetailList, HandlePickToTrail, SlotContext.Encyclopedia, visitRecipe:VisitRecipe))
            detailList.Add(card);

        foreach (CollapsibleSectionCard sectionCard in currentSectionCards)
            detailList.Add(sectionCard);

        if (!brief && displayEntry.Sections.Count == 0)
        {
            detailList.Add(new OnlineStatusCard(
                onlineFetchState,
                onlineDetailMessage,
                () => TriggerOnlineEnrich(capturedEntry, isManualRetry: true)));
        }

        if (!string.IsNullOrWhiteSpace(currentEntry.Source.WikiUrl))
        {
            detailList.Add(new SourceAttributionFooter(currentEntry.Source, url =>
            {
                try
                {
                    Platform.Get<IClipboard>().Value = url;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    statusHint = WikiUi.Format("已复制 Wiki 链接：{0}","Wiki link copied: {0}",url);
                }
                catch
                {
                    statusHint = WikiUi.Format("Wiki 链接：{0}","Wiki link: {0}",url);
                }
            }));
        }

        lastDetailContentWidth = -1f;
        ReflowDetailList();
    }

    private bool practicing;
    private bool PracticingHere=>practicing && WikiButtonsUI.Reading.OfferTour && currentEntry?.Id=="item:"+ItemID.IronBar;
    private string tip="";
    private long tipUntil;
    private void ReaderTip(string text){tip=text;tipUntil=Environment.TickCount64+5800;}
    private void FinishPractice()
    {
        practicing=false;
        WikiButtonsUI.Reading.FinishTour();
        RememberReading();RebuildDetailView();ResumeReading();
    }
    private void VisitRecipe(WikiLinkTarget target,WikiRecipe recipe,bool open)
    {
        bool learned=PracticingHere && facade?.Repository.ResolveLink(target) is {} part && part.Id!=currentEntry!.Id;
        if(currentEntry!=null)trailSidebar.SelectRoute(currentEntry,recipe);
        if(open)OpenFromTrailSlot(target);else HandlePickToTrail(target);
        if(learned){
            FinishPractice();
            ReaderTip(WikiUi.T("已加入右侧临时板。点节点就能回看。","On your temporary board. Click the node to revisit it."));
        }
        else if(!open && WikiButtonsUI.Reading.Hint("preview"))
            ReaderTip(WikiUi.T("右键点配方中的图标，直接打开对应词条。","Right-click a recipe icon to go straight to its entry."));
    }

    private void OpenFromTrailSlot(WikiLinkTarget target)
    {
        AddToTrail(target, manual: false, preview: false);
        NavigateInternal(target, fromLink: true);
    }

    private void HandlePickToTrail(WikiLinkTarget target) => AddToTrail(target, Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftShift) || Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.RightShift));

    private void AddToTrail(WikiLinkTarget target, bool manual, bool preview = true)
    {
        if (facade is null)
            return;
        WikiEntry? picked = facade.Repository.ResolveLink(target);
        if (picked is null)
        {
            statusHint = $"未能定位词条：{target.Title ?? WikiUi.T("未知词条","Unknown entry")}";
            return;
        }
        if (trailSidebar.Collapsed)
        {
            trailSidebar.Collapsed = false;
            ApplyWindowGeometry(centerOnScreen: false);
            SaveWindowLayout();
        }
        if (manual) trailSidebar.BeginFreePlaceChild(picked, currentEntry);
        else trailSidebar.PlaceAndFocus(picked, currentEntry, preview);
    }

    private void RefreshEntryPins()
    {
        if(currentEntry!=null && facade!=null && detailList?.OfType<EntryHeaderCard>().FirstOrDefault() is {} header)
            header.SetPins(facade.HasEntryPin(currentEntry,false),facade.HasEntryPin(currentEntry,true));
    }

    private void AddCurrentEntryToTodo(WikiEntry entry, bool expandRecipe)
    {
        if (facade is null)
            return;
        if(facade.HasEntryPin(entry,expandRecipe))
        {
            statusHint=WikiUi.Format("已在追踪「{0}」，可前往待办查看。","Already tracking {0}. See Todo for progress.",entry.Title);
            return;
        }

        if (entry.RuntimeData?.Item is ItemRuntimeInfo item)
        {
            if(expandRecipe && item.CraftedFrom.Count>1 && facade.Field.Best(item,facade) is {} chosen)
                facade.TrackRecipe(chosen);
            else facade.Todos.AddItemTask(item.ItemId, 1, expandRecipeIngredients: expandRecipe, pinToHud: true);
        }
        else if (entry.RuntimeData?.Npc is NpcRuntimeInfo npc)
            facade.Todos.AddBossTask(npc.NpcId, pinToHud: true);
        else
            facade.Todos.AddCustomTask(entry.Title, entry.Summary, new WikiLinkTarget(EntryId: entry.Id), entry.PrimaryIcon, pinToHud: true);

        SoundEngine.PlaySound(SoundID.MenuTick);
        statusHint = expandRecipe
            ? WikiUi.Format("已置顶「{0}」及直接材料，前往待办可开启边角显示。","Pinned {0} and its direct ingredients.",entry.Title)
            : WikiUi.Format("已置顶「{0}」，前往待办可开启边角显示。","Pinned {0}.",entry.Title);
    }

    private void GenerateCurrentEntryPlanTree(WikiEntry entry)
    {
        if (facade is null || entry.RuntimeData?.Item is not ItemRuntimeInfo item)
            return;

        if(facade.Field.Best(item,facade) is {} route)
        {
            Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().ChooseRecipe(route,false);
            return;
        }
        IReadOnlyList<PlannerNode> nodes = facade.Planner.GenerateRecipeTree(item.ItemId);
        SoundEngine.PlaySound(SoundID.MenuTick);
        FocusRecipePlan(nodes);
        statusHint = WikiUi.Format("已在规划板为「{0}」展开 {1} 个合成树节点！","Expanded {0} into {1} nodes.",entry.Title,nodes.Count);
    }

    private void JumpToSection(CollapsibleSectionCard targetCard)
    {
        targetCard.ExpandIfCollapsed();
        ReflowDetailList();

        float y = 0f;
        foreach (UIElement el in detailList)
        {
            if (ReferenceEquals(el, targetCard))
                break;
            y += el.Height.Pixels + el.MarginTop + el.MarginBottom + detailList.ListPadding;
        }
        detailScrollbar.ViewPosition = Math.Max(0f, y - 4f);
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void ReflowDetailList()
    {
        if (detailList is null)
            return;

        float trailW = trailSidebar?.DesiredWidth ?? 0f;
        float splitReserve = (trailSidebar is not null && !trailSidebar.Collapsed) ? SplitterWidth : 0f;
        float availW = Math.Max(220f, panelWidth - SidebarWidth - trailW - splitReserve - comparisonWidth - 56f);
        lastDetailContentWidth = availW;

        foreach (UIElement el in detailList)
        {
            if (el is IReflowableElement reflowable)
                reflowable.Reflow(availW);
        }
        detailList.Recalculate();
    }

    private void SetFullscreenBounds()
    {
        windowRoot.Left.Set(0,0);windowRoot.Top.Set(0,0);
        panelWidth=Main.screenWidth;panelHeight=Main.screenHeight;
        draggingWindow=false;activeResizeEdge=ResizeEdge.None;
    }

    private void ApplyWindowGeometry(bool centerOnScreen)
    {
        if(isMaximized)SetFullscreenBounds();
        else
        {
            panelWidth = Math.Clamp(panelWidth, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
            panelHeight = Math.Clamp(panelHeight, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));
        }

        windowRoot.Width.Set(panelWidth, 0f);
        windowRoot.Height.Set(panelHeight, 0f);

        if (!isMaximized && centerOnScreen)
        {
            windowRoot.Left.Set((Main.screenWidth - panelWidth) * 0.5f, 0f);
            windowRoot.Top.Set((Main.screenHeight - panelHeight) * 0.5f, 0f);
        }
        else if(!isMaximized)
        {
            float clampedX = Math.Clamp(windowRoot.Left.Pixels, 8f, Math.Max(8f, Main.screenWidth - panelWidth - 8f));
            float clampedY = Math.Clamp(windowRoot.Top.Pixels, 8f, Math.Max(8f, Main.screenHeight - panelHeight - 8f));
            windowRoot.Left.Set(clampedX, 0f);
            windowRoot.Top.Set(clampedY, 0f);
        }

        LayoutTabs();

        float bodyH = Math.Max(260f, panelHeight - HeaderHeight - FooterHeight - 4f);
        wikiContainer.Width.Set(panelWidth, 0f);
        wikiContainer.Height.Set(bodyH, 0f);

        float listHeight = Math.Max(140f, bodyH - SearchListTop - 8f);
        searchList.Height.Set(listHeight, 0f);
        searchScrollbar.Height.Set(listHeight - 4f, 0f);

        trailSidebar?.LayoutWidth(panelWidth);

        float trailW = trailSidebar?.DesiredWidth ?? 0f;
        float splitReserve = (trailSidebar is not null && !trailSidebar.Collapsed) ? SplitterWidth : 0f;
        if (trailSidebar is not null)
        {
            trailSidebar.Left.Set(panelWidth - trailW - 4f, 0f);
            trailSidebar.Width.Set(trailW, 0f);
            trailSidebar.Height.Set(bodyH - WindowBarHeight - 4f, 0f);
        }

        float detailWidth = Math.Max(240f, panelWidth - SidebarWidth - trailW - splitReserve - 52f);
        float detailHeight = Math.Max(200f, bodyH - WindowBarHeight - 16f);
        LayoutComparison(detailWidth,detailHeight);
        detailWidth -= comparisonWidth;
        LayoutWindowBar();
        detailList.Width.Set(detailWidth, 0f);
        detailList.Height.Set(detailHeight, 0f);
        detailScrollbar.Left.Set(panelWidth - trailW - splitReserve - comparisonWidth - 30f, 0f);
        detailScrollbar.Height.Set(detailHeight - 4f, 0f);

        progressionView.UpdateSize(panelWidth, bodyH);
        todoView.UpdateSize(panelWidth, bodyH);
        plannerView.UpdateSize(panelWidth, bodyH);
        foreach(var view in new UIElement[]{chatPage,quickAiPage,configPage}){view.Width.Set(panelWidth,0);view.Height.Set(bodyH,0);}

        Recalculate();

        if (Math.Abs(detailWidth - lastDetailContentWidth) > 2f)
            ReflowDetailList();
    }

    private Rectangle GetSplitterRect(Rectangle winRect)
    {
        if (activeTab != MainTab.Wiki || trailSidebar is null || trailSidebar.Collapsed)
            return Rectangle.Empty;
        float trailW = trailSidebar.DesiredWidth;
        int x = (int)Math.Round(winRect.X + panelWidth - trailW - 4f - SplitterWidth);
        int y = winRect.Y + (int)HeaderHeight + WindowBarHeight + 4;
        int h = Math.Max(40, winRect.Height - (int)HeaderHeight - (int)FooterHeight - WindowBarHeight - 10);
        return new Rectangle(x, y, (int)SplitterWidth, h);
    }

    private static ResizeEdge DetectResizeEdge(Rectangle winRect, Point mouse)
    {
        const int pad = 7;
        Rectangle outer = new(winRect.X - 4, winRect.Y - 4, winRect.Width + 8, winRect.Height + 8);
        if (!outer.Contains(mouse))
            return ResizeEdge.None;

        ResizeEdge edge = ResizeEdge.None;
        if (mouse.X <= winRect.Left + pad) edge |= ResizeEdge.Left;
        else if (mouse.X >= winRect.Right - pad) edge |= ResizeEdge.Right;

        if (mouse.Y <= winRect.Top + pad) edge |= ResizeEdge.Top;
        else if (mouse.Y >= winRect.Bottom - pad) edge |= ResizeEdge.Bottom;

        // Generous bottom-right corner grip
        if (mouse.X >= winRect.Right - 16 && mouse.Y >= winRect.Bottom - 16)
            edge = ResizeEdge.Right | ResizeEdge.Bottom;

        return edge;
    }

    public override void Update(GameTime gameTime)
    {
        if (windowPrompt != null)
        {
            Main.LocalPlayer.mouseInterface = true;
            windowPrompt.Update(gameTime);
            return;
        }
        SyncButtons();
        if (activeTab == MainTab.Wiki && displayedHelp != ComparisonHelpNow) LayoutWindowBar();
        liteButton.HighlightGold=WikiButtonsUI.Light;
        TickGuide();
        long wait=FullAiWait;
        if(wait!=lastAiWait)
        {
            lastAiWait=wait;
            string fullLabel=WikiUi.T("完整模式","Full");
            quickAiPage.SetModeToggleLabel(wait>0?AiVisitLimit.Countdown(wait):"⇄ "+fullLabel,wait>0);
            LayoutTabs();
            foreach(var tab in tabButtons)tab.Recalculate();
        }
        ProcessPendingOnlineCompletions();
        base.Update(gameTime);

        if (activeTab == MainTab.Wiki && searchInput?.Focused == true)
        {
            var kb = Microsoft.Xna.Framework.Input.Keyboard.GetState();
            bool up = kb.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Up);
            bool down = kb.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Down);
            bool imeChoosing = WikiTextField.Active?.ImeOwnsKeys == true;
            if (!imeChoosing && ((up && !prevKeyUp) || (down && !prevKeyDown)))
            {
                List<SearchResultRow> rows = searchList.OfType<SearchResultRow>().ToList();
                if (rows.Count > 0)
                {
                    int current = searchPage * SearchPageSize + keyboardSearchIndex;
                    int target = keyboardSearchIndex < 0
                        ? searchPage * SearchPageSize + (down ? 0 : rows.Count - 1)
                        : (current + (down ? 1 : -1) + results.Count) % results.Count;
                    if (target / SearchPageSize != searchPage)
                    {
                        searchPage = target / SearchPageSize;
                        RenderSearchPage();
                        rows = searchList.OfType<SearchResultRow>().ToList();
                    }
                    keyboardSearchIndex = target % SearchPageSize;
                    for (int i = 0; i < rows.Count; i++)
                        rows[i].Selected = (i == keyboardSearchIndex) || (rows[i].EntryId != null && rows[i].EntryId == currentEntry?.Id);
                    float rowStep = 46f;
                    float targetY = keyboardSearchIndex * rowStep;
                    if (targetY < searchScrollbar.ViewPosition)
                        searchScrollbar.ViewPosition = targetY;
                    else if (targetY + rowStep > searchScrollbar.ViewPosition + searchScrollbar.ViewSize)
                        searchScrollbar.ViewPosition = Math.Max(0f, targetY + rowStep - searchScrollbar.ViewSize);
                    searchList.SyncToScrollbar();
                }
            }
            prevKeyUp = up;
            prevKeyDown = down;
        }
        else
        {
            prevKeyUp = false;
            prevKeyDown = false;
        }

        if(isMaximized ? panelWidth!=Main.screenWidth || panelHeight!=Main.screenHeight :
           windowRoot.Left.Pixels+panelWidth>Main.screenWidth-7f || windowRoot.Top.Pixels+panelHeight>Main.screenHeight-7f)
            ApplyWindowGeometry(false);
        Rectangle winRect = windowRoot.GetDimensions().ToRectangle();
        Point mouse = Main.MouseScreen.ToPoint();
        bool leftDown = Main.mouseLeft;
        bool leftPressed = leftDown && !prevMouseLeft;
        bool leftReleased = !leftDown && prevMouseLeft;

        bool anyInteraction = draggingWindow || activeResizeEdge != ResizeEdge.None || draggingSplitter;
        hoverResizeEdge = (!isMaximized && !anyInteraction) ? DetectResizeEdge(winRect, mouse) : ResizeEdge.None;
        Rectangle splitterRect = GetSplitterRect(winRect);
        bool hoverSplitter = !anyInteraction && !splitterRect.IsEmpty && splitterRect.Contains(mouse);

        if (winRect.Contains(mouse) || anyInteraction || hoverResizeEdge != ResizeEdge.None)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("TerrariaInGameWiki");
        }

        Rectangle dragBar = new(winRect.X+8,winRect.Y+4,Math.Max(0,winRect.Width-16),(int)HeaderHeight-6);

        if (leftPressed && !anyInteraction)
        {
            if (hoverSplitter)
            {
                draggingSplitter = true;
                splitterStartMouseX = Main.MouseScreen.X;
                splitterStartTrailWidth = trailSidebar.ExpandedWidth;
            }
            else if (hoverResizeEdge != ResizeEdge.None)
            {
                activeResizeEdge = hoverResizeEdge;
                resizeStartMouse = Main.MouseScreen;
                resizeStartRect = new Rectangle(
                    (int)Math.Round(windowRoot.Left.Pixels),
                    (int)Math.Round(windowRoot.Top.Pixels),
                    (int)Math.Round(panelWidth),
                    (int)Math.Round(panelHeight));
            }
            else if (!isMaximized && dragBar.Contains(mouse) && !windowRoot.Children.Any(c=>c.ContainsPoint(Main.MouseScreen) && !c.IgnoresMouseInteraction))
            {
                double now = gameTime.TotalGameTime.TotalSeconds;
                if (now - lastHeaderClickTime < 0.35)
                {
                    lastHeaderClickTime = 0;
                    ToggleMaximize();
                }
                else
                {
                    lastHeaderClickTime = now;
                    draggingWindow = true;
                    dragOffset = Main.MouseScreen - new Vector2(windowRoot.Left.Pixels, windowRoot.Top.Pixels);
                }
            }
        }
        else if (leftReleased)
        {
            bool finished = draggingWindow || activeResizeEdge != ResizeEdge.None || draggingSplitter;
            draggingWindow = false;
            activeResizeEdge = ResizeEdge.None;
            draggingSplitter = false;
            if (finished)
            {
                if (!isMaximized)
                {
                    restoreX = windowRoot.Left.Pixels;
                    restoreY = windowRoot.Top.Pixels;
                    restoreWidth = panelWidth;
                    restoreHeight = panelHeight;
                }
                SaveWindowLayout();
            }
        }

        if (draggingSplitter && leftDown)
        {
            float nextTrail = splitterStartTrailWidth - (Main.MouseScreen.X - splitterStartMouseX);
            trailSidebar.ManualWidth = TrailColumnLayout.Width(panelWidth,nextTrail);
            ApplyWindowGeometry(centerOnScreen: false);
        }
        else if (draggingWindow && leftDown)
        {
            windowRoot.Left.Set(Main.MouseScreen.X - dragOffset.X, 0f);
            windowRoot.Top.Set(Main.MouseScreen.Y - dragOffset.Y, 0f);
            ApplyWindowGeometry(centerOnScreen: false);
        }
        else if (activeResizeEdge != ResizeEdge.None && leftDown)
        {
            Vector2 delta = Main.MouseScreen - resizeStartMouse;
            float left = resizeStartRect.Left;
            float top = resizeStartRect.Top;
            float right = resizeStartRect.Right;
            float bottom = resizeStartRect.Bottom;

            if ((activeResizeEdge & ResizeEdge.Left) != 0)
                left = Math.Clamp(resizeStartRect.Left + delta.X, 8f, Math.Max(8f,right - MinWindowWidth));
            if ((activeResizeEdge & ResizeEdge.Right) != 0)
                right = Math.Clamp(resizeStartRect.Right + delta.X, Math.Min(Main.screenWidth-8f,left + MinWindowWidth), Main.screenWidth - 8f);
            if ((activeResizeEdge & ResizeEdge.Top) != 0)
                top = Math.Clamp(resizeStartRect.Top + delta.Y, 8f, Math.Max(8f,bottom - MinWindowHeight));
            if ((activeResizeEdge & ResizeEdge.Bottom) != 0)
                bottom = Math.Clamp(resizeStartRect.Bottom + delta.Y, Math.Min(Main.screenHeight-8f,top + MinWindowHeight), Main.screenHeight - 8f);

            windowRoot.Left.Set(left, 0f);
            windowRoot.Top.Set(top, 0f);
            panelWidth = right - left;
            panelHeight = bottom - top;
            ApplyWindowGeometry(centerOnScreen: false);
        }

        prevMouseLeft = leftDown;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle win = windowRoot.GetDimensions().ToRectangle();
        Texture2D px = TextureAssets.MagicPixel.Value;
        float alpha=VanillaWikiTheme.SurfaceAlpha;
        Color fill=WikiPalette.Classic?new(27,40,78):WikiPalette.Current.Header;
        bool canvas=activeTab==MainTab.Planner;
        if(!isMaximized && !canvas)VanillaWikiTheme.DrawShadow(spriteBatch, win, spread: 6, alpha: 0.34f);
        // Cut a hole through the window backing, otherwise an invisible canvas still shows a navy panel.
        if(canvas)
        {
            Rectangle c=Rectangle.Intersect(win,plannerView.CanvasBounds);
            if(!c.IsEmpty)
            {
                spriteBatch.Draw(px,new Rectangle(win.Left,win.Top,win.Width,c.Top-win.Top),fill*alpha);
                spriteBatch.Draw(px,new Rectangle(win.Left,c.Bottom,win.Width,win.Bottom-c.Bottom),fill*alpha);
                spriteBatch.Draw(px,new Rectangle(win.Left,c.Y,c.Left-win.Left,c.Height),fill*alpha);
                spriteBatch.Draw(px,new Rectangle(c.Right,c.Y,win.Right-c.Right,c.Height),fill*alpha);
            }
        }
        var edge=WikiPalette.Classic?new Color(12,19,43):WikiPalette.Current.Border;
        if(isMaximized)spriteBatch.Draw(px,win,canvas?Color.Transparent:fill*alpha);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch,win,canvas||isMaximized?Color.Transparent:fill,edge,VanillaWikiTheme.WindowInnerBorder);
        if(isMaximized)
        {
            foreach(int xx in new[]{win.Left,win.Right-2})
                foreach(int yy in new[]{win.Top,win.Bottom-2})spriteBatch.Draw(px,new Rectangle(xx,yy,2,2),edge);
        }

        Rectangle header = new(win.X + 2, win.Y + 2, win.Width - 4, (int)HeaderHeight);
        VanillaWikiTheme.DrawVerticalGradient(spriteBatch, header, WikiPalette.Classic?new Color(33,50,95):WikiPalette.Current.Card,
            WikiPalette.Classic?new Color(20,30,65):WikiPalette.Current.Dark, bands: 8);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, header.Bottom, win.Width - 4, 1), VanillaWikiTheme.WindowInnerBorder * 0.7f);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, header.Bottom + 1, win.Width - 4, 1), VanillaWikiTheme.WindowBorder);

        if (activeTab == MainTab.Wiki)
        {
            Rectangle sidebar = new(win.X + 2, header.Bottom + 2, (int)SidebarWidth, win.Height - (int)HeaderHeight - (int)FooterHeight - 6);
            spriteBatch.Draw(px, sidebar, WikiChrome.Deep*alpha);
            spriteBatch.Draw(px, new Rectangle(sidebar.Right, sidebar.Y, 2, sidebar.Height), VanillaWikiTheme.WindowBorder);

            // Draggable vertical splitter between Detail pane and 2D Exploration Tree
            Rectangle split = GetSplitterRect(win);
            if (!split.IsEmpty)
            {
                bool hot = draggingSplitter || split.Contains(Main.MouseScreen.ToPoint());
                Color lineCol = hot ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
                spriteBatch.Draw(px, new Rectangle(split.X + 1, split.Y, split.Width - 2, split.Height), hot ? VanillaWikiTheme.CardSelected * 0.45f : VanillaWikiTheme.HeaderBg * 0.55f);
                spriteBatch.Draw(px, new Rectangle(split.Center.X, split.Y + 4, 2, Math.Max(1, split.Height - 8)), lineCol * (hot ? 0.95f : 0.7f));
                int midY = split.Center.Y;
                for (int d = -1; d <= 1; d++)
                    spriteBatch.Draw(px, new Rectangle(split.Center.X - 1, midY + d * 8, 4, 3), hot ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextMuted * 0.8f);
                if (hot && !draggingWindow && activeResizeEdge == ResizeEdge.None)
                    WikiHover.Offer(this,null,WikiUi.T("左右拖拽调整正文与 2D 探索树比例","Drag to resize the article and tree"));
            }
        }

        Rectangle footer = new(win.X + 2, win.Bottom - (int)FooterHeight - 2, win.Width - 4, (int)FooterHeight);
        spriteBatch.Draw(px, footer, WikiChrome.Deep*alpha);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, footer.Y, win.Width - 4, 1), VanillaWikiTheme.DividerColor);
        string footerText=Environment.TickCount64<tipUntil?tip:statusHint;
#if WIKI_LOCAL_COMPANION
        if(OperatingSystem.IsWindows() && ModContent.GetInstance<WikiUISystem>().LaunchNotice is {Length:>0} message)footerText=message;
#endif
        VanillaWikiTheme.DrawBorderedText(spriteBatch, VanillaWikiTheme.FitSearchText(footerText,footer.Width-32,.72f), new Vector2(footer.X + 10, footer.Y + 5), VanillaWikiTheme.TextMuted, 0.72f);

        // Subtle golden border highlight when hovering/dragging any of the 8 window resize edges/corners
        ResizeEdge drawEdge = activeResizeEdge != ResizeEdge.None ? activeResizeEdge : hoverResizeEdge;
        if (drawEdge != ResizeEdge.None && !isMaximized)
        {
            Color glow = VanillaWikiTheme.AccentGold * 0.85f;
            if ((drawEdge & ResizeEdge.Left) != 0) spriteBatch.Draw(px, new Rectangle(win.Left, win.Top, 3, win.Height), glow);
            if ((drawEdge & ResizeEdge.Right) != 0) spriteBatch.Draw(px, new Rectangle(win.Right - 3, win.Top, 3, win.Height), glow);
            if ((drawEdge & ResizeEdge.Top) != 0) spriteBatch.Draw(px, new Rectangle(win.Left, win.Top, win.Width, 3), glow);
            if ((drawEdge & ResizeEdge.Bottom) != 0) spriteBatch.Draw(px, new Rectangle(win.Left, win.Bottom - 3, win.Width, 3), glow);
        }

        if (!isMaximized)
        {
            for (int i = 0; i < 3; i++)
            {
                int offset = 6 + i * 4;
                spriteBatch.Draw(px, new Rectangle(win.Right - offset, win.Bottom - 4, 2, 2), VanillaWikiTheme.AccentGold * 0.7f);
                spriteBatch.Draw(px, new Rectangle(win.Right - 4, win.Bottom - offset, 2, 2), VanillaWikiTheme.AccentGold * 0.7f);
            }
        }
    }

    private sealed class EntryHeaderCard : UIElement, IReflowableElement
    {
        private readonly WikiEntry entry;
        private readonly InlineFlowElement? summaryFlow;
        private readonly VanillaIconButton? todoBtn;
        private readonly VanillaIconButton? recipeTodoBtn;
        private readonly VanillaIconButton? planTreeBtn;
        private readonly VanillaIconButton? bookmarkButton;
        private readonly VanillaIconButton? termsBtn;
        private readonly Action toggleFavorite;
        private int nameHitWidth;
        private readonly bool hasIcon;

        public void SetPins(bool pinned,bool tracked)
        {
            if(todoBtn!=null){
                todoBtn.HighlightGold=pinned;
                todoBtn.Label=pinned?WikiUi.T("已添加","Added"):WikiUi.T("+待办","+ Task");
                todoBtn.Tooltip=pinned?WikiUi.T("已在待办中","Already in Todo"):WikiUi.T("将当前词条加入待办","Add this entry to the task list");
            }
            if(recipeTodoBtn==null)return;
            recipeTodoBtn.HighlightGold=tracked;
            recipeTodoBtn.Label=tracked?WikiUi.T("已追踪","Tracked"):WikiUi.T("+追踪配方","+ Recipe");
            recipeTodoBtn.Tooltip=tracked?WikiUi.T("在待办中查看材料进度","See material progress in Todo"):WikiUi.T("将该物品及所需原料一键拆分为待办子任务","Track this item and its ingredients");
        }

        public EntryHeaderCard(WikiEntry entry, Action onAddTodo, Action onTrackRecipe, Action onGenerateTree,
            Action onBookmark, Action? onEditTerms)
        {
            this.entry = entry;
            toggleFavorite=onBookmark;
            if(entry.Kind==WikiEntryKind.Item)
            {
                bookmarkButton=new VanillaIconButton("","",onBookmark){StateColors=true};
                bookmarkButton.Width.Set(Math.Max(84,Math.Max(VanillaWikiTheme.MeasureText(SaveLabel,.74f).X,
                    VanillaWikiTheme.MeasureText(SavedLabel,.74f).X)+18),0);
                bookmarkButton.OnRightClick+=(_,_)=>onBookmark();
                Append(bookmarkButton);
                SyncBookmark();
            }
            if(onEditTerms!=null){
                termsBtn=new VanillaIconButton(WikiUi.T("修正译名与别名","Edit names & aliases"),
                    WikiUi.T("修改本地显示名或添加搜索别名","Set a personal name or add search aliases"),onEditTerms);
                termsBtn.Height.Set(25,0);Append(termsBtn);
            }
            sourceText = !WikiL10n.IsChinese && entry.Source.Origin==WikiOrigin.Offline && !LocalArticle.Han(entry.Summary)
                ?WikiUi.T("离线","Offline"):VanillaWikiTheme.GetOriginLabel(entry.Source.Origin);
            hasIcon = entry.PrimaryIcon is not null && entry.PrimaryIcon.Kind != WikiIconKind.None;

            if(WikiButtonsUI.Has(WikiButton.AddTask)){
                todoBtn = new VanillaIconButton(WikiUi.T("+待办","+ Task"), WikiUi.T("将当前词条加入待办","Add this entry to the task list"), onAddTodo);
                todoBtn.Width.Set(58f, 0f);
                todoBtn.Height.Set(24f, 0f);
                Append(todoBtn);
            }

            bool hasRecipe = entry.RuntimeData?.Item is ItemRuntimeInfo item && item.CraftedFrom.Count > 0;
            if (hasRecipe && WikiButtonsUI.Has(WikiButton.TrackRecipe))
            {
                recipeTodoBtn = new VanillaIconButton(WikiUi.T("+追踪配方","+ Recipe"), WikiUi.T("将该物品及所需原料一键拆分为待办子任务","Track this item and its ingredients"), onTrackRecipe);
                recipeTodoBtn.Width.Set(78f, 0f);
                recipeTodoBtn.Height.Set(24f, 0f);
                Append(recipeTodoBtn);
            }
            if(hasRecipe && WikiButtonsUI.Has(WikiButton.BuildTree))
            {
                planTreeBtn = new VanillaIconButton(WikiUi.T("生成规划图","Build tree"), WikiUi.T("在规划板自动展开多级合成树并连线","Generate a recipe tree on your board"), onGenerateTree);
                planTreeBtn.HighlightGold = true;
                planTreeBtn.Width.Set(94f, 0f);
                planTreeBtn.Height.Set(24f, 0f);
                Append(planTreeBtn);
            }

            if (!string.IsNullOrWhiteSpace(entry.Summary))
            {
                summaryFlow = new InlineFlowElement([new TextInline(entry.Summary)], _ => { }, 0.82f, VanillaWikiTheme.TextSecondary);
                Append(summaryFlow);
            }
        }

        private static string SaveLabel=>WikiUi.T("☆ 收藏","☆Save");
        private static string SavedLabel=>WikiUi.T("★ 已收藏","★Saved");
        private void SyncBookmark()
        {
            if(bookmarkButton==null)return;
            bool saved=WikiFacade.Instance?.History.IsBookmarked(entry.Id)==true;
            if(bookmarkButton.Label.Length>0 && bookmarkButton.HighlightGold==saved)return;
            bookmarkButton.HighlightGold=saved;
            bookmarkButton.Label=saved?SavedLabel:SaveLabel;
            bookmarkButton.Tooltip=saved?WikiUi.T("取消收藏","Remove from favorites"):WikiUi.T("收藏物品，也可右键图标或名称。","Save item or right-click its name or icon.");
        }

        private string[] titles = [], metaLines = [];
        private float badgeWidth;
        private bool badgeInline;
        private readonly string sourceText;

        public float Reflow(float availableWidth)
        {
            float left = hasIcon ? 82 : 16;
            float desired=VanillaWikiTheme.MeasureText(sourceText,.7f).X+18;
            if(termsBtn!=null)desired=Math.Max(desired,VanillaWikiTheme.MeasureText(termsBtn.Label,.75f).X+20);
            badgeWidth=Math.Min(desired,Math.Max(42,availableWidth-left-14));
            badgeInline=availableWidth-left-badgeWidth-34>=Math.Min(156,VanillaWikiTheme.MeasureText(entry.Title,1.06f).X);
            titles=AdventureLayout.Wrap(entry.Title,availableWidth-left-14-(badgeInline?badgeWidth+16:0),1.06f);
            var metadata = new List<string>();
            bool guided=WikiL10n.IsChinese && entry.Names!=null && OfflineModGuide.Supports(entry.SourceMod);
            if (guided && entry.Names is {Origin:"内置中文"} builtin) metadata.Add(builtin.Original+"  ·  内置中文");
            else if (!string.IsNullOrWhiteSpace(entry.EnglishTitle) && entry.EnglishTitle!=entry.Title) metadata.Add(entry.EnglishTitle);
            metadata.Add(VanillaWikiTheme.GetKindLabel(entry.Kind));
            if (!string.IsNullOrEmpty(entry.SourceMod) && entry.SourceMod!="Terraria")
                metadata.Add(entry.SourceMod);
            var aliases=entry.Aliases.Where(s=>s!=entry.Title &&
                (!guided || s!=entry.Names?.Original && !s.StartsWith(entry.SourceMod+"/",StringComparison.Ordinal)) &&
                (WikiL10n.IsChinese || !LocalArticle.Han(s) && !s.StartsWith(entry.SourceMod+"/",StringComparison.Ordinal)
                 && !(entry.Source.Origin==WikiOrigin.Offline && s.Length<=5 && s.All(char.IsAsciiLetterLower)))).Take(3).ToArray();
            if (aliases.Length>0)
                metadata.Add(WikiUi.T("别名 ","Also known as ")+string.Join(" / ",aliases));
            // Wrap whole labels first so short aliases are not split in a narrow pane.
            var lines = new List<string>();
            float textWidth = Math.Max(40,availableWidth-left-16-(badgeInline?badgeWidth+16:0));
            nameHitWidth=(int)Math.Min(textWidth,titles.Max(l=>VanillaWikiTheme.MeasureText(l,1.06f).X)+10);
            string line = "";
            foreach (string field in metadata)
            {
                string candidate = line.Length==0 ? field : line+"   ·   "+field;
                if (VanillaWikiTheme.MeasureText(candidate,.73f).X<=textWidth)
                {
                    line = candidate;
                    continue;
                }
                if (line.Length>0) lines.Add(line);
                var segments = AdventureLayout.Wrap(field,textWidth,.73f);
                lines.AddRange(segments[..^1]);
                line = segments[^1];
            }
            if (line.Length>0) lines.Add(line);
            metaLines=lines.ToArray();
            float actionsY=22+titles.Length*27+metaLines.Length*19+(badgeInline?0:28);
            if(termsBtn!=null){
                termsBtn.Width.Set(badgeWidth,0);
                termsBtn.Left.Set(badgeInline?availableWidth-badgeWidth-14:left,0);
                termsBtn.Top.Set(badgeInline?41:actionsY-3,0);
                actionsY=badgeInline?Math.Max(73,actionsY):actionsY+29;
            }
            float rowWidth=(bookmarkButton==null?0:bookmarkButton.Width.Pixels+7)
                +(todoBtn==null?0:todoBtn.Width.Pixels+7)+(recipeTodoBtn==null ? 0 : recipeTodoBtn.Width.Pixels+7)
                +(planTreeBtn==null ? 0 : planTreeBtn.Width.Pixels+7);
            rowWidth=Math.Max(0,rowWidth-7);
            // Keep the actions together below the icon in a narrow split view.
            float x=left, y=actionsY;
            if(x+rowWidth>availableWidth-12)
            {
                x=14;
                y=Math.Max(y,hasIcon ? 80 : 0);
            }
            void Place(VanillaIconButton btn)
            {
                if(x+btn.Width.Pixels>availableWidth-12){x=14;y+=32;}
                btn.Left.Set(x,0);btn.Top.Set(y,0);btn.Height.Set(27,0);
                x+=btn.Width.Pixels+7;
            }
            if(bookmarkButton!=null)Place(bookmarkButton);
            if(todoBtn!=null)Place(todoBtn);
            if(recipeTodoBtn!=null)Place(recipeTodoBtn);
            if(planTreeBtn!=null)Place(planTreeBtn);
            float baseH=rowWidth>0?y+40:Math.Max(actionsY+9,hasIcon?84:0);
            if(summaryFlow!=null)
            {
                float sumH=summaryFlow.Reflow(availableWidth-32);
                summaryFlow.Left.Set(16f,0);
                summaryFlow.Top.Set(baseH+5,0);
                baseH+=sumH+18;
            }
            Width.Set(availableWidth,0);
            Height.Set(baseH,0);
            return baseH;
        }

        public override void RightClick(UIMouseEvent evt)
        {
            base.RightClick(evt);
            if(evt.Target!=this)return;
            Rectangle r=GetDimensions().ToRectangle();
            var p=evt.MousePosition.ToPoint();
            if((hasIcon && new Rectangle(r.X+14,r.Y+14,56,56).Contains(p)) ||
                new Rectangle(r.X+(hasIcon?82:16),r.Y+12,nameHitWidth,27*titles.Length+4).Contains(p))
                toggleFavorite();
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r=GetDimensions().ToRectangle();
            SyncBookmark();
            Color origin=VanillaWikiTheme.GetOriginColor(entry.Source.Origin);
            VanillaWikiTheme.DrawVanillaBox(sb,r,WikiChrome.Row,WikiChrome.Steel,origin*.23f);
            if(hasIcon)
            {
                Rectangle slot=new(r.X+14,r.Y+14,56,56);
                VanillaWikiTheme.DrawNativeIcon(sb,entry.PrimaryIcon,slot,drawSlotFrame:true,goldenSlot:entry.Kind==WikiEntryKind.Boss);
                if(slot.Contains(Main.MouseScreen.ToPoint()))WikiHover.Offer(this,entry.PrimaryIcon,entry.Title);
            }

            int x=r.X+(hasIcon?82:16),y=r.Y+16;
            Color titleColor=entry.RuntimeData?.Item is ItemRuntimeInfo item
                ? VanillaWikiTheme.GetItemRarityColor(item.Rarity) : WikiChrome.Gold;
            // Maintain the rarity hue while lifting dark blue and red on the indigo panel.
            if(titleColor.R*3+titleColor.G*6+titleColor.B<1690)
                titleColor=Color.Lerp(titleColor,Color.White,.39f);
            foreach(string line in titles)
            {
                VanillaWikiTheme.DrawBorderedText(sb,line,new(x,y),titleColor,1.06f);
                y+=27;
            }
            foreach(string line in metaLines)
            {
                VanillaWikiTheme.DrawBorderedText(sb,line,new(x,y),VanillaWikiTheme.TextSecondary,.73f);
                y+=19;
            }
            Rectangle badge=new(badgeInline?r.Right-(int)badgeWidth-14:x,badgeInline?r.Y+13:y+3,(int)badgeWidth,23);
            VanillaWikiTheme.DrawVanillaBox(sb,badge,WikiChrome.Deep,Color.Lerp(WikiChrome.Row,origin,.46f));
            WikiChrome.Label(sb,sourceText,badge,origin,.7f);
            if(summaryFlow!=null)
            {
                int lineY=summaryFlow.GetDimensions().ToRectangle().Y-11;
                sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(r.X+16,lineY,r.Width-32,1),VanillaWikiTheme.DividerColor);
            }
        }
    }

    private sealed class SearchResultRow : UIElement
    {
        public string? EntryId => hit is {TileVariants:0}?hit.EntryId:null;
        public bool Selected { get; set; }

        private readonly SearchHit? hit;
        private readonly ModSource? choice;
        private readonly bool hasOfflineGuide;
        private readonly bool hasIcon;
        private readonly Action onClick;

        internal bool ActiveSource {get;init;}
        internal bool ShowInitial {get;init;}
        public SearchResultRow(ModSource source, Action onClick)
        {
            choice = source;
            this.onClick = onClick;
            Width.Set(0f, 1f);
            Height.Set(42f, 0f);
        }

        public void ActivateResult() => onClick();

        public SearchResultRow(SearchHit hit, bool hasOfflineGuide, bool selected, Action onClick)
        {
            this.hit = hit;
            this.hasOfflineGuide = hasOfflineGuide;
            hasIcon = hit.PrimaryIcon is not null && hit.PrimaryIcon.Kind != WikiIconKind.None;
            Selected = selected;
            this.onClick = onClick;
            Width.Set(0f, 1f);
            Height.Set(42f, 0f);
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            SoundEngine.PlaySound(SoundID.MenuTick);
            onClick();
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            WikiChrome.ListTile(spriteBatch,rect,Selected||ActiveSource,IsMouseHovering);
            if (choice != null)
            {
                string caption = choice.Id == "Terraria" ? WikiUi.T("原版", "Vanilla") : choice.Name;
                string count=ActiveSource?"✓ "+choice.Count:choice.Count.ToString();
                float countWidth=VanillaWikiTheme.MeasureText(count,.68f).X+10;
                float space=rect.Width-countWidth-54;
                var badge=new Rectangle(rect.Right-(int)countWidth-5,rect.Y+4,(int)countWidth,18);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch,badge,WikiChrome.Deep,WikiChrome.Deep);
                SourcePresentation.Icon(spriteBatch,choice.Id,new(rect.X+6,rect.Y+7,28,28));
                VanillaWikiTheme.DrawBorderedText(spriteBatch,SourcePresentation.Fit(caption,space,.76f),
                    new(rect.X+40,rect.Y+6),ActiveSource?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,.76f);
                string detail=choice.Id==""?WikiUi.T("取消来源筛选","Clear filter"):"@"+choice.Id;
                VanillaWikiTheme.DrawBorderedText(spriteBatch,SourcePresentation.Fit(detail,rect.Width-46,.66f),
                    new(rect.X+40,rect.Y+24),VanillaWikiTheme.TextMuted,.66f);
                WikiChrome.Label(spriteBatch,count,badge,ActiveSource?WikiChrome.Gold:VanillaWikiTheme.LinkColor,.68f);
                if (IsMouseHovering) WikiHover.Offer(this, null, choice.Id.Length==0 ? caption : $"{caption}  @{choice.Id}");
                return;
            }
            if (hit == null) return;
            float textX = rect.X + 10;
            if (hasIcon)
            {
                Rectangle iconRect = new(rect.X + 6, rect.Y + 6, 30, 30);
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, hit.PrimaryIcon, iconRect, drawSlotFrame: true, goldenSlot: hasOfflineGuide);
                textX = rect.X + 42;
                if (iconRect.Contains(Main.MouseScreen.ToPoint()))
                    WikiHover.Offer(this,hit.PrimaryIcon, hit.Title);
            }

            bool saved=EntryId is {} rowId && WikiFacade.Instance?.History.IsBookmarked(rowId)==true;
            bool showStar=saved || (IsMouseHovering && EntryId!=null && hit.Kind==WikiEntryKind.Item);
            if(showStar)
                VanillaWikiTheme.DrawBorderedText(spriteBatch,saved?"★":"☆",new(rect.Right-20,rect.Y+11),
                    saved?WikiChrome.Gold:VanillaWikiTheme.TextSecondary,.77f);
            float rightMargin = showStar||ShowInitial ? 24f : 9f;
            float maxTextW = Math.Max(40f, rect.Right - textX - rightMargin);
            string title = VanillaWikiTheme.FitSearchText(hit.Title, maxTextW, 0.80f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(textX, rect.Y + 7), Selected ? WikiChrome.Gold : VanillaWikiTheme.TextPrimary, 0.80f);

            if(hit.DescriptionMatch!=null)
            {
                SourcePresentation.Snippet(spriteBatch,hit,new(textX,rect.Y+23),maxTextW,.68f);
                if(IsMouseHovering)WikiHover.Offer(this,null,hit.MatchedReason);
                return;
            }
            if(IsMouseHovering && title!=hit.Title)WikiHover.Offer(this,hit.PrimaryIcon,hit.Title);
            string sub = hit.TileVariants>0?TileCaption(hit):string.IsNullOrWhiteSpace(hit.EnglishTitle) || hit.EnglishTitle==hit.Title
                ? VanillaWikiTheme.GetKindLabel(hit.Kind)
                : $"{hit.EnglishTitle} · {VanillaWikiTheme.GetKindLabel(hit.Kind)}";
            if(hit.Kind==WikiEntryKind.Tile && hit.TileVariants==0 && string.IsNullOrWhiteSpace(hit.EnglishTitle))
                sub+=" · "+global::TerrariaInGameWiki.UI.GuideText.ModName(hit.SourceMod);
            if(hit.Suggested)sub=WikiUi.T("相近名称","Similar")+" · "+sub;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, VanillaWikiTheme.FitSearchText(sub, maxTextW, 0.68f), new Vector2(textX, rect.Y + 24), VanillaWikiTheme.TextMuted, 0.68f);

            // Subtle A-Z Pinyin initial tag on right edge
            if (!showStar && ShowInitial && hit.InitialLetter is (>= 'A' and <= 'Z') or '#')
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, hit.InitialLetter.ToString(), new Vector2(rect.Right - 16, rect.Y + 12), VanillaWikiTheme.TextMuted * 0.7f, 0.68f);
            }
        }


    }

    private sealed class VanillaIconButton : UIElement
    {
        public string Label { get; set; }
        public string Tooltip { get; set; }
        public bool Enabled { get; set; } = true;
        public bool HighlightGold { get; set; }
        public bool StateColors { get; init; }
        private readonly Action onClick;

#if WIKI_LOCAL_COMPANION
        internal bool MonitorIcon;
#endif
        internal string? SourceIcon;
        internal string? Caption;
        public VanillaIconButton(string label, string tooltip, Action onClick)
        {
            Label = label;
            Tooltip = tooltip;
            this.onClick = onClick;
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if (!Enabled)
                return;
            onClick();
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            bool active=HighlightGold;
            WikiChrome.Button(spriteBatch,rect,Enabled,IsMouseHovering,active,StateColors && active?WikiChrome.ToggleGold:null);
            Color textColor=!Enabled ? new Color(124,146,184)
                : StateColors ? (active?WikiChrome.ToggleGold:Color.White)
                : active || IsMouseHovering ? WikiChrome.Gold : VanillaWikiTheme.TextPrimary;
            if (SourceIcon != null)
            {
                SourcePresentation.Icon(spriteBatch,SourceIcon,new(rect.X+7,rect.Y+4,22,22));
                int usable=rect.Width-58;
                float scale=VanillaWikiTheme.MeasureText(Label,.8f).X>usable ? .7f : .8f;
                string title=SourcePresentation.Fit(Label,usable,scale);
                var y=rect.Center.Y-VanillaWikiTheme.MeasureText(title,scale).Y/2+5;
                VanillaWikiTheme.DrawBorderedText(spriteBatch,title,new(rect.X+37,y),textColor,scale);
                for(int line=0;line<5;line++)
                    spriteBatch.Draw(TextureAssets.MagicPixel.Value,new Rectangle(rect.Right-18+line,rect.Center.Y-2+line,9-2*line,1),textColor);
                var paging=new Rectangle(rect.X+31,rect.Bottom+4,rect.Width-62,21);
                var caption=Caption??"";
                float captionScale=Math.Min(.7f,paging.Width/Math.Max(1,VanillaWikiTheme.MeasureText(caption,1).X));
                WikiChrome.Label(spriteBatch,caption,paging,VanillaWikiTheme.TextSecondary,captionScale);
            }
#if WIKI_LOCAL_COMPANION
            else if(MonitorIcon)
            {
                var px=TextureAssets.MagicPixel.Value;
                int x=rect.X+6,y=rect.Center.Y-7;
                spriteBatch.Draw(px,new Rectangle(x,y,15,10),textColor);
                spriteBatch.Draw(px,new Rectangle(x+2,y+2,11,6),WikiChrome.Deep);
                spriteBatch.Draw(px,new Rectangle(x+6,y+10,3,2),textColor);
                spriteBatch.Draw(px,new Rectangle(x+3,y+12,9,1),textColor);
                WikiChrome.Label(spriteBatch,Label,new Rectangle(rect.X+19,rect.Y,rect.Width-19,rect.Height),textColor,.74f);
            }
#endif
            else if(Label is "<" or ">")
            {
                int direction=Label=="<"?-1:1;
                WikiChrome.Arrow(spriteBatch,rect.Center.X+direction*2-1,rect.Center.Y,direction,textColor);
            }
            else WikiChrome.Label(spriteBatch,Label,rect,textColor,.74f);

            if (IsMouseHovering && !string.IsNullOrEmpty(Tooltip))
                WikiHover.Offer(this,null,Tooltip);
        }
    }

    private sealed class VanillaPillButton : UIElement
    {
        public string Label { get; set; }
        public bool Disabled {get;set;}
        public bool Selected { get; set; }
        public object? Tag { get; set; }
        private readonly Action onClick;
        private float hoverLerp;

        internal WikiIconRef? NavIcon;
        internal bool ShowNavIcon;
        public VanillaPillButton(string label, Action onClick)
        {
            Label = label;
            this.onClick = onClick;
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if(!Disabled)onClick();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            hoverLerp = VanillaWikiTheme.SmoothApproach(hoverLerp, IsMouseHovering ? 1f : 0f, 18f, (float)gameTime.ElapsedGameTime.TotalSeconds);
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            bool nav=Tag is MainTab;
            Color fill=Color.Lerp(nav?WikiChrome.Deep:WikiChrome.Row,WikiChrome.Hover,hoverLerp);
            Color edge=Color.Lerp(nav?WikiChrome.Deep:WikiChrome.Steel,VanillaWikiTheme.LinkColor,hoverLerp);
            if(Selected){fill=WikiChrome.Active;edge=nav?WikiChrome.Steel:WikiChrome.Gold;}
            if(Disabled){fill=WikiChrome.Deep;edge=WikiChrome.Deep;}
            VanillaWikiTheme.DrawVanillaBox(spriteBatch,rect,fill,edge);
            if(Selected && nav)VanillaWikiTheme.DrawActiveUnderline(spriteBatch,rect,WikiChrome.Gold,2);
            if(Disabled && IsMouseHovering)
                WikiHover.Offer(this,null,WikiUi.T("距离下次可用：","Available in ")+AiVisitLimit.Countdown(FullAiWait));
            Color text=Disabled?VanillaWikiTheme.TextMuted:Selected?WikiChrome.Gold:
                Color.Lerp(VanillaWikiTheme.TextPrimary,WikiChrome.Gold,hoverLerp*.5f);
            if(nav && ShowNavIcon)
            {
                VanillaWikiTheme.DrawNativeIcon(spriteBatch,NavIcon,new Rectangle(rect.X+6,rect.Y+4,20,20));
                rect.X+=23;
                rect.Width-=24;
            }
            float size=Math.Min(.74f,(rect.Width-6)/Math.Max(1f,VanillaWikiTheme.MeasureText(Label,1).X));
            WikiChrome.Label(spriteBatch,Label,rect,text,size);
        }
    }

    private sealed class SectionTocBar : UIElement, IReflowableElement
    {
        private readonly List<VanillaPillButton> chips = [];

        public SectionTocBar(List<CollapsibleSectionCard> sections, Action<CollapsibleSectionCard> onJump)
        {
            foreach (CollapsibleSectionCard card in sections)
            {
                CollapsibleSectionCard captured = card;
                var btn = new VanillaPillButton(card.Heading, () => onJump(captured));
                chips.Add(btn);
                Append(btn);
            }
        }

        public float Reflow(float availableWidth)
        {
            float x = 58f;
            float y = 7f;
            float maxX = Math.Max(140f, availableWidth - 8f);

            foreach (VanillaPillButton chip in chips)
            {
                float w = Math.Clamp(VanillaWikiTheme.MeasureText(chip.Label, 0.74f).X + 16f, 44f, maxX - 16f);
                if (x > 58f && x + w > maxX)
                {
                    x = 10f;
                    y += 30f;
                }
                chip.Left.Set(x, 0f);
                chip.Top.Set(y, 0f);
                chip.Width.Set(w, 0f);
                chip.Height.Set(26f, 0f);
                x += w + 5f;
            }

            float total = y + 33f;
            Width.Set(availableWidth, 0f);
            Height.Set(total, 0f);
            return total;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("目录：","Contents: "), new Vector2(rect.X + 10, rect.Y + 11), VanillaWikiTheme.AccentGold, 0.76f);
        }
    }

    private sealed class OnlineStatusCard : UIElement, IReflowableElement
    {
        private readonly OnlineFetchState state;
        private readonly InlineFlowElement messageFlow;
        private readonly VanillaIconButton? retryButton;

        public OnlineStatusCard(OnlineFetchState state, string? detailMessage, Action onRetry)
        {
            this.state = state;
            string text = state switch
            {
                OnlineFetchState.Loading => WikiUi.T("已展示可读取的游戏数据，正在后台查询 wiki.gg 正文…","Showing game data while checking wiki.gg…"),
                OnlineFetchState.Disabled => string.IsNullOrWhiteSpace(detailMessage)
                    ? WikiUi.T("当前已展示实时游戏数据。你在模组配置中关闭了联网兜底（EnableOnlineFallback），可在配置中开启以联网拉取正文。","Online fallback is off. Enable it in settings to load online articles.")
                    : detailMessage,
                OnlineFetchState.Unavailable => string.IsNullOrWhiteSpace(detailMessage)
                    ? WikiUi.T("本页依据游戏登记数据整理，特殊机制待确认。未能从 wiki.gg 获取到对应正文（可能尚未收录该 Mod 站点、页面名不匹配或网络超时）。","Showing game data. No wiki.gg article found. Check the mod wiki, title or connection.")
                    : detailMessage,
                _ => WikiUi.T("当前已展示来自 tModLoader 内存的实时属性、合成、微光与掉落数据。","Live tModLoader stats, recipes, Shimmer and drops.")
            };

            messageFlow = new InlineFlowElement([new TextInline(text)], _ => { }, 0.78f, VanillaWikiTheme.TextSecondary);
            Append(messageFlow);

            if (state is OnlineFetchState.Unavailable or OnlineFetchState.Idle)
            {
                retryButton = new VanillaIconButton(WikiUi.T("联网重试","Retry online"), WikiUi.T("重新尝试从官方 wiki.gg 拉取正文","Fetch the article from wiki.gg"), onRetry);
                retryButton.Width.Set(84f, 0f);
                retryButton.Height.Set(26f, 0f);
                Append(retryButton);
            }
        }

        public float Reflow(float availableWidth)
        {
            float contentW = Math.Max(100f, availableWidth - (retryButton is not null ? 114f : 24f));
            float msgH = messageFlow.Reflow(contentW);
            messageFlow.Left.Set(14f, 0f);
            messageFlow.Top.Set(28f, 0f);

            float total = Math.Max(58f, msgH + 38f);
            if (retryButton is not null)
            {
                retryButton.Left.Set(Math.Max(14f, availableWidth - 94f), 0f);
                retryButton.Top.Set(26f, 0f);
            }

            Width.Set(availableWidth, 0f);
            Height.Set(total, 0f);
            return total;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            Color accent = state switch
            {
                OnlineFetchState.Loading => VanillaWikiTheme.LinkColor,
                OnlineFetchState.Unavailable => new Color(255, 190, 95),
                _ => VanillaWikiTheme.AccentGold
            };
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder);
            spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X + 2, rect.Y + 2, 4, Math.Max(1, rect.Height - 4)), accent);

            string title = state switch
            {
                OnlineFetchState.Loading => WikiUi.T("联网补充中（wiki.gg）...","Loading wiki.gg..."),
                OnlineFetchState.Disabled => WikiUi.T("实时游戏数据词条（联网兜底已关闭）","Game data (offline)"),
                OnlineFetchState.Unavailable => WikiUi.T("实时游戏数据词条（暂未拉取到联网正文）","Game data (article unavailable)"),
                _ => WikiUi.T("实时游戏数据词条","Live game data")
            };
            VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(rect.X + 14, rect.Y + 6), accent, 0.80f);
        }
    }

    private sealed class SourceAttributionFooter : UIElement, IReflowableElement
    {
        private readonly string infoText;
        private readonly VanillaIconButton copyBtn;

        public SourceAttributionFooter(WikiSource source, Action<string> onCopyUrl)
        {
            string url = source.WikiUrl ?? "";
            string rev = string.IsNullOrWhiteSpace(source.Version) ? "" : WikiUi.Format(" · 修订 {0}"," · Revision {0}",source.Version);
            infoText = WikiUi.Format("数据来源：{0}{1} · CC BY-NC-SA 4.0","Source: {0}{1} · CC BY-NC-SA 4.0",VanillaWikiTheme.GetOriginLabel(source.Origin),rev);

            copyBtn = new VanillaIconButton(WikiUi.T("复制链接","Copy link"), url, () => onCopyUrl(url));
            copyBtn.Width.Set(78f, 0f);
            copyBtn.Height.Set(24f, 0f);
            Append(copyBtn);
        }

        public float Reflow(float availableWidth)
        {
            copyBtn.Left.Set(Math.Max(10f, availableWidth - 86f), 0f);
            copyBtn.Top.Set(5f, 0f);
            Width.Set(availableWidth, 0f);
            Height.Set(34f, 0f);
            return 34f;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.HeaderBg * 0.78f, VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, infoText, new Vector2(rect.X + 10, rect.Y + 9), VanillaWikiTheme.TextMuted, 0.72f);
        }
    }
}
