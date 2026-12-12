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

internal sealed class WikiMainUIState : UIState
{
    public enum MainTab { Wiki, Progression, Todo, Planner, Ai, Settings, QuickAi }
    private enum FilterMode { All, Guides, Weapons, Equipment, Items, Bosses, Npcs, WorldAndMechanics, Bookmarks }
    private enum OnlineFetchState { Idle, Loading, Loaded, Unavailable, Disabled }
    [Flags] private enum ResizeEdge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

    private sealed record EnrichCompletion(string EntryId, OnlineLookupResult Result);
    private sealed record OnlineNavCompletion(WikiLinkTarget Target, WikiEntry? Found);

    private WikiFacade? facade;
    private WikiEntry? currentEntry;
    private MainTab activeTab = MainTab.Wiki;
    private FilterMode filterMode = FilterMode.All;
    private string? selectedSourceMod;
    private string statusHint = "支持拼音首字母(tlr)与空格多词";
    private int totalEntryCount;
    private int offlineEntryCount;

    private OnlineFetchState onlineFetchState = OnlineFetchState.Idle;
    private string? onlineDetailMessage;
    private bool preferOriginalTranslation;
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
    private VanillaIconButton bookmarkButton = null!;
    private VanillaIconButton modFilterButton = null!;
    private VanillaIconButton aiButton = null!;
    private VanillaIconButton maximizeButton = null!;
    private VanillaIconButton closeButton = null!;

    private AdventureChatView chatPage=null!,quickAiPage=null!;
    private WikiSettingsView configPage=null!;
    internal ExplorationTrailSidebar AgentTrailView=>trailSidebar;
    internal string PageName=>activeTab switch{MainTab.Wiki=>"encyclopedia",MainTab.Todo=>"todo",MainTab.Planner=>"planner",
        MainTab.Progression=>"progression",MainTab.Ai=>"ai",MainTab.QuickAi=>"quick_ai",MainTab.Settings=>"settings",_=>"encyclopedia"};
    internal string? DisplayedEntry=>currentEntry?.Id;
    internal bool CapturingKey=>activeTab==MainTab.Settings && configPage.CapturingKey;
    internal bool ShowsChat=>activeTab==MainTab.Ai;
    internal bool ShowsQuickAi=>activeTab==MainTab.QuickAi;
    internal bool ShowsPlanner=>activeTab==MainTab.Planner;
    internal string BoardReference()=>plannerView.ReferenceText();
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
    private double lastHeaderClickTime;
    private bool windowPositioned;

    private float panelWidth = 1080f;
    private float panelHeight = 650f;
    private float lastDetailContentWidth = -1f;
    private const float SidebarWidth = 258f;
    private const float HeaderHeight = 44f;
    private const float FooterHeight = 26f;
    private const float SearchListTop = 168f;
    private const float SplitterWidth = 8f;
    private const float MinWindowWidth = 860f;
    private const float MinWindowHeight = 500f;

    public bool IsSearchFocused =>
        chatPage?.Focused==true || quickAiPage?.Focused==true || configPage?.Focused==true || searchInput?.Focused == true ||
        todoView?.IsAnyInputFocused == true ||
        plannerView?.IsAnyInputFocused == true;

    public bool TryCancelTransientMode()
    {
        if(CapturingKey){configPage.CancelKeyCapture();return true;}
        if (trailSidebar?.HasPendingGhost == true)
        {
            trailSidebar.CancelPendingGhost();
            statusHint = "已取消自由放置虚影。";
            return true;
        }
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
        statusHint = $"已将待办树「{task.Title}」（共 {created.Nodes.Count} 个节点）一键转为规划板！";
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

        homeButton = new VanillaIconButton(WikiL10n.T("首页", "Home"), WikiL10n.T("返回百科欢迎界面", "Return to Wiki home screen"), () =>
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

        backButton = new VanillaIconButton("←", WikiL10n.T("后退", "Back"), () =>
        {
            if (facade?.History.GoBack() is null)
                return;
            SwitchTab(MainTab.Wiki);
            SoundEngine.PlaySound(SoundID.MenuTick);
            UpdateNavButtons();
        });
        backButton.Left.Set(58f, 0f);
        backButton.Top.Set(8f, 0f);
        backButton.Width.Set(28f, 0f);
        backButton.Height.Set(28f, 0f);
        windowRoot.Append(backButton);

        forwardButton = new VanillaIconButton("→", WikiL10n.T("前进", "Forward"), () =>
        {
            if (facade?.History.GoForward() is null)
                return;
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

        aiButton = new VanillaIconButton(WikiL10n.T("⚙ 配置", "⚙ Config"), WikiL10n.T("百科与 AI 设置", "Wiki & AI Settings"), ()=>SwitchTab(MainTab.Settings));
        aiButton.Top.Set(8f, 0f);
        aiButton.Width.Set(52f, 0f);
        aiButton.Height.Set(28f, 0f);
        aiButton.HighlightGold = true;
        windowRoot.Append(aiButton);

        modFilterButton = new VanillaIconButton(WikiL10n.T("来源:全部", "Mod: All"), WikiL10n.T("点击切换筛选来源（原版 / 已装模组）", "Click to filter by source mod (Vanilla / Installed Mods)"), CycleSourceModFilter);
        modFilterButton.Left.Set(10f, 0f);
        modFilterButton.Top.Set(138f, 0f);
        modFilterButton.Width.Set(SidebarWidth - 16f, 0f);
        modFilterButton.Height.Set(24f, 0f);

        bookmarkButton = new VanillaIconButton(WikiL10n.T("☆收藏", "☆Save"), WikiL10n.T("收藏或取消收藏当前词条", "Bookmark or remove current entry"), () =>
        {
            if (facade is null || currentEntry is null)
                return;
            bool now = facade.History.ToggleBookmark(currentEntry.Id);
            SoundEngine.PlaySound(SoundID.MenuTick);
            UpdateNavButtons();
            if (filterMode == FilterMode.Bookmarks)
                RefreshSearchResults();
            statusHint = now ? $"已收藏：{currentEntry.Title}" : $"已取消收藏：{currentEntry.Title}";
        });
        bookmarkButton.Top.Set(8f, 0f);
        bookmarkButton.Width.Set(64f, 0f);
        bookmarkButton.Height.Set(28f, 0f);
        windowRoot.Append(bookmarkButton);

        maximizeButton = new VanillaIconButton(WikiL10n.T("全屏", "Max"), WikiL10n.T("全屏最大化 / 还原窗口（双击顶部空白栏也可切换）", "Maximize / restore window (double-click header to toggle)"), ToggleMaximize);
        maximizeButton.Top.Set(8f, 0f);
        maximizeButton.Width.Set(44f, 0f);
        maximizeButton.Height.Set(28f, 0f);
        windowRoot.Append(maximizeButton);

        closeButton = new VanillaIconButton("×", WikiL10n.T("关闭百科", "Close Wiki"), () => OnCloseRequested?.Invoke());
        closeButton.Top.Set(8f, 0f);
        closeButton.Width.Set(28f, 0f);
        closeButton.Height.Set(28f, 0f);
        windowRoot.Append(closeButton);

        // Wiki tab container
        wikiContainer = new UIElement();
        wikiContainer.Top.Set(HeaderHeight + 2f, 0f);
        windowRoot.Append(wikiContainer);

        searchInput = new VanillaSearchInput();
        searchInput.Left.Set(10f, 0f);
        searchInput.Top.Set(8f, 0f);
        searchInput.Width.Set(SidebarWidth - 16f, 0f);
        searchInput.OnTextChanged += _ => RefreshSearchResults();
        searchInput.OnSubmitted += _ => OpenFirstSearchResult();
        wikiContainer.Append(searchInput);

        AddPlanBFilterChips();
        wikiContainer.Append(modFilterButton);

        searchList = new SmoothScrollList();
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

        detailList = new SmoothScrollList();
        detailList.Left.Set(SidebarWidth + 12f, 0f);
        detailList.Top.Set(8f, 0f);
        detailList.ListPadding = 8f;
        wikiContainer.Append(detailList);

        detailScrollbar = new UIScrollbar();
        detailScrollbar.Top.Set(10f, 0f);
        detailScrollbar.Width.Set(20f, 0f);
        detailList.SetScrollbar(detailScrollbar);
        wikiContainer.Append(detailScrollbar);

        trailSidebar = new ExplorationTrailSidebar(
            onJumpToEntry: target => NavigateInternal(target, fromLink: false),
            onSaveAsNewBoard: subgraph =>
            {
                if (facade is null) return;
                PlannerBoard created = facade.Planner.CreateBoardFromSubgraph(subgraph.DefaultBoardName, subgraph.Nodes, subgraph.Edges, verticalLayout: true);
                SwitchTab(MainTab.Planner);
                plannerView.FitAllNodes();
                statusHint = $"已将 2D 探索树单开为新规划板「{created.Name}」（共 {created.Nodes.Count} 节点）！";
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
        trailSidebar.Top.Set(2f, 0f);
        wikiContainer.Append(trailSidebar);

        progressionView = new ProgressionAdvisorView(
            onNavigateToWiki: target => OnKeyword?.Invoke(target),
            onStatusMessage: msg => statusHint = msg,
            onSwitchToPlanner: () => SwitchTab(MainTab.Planner));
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
            ()=>currentEntry==null?"":"当前百科词条："+currentEntry.Title+" "+currentEntry.Summary[..Math.Min(160,currentEntry.Summary.Length)],BoardReference,
            onToggleMode:()=>SwitchTab(MainTab.QuickAi),
            toggleLabel:WikiL10n.T("⇄ 快速 AI","⇄ Quick AI"));
        quickAiPage=new AdventureChatView(AiChatMode.QuickTab,target=>OnKeyword?.Invoke(target),()=>SwitchTab(MainTab.Settings),()=>"",BoardReference,
            onToggleMode:()=>{if(FullAiWait>0)statusHint=WikiL10n.T("完整 AI 冷却中："+AiVisitLimit.Countdown(FullAiWait),"Full AI cooldown: "+AiVisitLimit.Countdown(FullAiWait));else SwitchTab(MainTab.Ai);},
            toggleLabel:WikiL10n.T("⇄ 完整 AI","⇄ Full AI"));
        quickAiPage.Top.Set(HeaderHeight+2,0);
        configPage=new WikiSettingsView();
        chatPage.Top.Set(HeaderHeight+2,0);configPage.Top.Set(HeaderHeight+2,0);
        plannerView.OnSizeTierChanged += _ => SaveWindowLayout();
        plannerView.OnOpenAiPlannerRequested += () => OnOpenAiPlannerRequested?.Invoke();
        plannerView.OnOpenAiPlannerNodeRequested += node => OnOpenAiPlannerNodeRequested?.Invoke(node);
        plannerView.Top.Set(HeaderHeight + 2f, 0f);

        ApplyWindowGeometry(centerOnScreen: true);
    }

    private void AddMainTabButtons()
    {
        (MainTab Tab, string Label, float W)[] tabs =
        [
            (MainTab.Wiki, WikiL10n.T("百科检索", "Wiki"), 74f),
            (MainTab.Progression, WikiL10n.T("时期推荐", "Tier Guide"), 74f),
            (MainTab.Todo, WikiL10n.T("待办任务", "Todo"), 74f),
            (MainTab.Planner, WikiL10n.T("规划板", "Planner"), 64f),
            (MainTab.Ai, WikiL10n.T("完整 AI","Full AI"), 72f),
            (MainTab.QuickAi, WikiL10n.T("快速 AI","Quick AI"), 72f)
        ];

        float x = 126f;
        foreach (var (tab, label, w) in tabs)
        {
            MainTab captured = tab;
            var btn = new VanillaPillButton(label, () =>
            {
                SwitchTab(captured);
                SoundEngine.PlaySound(SoundID.MenuTick);
            });
            btn.Left.Set(x, 0f);
            btn.Top.Set(8f, 0f);
            btn.Width.Set(w, 0f);
            btn.Height.Set(28f, 0f);
            btn.Tag = captured;
            tabButtons.Add(btn);
            windowRoot.Append(btn);
            x += w + 5f;
        }
        UpdateTabHighlights();
    }

    public void SwitchTab(MainTab tab)
    {
        if (activeTab == tab && GetTabElement(tab).Parent is not null)
            return;

        WikiHover.Clear();
        if((tab is MainTab.Ai or MainTab.QuickAi) && !AdventureChat.Settings.AiEnabled)return;
        if(tab==MainTab.Ai && FullAiWait>0)return;
        if(activeTab==MainTab.QuickAi || tab==MainTab.QuickAi)quickAiPage.ResetPortable();
        if(activeTab==MainTab.Settings)configPage.Leave();
        if(activeTab==MainTab.Planner){plannerView.CancelKeywordPlacement();plannerView.ClearChatReturn();}
        BlurSearch();
        activeTab = tab;
        UpdateTabHighlights();

        wikiContainer.Remove();
        progressionView.Remove();
        todoView.Remove();
        plannerView.Remove();chatPage.Remove();quickAiPage.Remove();configPage.Remove();
        if(tab==MainTab.Settings)configPage.Open();

        windowRoot.Append(GetTabElement(tab));
        if (tab == MainTab.Progression)
            progressionView.Refresh(syncToCurrentStage: false);
        else if (tab == MainTab.Todo)
            todoView.RebuildTasks();

        ApplyWindowGeometry(centerOnScreen: false);
    }

    private UIElement GetTabElement(MainTab tab) => tab switch
    {
        MainTab.Ai => chatPage,
        MainTab.QuickAi => quickAiPage,
        MainTab.Settings => configPage,
        MainTab.Progression => progressionView,
        MainTab.Todo => todoView,
        MainTab.Planner => plannerView,
        _ => wikiContainer
    };

    private void UpdateTabHighlights()
    {
        foreach (VanillaPillButton btn in tabButtons)
            btn.Selected = btn.Tag is MainTab t && t == activeTab;
    }

    private void AddPlanBFilterChips()
    {
        // Plan B: clean 3x3 flat category grid (tall enough for crisp CJK centering!)
        (FilterMode Mode, string Label)[] chips =
        [
            (FilterMode.All, WikiL10n.T("全部", "All")),
            (FilterMode.Guides, WikiL10n.T("攻略", "Guides")),
            (FilterMode.Weapons, WikiL10n.T("武器", "Weapons")),
            (FilterMode.Equipment, WikiL10n.T("装备", "Gear")),
            (FilterMode.Items, WikiL10n.T("物品", "Items")),
            (FilterMode.Bosses, "Boss"),
            (FilterMode.Npcs, "NPC"),
            (FilterMode.WorldAndMechanics, WikiL10n.T("世界/机制", "World")),
            (FilterMode.Bookmarks, WikiL10n.T("★收藏", "★Saved"))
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
        facade = wikiFacade;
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

        UpdateModFilterLabel();
        RefreshSearchResults();

        if (currentEntry is null)
            ShowWelcomeScreen();
        UpdateNavButtons();
    }

    public void UnbindFacade()
    {
        CancelPendingEnrich();
        todoView?.Unbind();
        plannerView?.Unbind();
        facade = null;
    }

    private static long FullAiWait=>AiVisitPlayer.Current?.WaitSeconds(AiVisitPlayer.Now)??0;
    public void OnOpened(bool autoFocusSearch = true)
    {
        if(ShowsChat && (FullAiWait>0 || !AdventureChat.Settings.AiEnabled))SwitchTab(MainTab.Wiki);
        if (!windowPositioned)
        {
            WindowLayoutState saved = WindowLayoutStore.Load();
            trailSidebar.Collapsed = saved.TrailCollapsed;
            trailSidebar.ExpandedWidth = saved.TrailWidth;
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
                    windowRoot.Left.Set(8f, 0f);
                    windowRoot.Top.Set(8f, 0f);
                    panelWidth = Math.Max(MinWindowWidth, Main.screenWidth - 16f);
                    panelHeight = Math.Max(MinWindowHeight, Main.screenHeight - 16f);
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
            if (isMaximized)
            {
                windowRoot.Left.Set(8f, 0f);
                windowRoot.Top.Set(8f, 0f);
                panelWidth = Math.Max(MinWindowWidth, Main.screenWidth - 16f);
                panelHeight = Math.Max(MinWindowHeight, Main.screenHeight - 16f);
            }
            ApplyWindowGeometry(centerOnScreen: false);
        }

        RefreshSearchResults();
        if (currentEntry is null && activeTab == MainTab.Wiki)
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
        if(activeTab==MainTab.QuickAi)quickAiPage.ResetPortable();
        plannerView?.ClearChatReturn();
        plannerView?.CancelKeywordPlacement();
        if(activeTab==MainTab.Settings)configPage.Leave();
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
            windowRoot.Left.Set(8f, 0f);
            windowRoot.Top.Set(8f, 0f);
            panelWidth = Math.Max(MinWindowWidth, Main.screenWidth - 16f);
            panelHeight = Math.Max(MinWindowHeight, Main.screenHeight - 16f);
        }

        UpdateMaximizeButtonLabel();
        ApplyWindowGeometry(centerOnScreen: false);
        SaveWindowLayout();
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void UpdateMaximizeButtonLabel()
    {
        if (maximizeButton is not null)
            maximizeButton.Label = isMaximized ? "还原" : "全屏";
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
            TrailWidth = trailSidebar?.ExpandedWidth ?? 268f,
            TrailCollapsed = trailSidebar?.Collapsed ?? false,
            TrailSizeTier = trailSidebar?.SizeTier ?? 2,
            PlannerSizeTier = plannerView?.SizeTier ?? 2
        });
    }

    public void BlurSearch()
    {
        searchInput?.Blur();
        todoView?.BlurInput();
        plannerView?.BlurInput();chatPage?.Blur();quickAiPage?.Blur();
    }

    public void ShowStatusMessage(string message) => statusHint = message;

    public void ShowWelcomeScreen()
    {
        CancelPendingEnrich();
        currentEntry = null;
        UpdateNavButtons();
        UpdateSearchSelectionHighlight();
        RebuildWelcomeView();
        statusHint = $"欢迎使用泰拉瑞亚游戏内百科  ·  离线中文正文 {offlineEntryCount} 篇 / 实时数据 {totalEntryCount} 条";
    }

    public void NavigateTo(WikiLinkTarget target) => NavigateInternal(target, fromLink: true);

    private void NavigateInternal(WikiLinkTarget target, bool fromLink)
    {
        if (facade is null)
            return;
        if (activeTab != MainTab.Wiki)
            SwitchTab(MainTab.Wiki);

        nextNavigationIsLink = fromLink;
        WikiEntry? entry = facade.NavigateTo(target);
        if (entry is not null)
        {
            ShowEntry(entry);
            return;
        }
        nextNavigationIsLink = false;

        if (ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback && !string.IsNullOrWhiteSpace(target.Title))
        {
            statusHint = $"本地未收录「{target.Title}」，正在尝试联网查找...";
            WikiFacade captured = facade;
            _ = Task.Run(async () =>
            {
                try
                {
                    WikiEntry? onlineEntry = await captured.Online.FetchAsync(target).ConfigureAwait(false);
                    pendingOnlineNavs.Enqueue(new OnlineNavCompletion(target, onlineEntry));
                }
                catch
                {
                    pendingOnlineNavs.Enqueue(new OnlineNavCompletion(target, null));
                }
            });
            return;
        }

        statusHint = $"未找到目标词条：{target.Title ?? "未知词条"}";
    }

    public void ShowEntry(WikiEntry entry)
    {
        CancelPendingEnrich();
        bool fromLink = nextNavigationIsLink;
        nextNavigationIsLink = false;
        currentEntry = entry;
        preferOriginalTranslation = false;
        if(!WikiUISystem.ApplyingAgentPage)trailSidebar?.RecordVisit(entry, fromLink);
        onlineFetchState = entry.Sections.Count > 0 ? OnlineFetchState.Loaded : OnlineFetchState.Idle;
        statusHint = $"当前：{entry.Title}  ·  {VanillaWikiTheme.GetOriginLabel(entry.Source.Origin)}（{entry.SourceMod}）  ·  库容 {totalEntryCount}";
        UpdateNavButtons();
        RebuildDetailView();
        UpdateSearchSelectionHighlight();

        if (!WikiUISystem.ApplyingAgentPage && entry.Sections.Count == 0)
            TriggerOnlineEnrich(entry, isManualRetry: false);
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

    private void TriggerOnlineEnrich(WikiEntry targetEntry, bool isManualRetry)
    {
        if (facade is null)
            return;

        if (!ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback)
        {
            onlineFetchState = OnlineFetchState.Disabled;
            if (isManualRetry)
            {
                statusHint = "已在模组配置中关闭联网兜底（EnableOnlineFallback）。";
                RebuildDetailView();
            }
            return;
        }

        CancelPendingEnrich();
        onlineFetchState = OnlineFetchState.Loading;
        onlineDetailMessage = null;
        statusHint = $"正在从官方 Wiki 联网加载「{targetEntry.Title}」正文...";
        RebuildDetailView();

        var cts = new CancellationTokenSource();
        enrichCts = cts;
        CancellationToken token = cts.Token;
        WikiFacade capturedFacade = facade;

        _ = Task.Run(async () =>
        {
            try
            {
                OnlineLookupResult lookup = await capturedFacade.TryEnrichOnlineDetailedAsync(targetEntry, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    pendingEnrichCompletions.Enqueue(new EnrichCompletion(targetEntry.Id, lookup));
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                if (!token.IsCancellationRequested)
                    pendingEnrichCompletions.Enqueue(new EnrichCompletion(targetEntry.Id, new OnlineLookupResult(OnlineLookupStatus.NetworkOrRateLimited, targetEntry, "联网查询发生异常，已保留实时数据。")));
            }
        }, token);
    }

    private void ProcessPendingOnlineCompletions()
    {
        while (pendingEnrichCompletions.TryDequeue(out EnrichCompletion? completion))
        {
            if (currentEntry is null || completion.EntryId != currentEntry.Id)
                continue;

            OnlineLookupResult res = completion.Result;
            if (res.Status == OnlineLookupStatus.Success && res.Entry is { } enriched && enriched.Sections.Count > 0)
            {
                currentEntry = enriched;
                onlineFetchState = OnlineFetchState.Loaded;
                onlineDetailMessage = null;
                statusHint = $"已联网补充「{enriched.Title}」正文（已写入 7 天本地缓存）";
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
                    ? "未能从官方 wiki.gg 获取到对应正文，已保留完整实时游戏数据。"
                    : res.Message;
                statusHint = $"「{currentEntry.Title}」：{onlineDetailMessage}";
                RebuildDetailView();
            }
        }

        while (pendingOnlineNavs.TryDequeue(out OnlineNavCompletion? nav))
        {
            if (nav.Found is { } found)
            {
                SwitchTab(MainTab.Wiki);
                ShowEntry(found);
            }
            else
            {
                statusHint = $"未在本地或联网 Wiki 中找到词条：{nav.Target.Title ?? "未知词条"}";
            }
        }
    }

    private void CycleSourceModFilter()
    {
        if (facade is null)
            return;

        var mods = facade.Repository.GetAvailableMods().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (mods.Count <= 1)
        {
            selectedSourceMod = null;
            UpdateModFilterLabel();
            return;
        }

        if (selectedSourceMod is null)
            selectedSourceMod = mods[0];
        else
        {
            int idx = mods.FindIndex(m => string.Equals(m, selectedSourceMod, StringComparison.OrdinalIgnoreCase));
            selectedSourceMod = (idx < 0 || idx + 1 >= mods.Count) ? null : mods[idx + 1];
        }

        SoundEngine.PlaySound(SoundID.MenuTick);
        UpdateModFilterLabel();
        RefreshSearchResults();
    }

    private void UpdateModFilterLabel()
    {
        if (modFilterButton is null)
            return;
        modFilterButton.Label = selectedSourceMod switch
        {
            null => "来源:全部",
            "Terraria" => "来源:原版",
            _ => "模组:" + (selectedSourceMod.Length > 4 ? selectedSourceMod[..4] + "…" : selectedSourceMod)
        };
    }

    private void UpdateFilterChipHighlights()
    {
        foreach (VanillaPillButton btn in filterButtons)
            btn.Selected = btn.Tag is FilterMode m && m == filterMode;
    }

    private void UpdateNavButtons()
    {
        if (backButton is null || forwardButton is null || bookmarkButton is null)
            return;
        backButton.Enabled = facade?.History.CanGoBack == true;
        forwardButton.Enabled = facade?.History.CanGoForward == true;
        bool bookmarked = facade is not null && currentEntry is not null && facade.History.IsBookmarked(currentEntry.Id);
        bookmarkButton.Label = bookmarked ? "★已藏" : "☆收藏";
        bookmarkButton.HighlightGold = bookmarked;
    }

    private void RefreshSearchResults()
    {
        if (facade is null || searchList is null)
            return;

        string query = searchInput?.Text?.Trim() ?? "";
        List<SearchHit> hits = [];

        if (filterMode == FilterMode.Bookmarks)
        {
            IReadOnlyList<string> ids = facade.History.GetBookmarks();
            if (string.IsNullOrEmpty(query))
            {
                foreach (string id in ids)
                {
                    if (facade.Repository.GetById(id) is { } entry)
                        hits.Add(new SearchHit(entry.Id, entry.Title, entry.EnglishTitle, entry.Kind, entry.SourceMod, entry.PrimaryIcon, 100, "收藏"));
                }
            }
            else
            {
                HashSet<string> bookmarkedSet = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (SearchHit h in facade.Search(query, sourceMod: selectedSourceMod, limit: 200))
                {
                    if (bookmarkedSet.Contains(h.EntryId))
                        hits.Add(h);
                }
            }
        }
        else
        {
            WikiBrowseCategory cat = filterMode switch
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
            // Backend Browse already sorts empty queries strictly A->Z by Pinyin initial!
            hits.AddRange(facade.Browse(query, cat, selectedSourceMod, 160));
        }

        searchList.Clear();
        keyboardSearchIndex = -1;
        foreach (SearchHit hit in hits)
        {
            bool hasOffline = facade.Repository.GetById(hit.EntryId)?.Source.Origin == WikiOrigin.Offline;
            var row = new SearchResultRow(hit, hasOffline, hit.EntryId == currentEntry?.Id, () =>
            {
                NavigateInternal(new WikiLinkTarget(EntryId: hit.EntryId), fromLink: false);
            });
            searchList.Add(row);
        }

        if (hits.Count == 0)
        {
            var empty = new InlineFlowElement([new TextInline("没有找到匹配词条，试试拼音首字母（如 tlr / zytj）或空格多词搜索（如 战士 肉前）。", HexColor: "#A4B3D6")], NavigateTo, 0.78f);
            empty.Reflow(SidebarWidth - 46f);
            searchList.Add(empty);
        }

        searchList.Recalculate();
    }

    private void UpdateSearchSelectionHighlight()
    {
        if (searchList is null)
            return;
        foreach (UIElement item in searchList)
        {
            if (item is SearchResultRow row)
                row.Selected = row.EntryId == currentEntry?.Id;
        }
    }

    private void OpenFirstSearchResult()
    {
        if (searchList is null)
            return;
        List<SearchResultRow> rows = searchList.OfType<SearchResultRow>().ToList();
        if (rows.Count == 0)
            return;
        int idx = (keyboardSearchIndex >= 0 && keyboardSearchIndex < rows.Count) ? keyboardSearchIndex : 0;
        NavigateTo(new WikiLinkTarget(EntryId: rows[idx].EntryId));
        searchInput.Blur();
    }

    private void RebuildWelcomeView()
    {
        if (detailList is null || facade is null)
            return;

        detailList.Clear();
        currentSectionCards.Clear();
        detailScrollbar.ViewPosition = 0f;

        WorldProgressSnapshot snap = facade.Progression.CaptureCurrentProgress();
        StageRecommendation currentStageRec = facade.Progression.GetStageRecommendation(snap.CurrentStage, snap);

        detailList.Add(new WelcomeBannerCard(totalEntryCount, offlineEntryCount));
        detailList.Add(new WelcomeShortcutsGrid(
            currentStageHeading: currentStageRec.Heading,
            pinnedTodoCount: facade.Todos.GetPinnedTasks().Count(t => !t.IsCompleted),
            plannerNodeCount: facade.Planner.CurrentBoard.Nodes.Count,
            onOpenStage: () => SwitchTab(MainTab.Progression),
            onOpenClassSetups: () => NavigateTo(new WikiLinkTarget(EntryId: "wiki:指南:职业设置", Title: "指南:职业设置")),
            onOpenPlanner: () => SwitchTab(MainTab.Planner),
            onOpenTodo: () => SwitchTab(MainTab.Todo)));

        // Recent & Bookmarks quick jump
        List<WikiInline> quickLinks = [];
        IReadOnlyList<string> bookmarks = facade.History.GetBookmarks();
        if (bookmarks.Count > 0)
        {
            quickLinks.Add(new TextInline("★ 收藏夹：", Bold: true, HexColor: "#FFE745"));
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
            quickLinks.Add(new TextInline("最近浏览：", Bold: true, HexColor: "#9FCDF0"));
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
            detailList.Add(new CollapsibleSectionCard("快捷直达", false, [new InlineFlowElement(quickLinks, NavigateTo, 0.80f)], ReflowDetailList));

        // Hotkeys & Tips card
        List<List<WikiInline>> tipLines =
        [
            [new BadgeInline(WikiKeybinds.Label(nameof(WikiKeybinds.ToggleWiki)), "#FFE745"), new TextInline("  开关百科（打开即可直接打字搜索，支持中文 / 英文 / 拼音首字母如 tlr / 空格多词如 战士 肉前）")],
            [new BadgeInline(WikiKeybinds.Label(nameof(WikiKeybinds.QuickSearch)), "#8EE6A8"), new TextInline("  打开便携百科（悬浮单界面搜索，↑↓ 选择 Enter 跳转，Esc 秒关不挡视野）")],
            [new BadgeInline(WikiKeybinds.Label(nameof(WikiKeybinds.InspectUnderCursor)), "#9FCDF0"), new TextInline("  指哪查哪（鼠标指着背包物品、世界怪物、NPC、物块或增益，一键弹出对应百科）")],
            [new TextInline("提示：在规划板内可左键拖拽画布/节点、滚轮缩放、右键创建或连线；待办 HUD 支持拖拽停靠边角与缩放。", HexColor: "#A4B3D6")]
        ];
        detailList.Add(new CollapsibleSectionCard("快捷键与使用技巧", false, [new VanillaListBlockElement(new ListBlock(false, tipLines), NavigateTo)], ReflowDetailList));

        lastDetailContentWidth = -1f;
        ReflowDetailList();
    }

    private void RebuildDetailView()
    {
        if (detailList is null)
            return;

        detailList.Clear();
        currentSectionCards.Clear();
        detailScrollbar.ViewPosition = 0f;

        if (currentEntry is null)
        {
            RebuildWelcomeView();
            return;
        }

        WikiEntry capturedEntry = currentEntry;
        WikiEntry displayEntry = capturedEntry;
        WikiEntry? cachedTrans = facade?.Translator.TryGetCached(capturedEntry);
        bool showTrans = cachedTrans is not null && !preferOriginalTranslation;
        if (showTrans) displayEntry = cachedTrans!;

        var headerCard = new EntryHeaderCard(
            displayEntry,
            onAddTodo: () => AddCurrentEntryToTodo(capturedEntry, expandRecipe: false),
            onTrackRecipe: () => AddCurrentEntryToTodo(capturedEntry, expandRecipe: true),
            onGenerateTree: () => GenerateCurrentEntryPlanTree(capturedEntry));
        detailList.Add(headerCard);

        if (facade is not null && (cachedTrans is not null || WikiTranslationService.NeedsTranslation(capturedEntry)))
        {
            detailList.Add(new WikiTranslateBarElement(facade, capturedEntry, cachedTrans is not null, showTrans, (updated, nowTranslated) =>
            {
                if (!ReferenceEquals(currentEntry,capturedEntry)) return;
                preferOriginalTranslation = !nowTranslated;
                RebuildDetailView();
            }));
        }

        foreach (WikiSection section in displayEntry.Sections)
            currentSectionCards.Add(RichTextFlowRenderer.CreateSectionCard(section, NavigateTo, ReflowDetailList));

        if (currentSectionCards.Count >= 3)
            detailList.Add(new SectionTocBar(currentSectionCards, JumpToSection));

        foreach (UIElement card in RuntimeDataCardBuilder.BuildCards(displayEntry, NavigateTo, ReflowDetailList, HandlePickToTrail, SlotContext.Encyclopedia))
            detailList.Add(card);

        foreach (CollapsibleSectionCard sectionCard in currentSectionCards)
            detailList.Add(sectionCard);

        if (displayEntry.Sections.Count == 0)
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
                    statusHint = $"已复制 Wiki 链接：{url}";
                }
                catch
                {
                    statusHint = $"Wiki 链接：{url}";
                }
            }));
        }

        lastDetailContentWidth = -1f;
        ReflowDetailList();
    }

    private void HandlePickToTrail(WikiLinkTarget target)
    {
        if (facade is null)
            return;
        WikiEntry? picked = facade.Repository.ResolveLink(target);
        if (picked is null)
        {
            statusHint = $"未能定位词条：{target.Title ?? "未知词条"}";
            return;
        }
        if (trailSidebar.Collapsed)
        {
            trailSidebar.Collapsed = false;
            ApplyWindowGeometry(centerOnScreen: false);
            SaveWindowLayout();
        }
        trailSidebar.BeginFreePlaceChild(picked, currentEntry);
    }

    private void AddCurrentEntryToTodo(WikiEntry entry, bool expandRecipe)
    {
        if (facade is null)
            return;

        if (entry.RuntimeData?.Item is ItemRuntimeInfo item)
            facade.Todos.AddItemTask(item.ItemId, 1, expandRecipeIngredients: expandRecipe, pinToHud: true);
        else if (entry.RuntimeData?.Npc is NpcRuntimeInfo npc)
            facade.Todos.AddBossTask(npc.NpcId, pinToHud: true);
        else
            facade.Todos.AddCustomTask(entry.Title, entry.Summary, new WikiLinkTarget(EntryId: entry.Id), entry.PrimaryIcon, pinToHud: true);

        SoundEngine.PlaySound(SoundID.MenuTick);
        statusHint = expandRecipe
            ? $"已将「{entry.Title}」及直接配方材料拆入边角待办 HUD！"
            : $"已将「{entry.Title}」加入边角待办 HUD！";
    }

    private void GenerateCurrentEntryPlanTree(WikiEntry entry)
    {
        if (facade is null || entry.RuntimeData?.Item is not ItemRuntimeInfo item)
            return;

        IReadOnlyList<PlannerNode> nodes = facade.Planner.GenerateRecipeTree(item.ItemId);
        SoundEngine.PlaySound(SoundID.MenuTick);
        SwitchTab(MainTab.Planner);
        statusHint = $"已在规划板为「{entry.Title}」展开 {nodes.Count} 个合成树节点！";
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
        float availW = Math.Max(220f, panelWidth - SidebarWidth - trailW - splitReserve - 56f);
        lastDetailContentWidth = availW;

        foreach (UIElement el in detailList)
        {
            if (el is IReflowableElement reflowable)
                reflowable.Reflow(availW);
        }
        detailList.Recalculate();
    }

    private void ApplyWindowGeometry(bool centerOnScreen)
    {
        panelWidth = Math.Clamp(panelWidth, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
        panelHeight = Math.Clamp(panelHeight, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));

        windowRoot.Width.Set(panelWidth, 0f);
        windowRoot.Height.Set(panelHeight, 0f);

        if (centerOnScreen)
        {
            windowRoot.Left.Set((Main.screenWidth - panelWidth) * 0.5f, 0f);
            windowRoot.Top.Set((Main.screenHeight - panelHeight) * 0.5f, 0f);
        }
        else
        {
            float clampedX = Math.Clamp(windowRoot.Left.Pixels, 8f, Math.Max(8f, Main.screenWidth - panelWidth - 8f));
            float clampedY = Math.Clamp(windowRoot.Top.Pixels, 8f, Math.Max(8f, Main.screenHeight - panelHeight - 8f));
            windowRoot.Left.Set(clampedX, 0f);
            windowRoot.Top.Set(clampedY, 0f);
        }

        // Right-aligned header controls (clean decluttered bar: 配置 | 收藏 | 全屏 | ×)
        closeButton.Left.Set(panelWidth - 36f, 0f);
        maximizeButton.Left.Set(panelWidth - 84f, 0f);
        bookmarkButton.Left.Set(panelWidth - 152f, 0f);
        aiButton.Left.Set(panelWidth - 208f, 0f);

        float bodyH = Math.Max(260f, panelHeight - HeaderHeight - FooterHeight - 4f);
        wikiContainer.Width.Set(panelWidth, 0f);
        wikiContainer.Height.Set(bodyH, 0f);

        float listHeight = Math.Max(140f, bodyH - SearchListTop - 8f);
        searchList.Height.Set(listHeight, 0f);
        searchScrollbar.Height.Set(listHeight - 4f, 0f);

        // Clamp exploration tree width so both Detail pane (>= 280px) and 2D Trail (>= 200px) stay clearly readable
        if (trailSidebar is not null && !trailSidebar.Collapsed)
        {
            float maxTrail = Math.Min(580f, Math.Max(200f, panelWidth - SidebarWidth - SplitterWidth - 336f));
            if (trailSidebar.ExpandedWidth > maxTrail)
                trailSidebar.ExpandedWidth = maxTrail;
        }

        float trailW = trailSidebar?.DesiredWidth ?? 0f;
        float splitReserve = (trailSidebar is not null && !trailSidebar.Collapsed) ? SplitterWidth : 0f;
        if (trailSidebar is not null)
        {
            trailSidebar.Left.Set(panelWidth - trailW - 4f, 0f);
            trailSidebar.Width.Set(trailW, 0f);
            trailSidebar.Height.Set(bodyH - 4f, 0f);
        }

        float detailWidth = Math.Max(240f, panelWidth - SidebarWidth - trailW - splitReserve - 52f);
        float detailHeight = Math.Max(200f, bodyH - 16f);
        detailList.Width.Set(detailWidth, 0f);
        detailList.Height.Set(detailHeight, 0f);
        detailScrollbar.Left.Set(panelWidth - trailW - splitReserve - 30f, 0f);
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
        int y = winRect.Y + (int)HeaderHeight + 4;
        int h = Math.Max(40, winRect.Height - (int)HeaderHeight - (int)FooterHeight - 10);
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
        var aiTab=tabButtons[^2];
        var quickTab=tabButtons[^1];
        long wait=FullAiWait;
        if(wait!=lastAiWait)
        {
            lastAiWait=wait;
            string fullLabel=WikiL10n.T("完整 AI","Full AI");
            aiTab.Label=wait>0?$"{fullLabel} {AiVisitLimit.Countdown(wait)}":fullLabel;
            aiTab.Disabled=wait>0;
            quickAiPage.SetModeToggleLabel(wait>0?aiTab.Label:"⇄ "+fullLabel,wait>0);
            float width=wait>0?112f:72f;
            if(aiTab.Width.Pixels!=width)
            {
                aiTab.Width.Set(width,0);quickTab.Left.Set(aiTab.Left.Pixels+width+5,0);
                aiTab.Recalculate();quickTab.Recalculate();
            }
        }
        if(AdventureChat.Settings.AiEnabled && aiTab.Parent==null)
        {
            windowRoot.Append(aiTab);windowRoot.Append(quickTab);
            aiTab.Recalculate();quickTab.Recalculate();
        }
        else if(!AdventureChat.Settings.AiEnabled && aiTab.Parent!=null)
        {
            aiTab.Remove();quickTab.Remove();
            if(ShowsChat || ShowsQuickAi)SwitchTab(MainTab.Wiki);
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
                    if (keyboardSearchIndex < 0 || keyboardSearchIndex >= rows.Count)
                        keyboardSearchIndex = down ? 0 : rows.Count - 1;
                    else
                        keyboardSearchIndex = (keyboardSearchIndex + (down ? 1 : -1) + rows.Count) % rows.Count;
                    for (int i = 0; i < rows.Count; i++)
                        rows[i].Selected = (i == keyboardSearchIndex) || rows[i].EntryId == currentEntry?.Id;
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

        Rectangle dragBar = new(winRect.X + 515, winRect.Y + 4, Math.Max(0, winRect.Width - 730), (int)HeaderHeight - 6);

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
            else if (dragBar.Contains(mouse))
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
                    if (isMaximized)
                    {
                        // Browser behavior: dragging a maximized title bar restores around cursor horizontally
                        float ratio = Math.Clamp((Main.MouseScreen.X - winRect.X) / Math.Max(1f, winRect.Width), 0.15f, 0.85f);
                        isMaximized = false;
                        panelWidth = Math.Clamp(restoreWidth, MinWindowWidth, Math.Max(MinWindowWidth, Main.screenWidth - 16f));
                        panelHeight = Math.Clamp(restoreHeight, MinWindowHeight, Math.Max(MinWindowHeight, Main.screenHeight - 16f));
                        float newLeft = Math.Clamp(Main.MouseScreen.X - panelWidth * ratio, 8f, Math.Max(8f, Main.screenWidth - panelWidth - 8f));
                        windowRoot.Left.Set(newLeft, 0f);
                        windowRoot.Top.Set(8f, 0f);
                        UpdateMaximizeButtonLabel();
                        ApplyWindowGeometry(centerOnScreen: false);
                    }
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
            float maxTrail = Math.Min(580f, Math.Max(200f, panelWidth - SidebarWidth - SplitterWidth - 336f));
            float nextTrail = Math.Clamp(splitterStartTrailWidth - (Main.MouseScreen.X - splitterStartMouseX), 200f, maxTrail);
            trailSidebar.ExpandedWidth = nextTrail;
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
                left = Math.Clamp(resizeStartRect.Left + delta.X, 8f, right - MinWindowWidth);
            if ((activeResizeEdge & ResizeEdge.Right) != 0)
                right = Math.Clamp(resizeStartRect.Right + delta.X, left + MinWindowWidth, Main.screenWidth - 8f);
            if ((activeResizeEdge & ResizeEdge.Top) != 0)
                top = Math.Clamp(resizeStartRect.Top + delta.Y, 8f, bottom - MinWindowHeight);
            if ((activeResizeEdge & ResizeEdge.Bottom) != 0)
                bottom = Math.Clamp(resizeStartRect.Bottom + delta.Y, top + MinWindowHeight, Main.screenHeight - 8f);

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
        VanillaWikiTheme.DrawShadow(spriteBatch, win, spread: 6, alpha: 0.34f);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, win, VanillaWikiTheme.WindowSurface, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

        Rectangle header = new(win.X + 2, win.Y + 2, win.Width - 4, (int)HeaderHeight);
        VanillaWikiTheme.DrawVerticalGradient(spriteBatch, header, new Color(40, 54, 106) * 0.98f, new Color(25, 34, 70) * 0.98f, bands: 8);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, header.Bottom, win.Width - 4, 1), VanillaWikiTheme.WindowInnerBorder * 0.7f);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, header.Bottom + 1, win.Width - 4, 1), VanillaWikiTheme.WindowBorder);

        if (activeTab == MainTab.Wiki)
        {
            Rectangle sidebar = new(win.X + 2, header.Bottom + 2, (int)SidebarWidth, win.Height - (int)HeaderHeight - (int)FooterHeight - 6);
            spriteBatch.Draw(px, sidebar, VanillaWikiTheme.SidebarBg);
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
                    WikiHover.Offer(this,null,"左右拖拽调整正文与 2D 探索树比例");
            }
        }

        Rectangle footer = new(win.X + 2, win.Bottom - (int)FooterHeight - 2, win.Width - 4, (int)FooterHeight);
        spriteBatch.Draw(px, footer, VanillaWikiTheme.HeaderBg * 0.9f);
        spriteBatch.Draw(px, new Rectangle(win.X + 2, footer.Y, win.Width - 4, 1), VanillaWikiTheme.DividerColor);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, statusHint, new Vector2(footer.X + 10, footer.Y + 5), VanillaWikiTheme.TextMuted, 0.72f);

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

    private sealed class WelcomeBannerCard : UIElement, IReflowableElement
    {
        private readonly int totalCount;
        private readonly int offlineCount;
        private readonly Asset<Texture2D>? iconAsset;

        public WelcomeBannerCard(int totalCount, int offlineCount)
        {
            this.totalCount = totalCount;
            this.offlineCount = offlineCount;
            if (ModContent.HasAsset("TerrariaInGameWiki/icon"))
                iconAsset = ModContent.Request<Texture2D>("TerrariaInGameWiki/icon", AssetRequestMode.ImmediateLoad);
        }

        private string[] titleLines = [];
        private string[] statLines = [];
        private string[] hintLines = [];

        public float Reflow(float availableWidth)
        {
            float textW = Math.Max(140f, availableWidth - (iconAsset is { IsLoaded: true } ? 108f : 30f));
            titleLines = AdventureLayout.Wrap("欢迎使用 泰拉瑞亚游戏内百科", textW, 0.96f).ToArray();
            statLines = AdventureLayout.Wrap($"离线原版中文攻略 {offlineCount} 篇 · 实时游戏与模组数据 {totalCount} 项 · 支持第三方 Mod 联网兜底", textW, 0.74f).ToArray();
            hintLines = AdventureLayout.Wrap("左侧输入中文、英文或拼音首字母（如 tlr）即刻查询，或选择下方快捷入口开始。", textW, 0.70f).ToArray();
            float h = Math.Max(94f, 16f + titleLines.Length * 24f + statLines.Length * 18f + hintLines.Length * 17f + 12f);
            Width.Set(availableWidth, 0f);
            Height.Set(h, 0f);
            return h;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardBg, VanillaWikiTheme.AccentGold * 0.85f, VanillaWikiTheme.WindowInnerBorder);

            int textX = rect.X + 16;
            if (iconAsset is { IsLoaded: true })
            {
                Rectangle ic = new(rect.X + 16, rect.Y + (rect.Height - 64) / 2, 64, 64);
                spriteBatch.Draw(iconAsset.Value, ic, Color.White);
                textX = ic.Right + 14;
            }

            float y = rect.Y + 14;
            foreach (string line in titleLines)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, line, new Vector2(textX, y), VanillaWikiTheme.AccentGold, 0.96f);
                y += 24f;
            }
            foreach (string line in statLines)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, line, new Vector2(textX, y), VanillaWikiTheme.TextSecondary, 0.74f);
                y += 18f;
            }
            y += 2f;
            foreach (string line in hintLines)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, line, new Vector2(textX, y), VanillaWikiTheme.TextMuted, 0.70f);
                y += 17f;
            }
        }
    }

    private sealed class WelcomeShortcutsGrid : UIElement, IReflowableElement
    {
        private readonly List<ShortcutCard> cards = [];

        public WelcomeShortcutsGrid(
            string currentStageHeading,
            int pinnedTodoCount,
            int plannerNodeCount,
            Action onOpenStage,
            Action onOpenClassSetups,
            Action onOpenPlanner,
            Action onOpenTodo)
        {
            cards.Add(new ShortcutCard("★ 当前时期推荐", $"当前存档进度：{currentStageHeading}\n查看本阶段 Boss 目标与配装建议", new Color(255, 231, 69), onOpenStage));
            cards.Add(new ShortcutCard("⚔ 官方职业装备表", "完整收录 9 大阶段 × 5 职业推荐表\n悬停看原版属性，点击直达合成配方", new Color(132, 220, 255), onOpenClassSetups));
            cards.Add(new ShortcutCard("🗺 可视化规划板", $"当前已规划 {plannerNodeCount} 个节点\n左键拖拽平移、滚轮缩放、右键创建连线", new Color(186, 152, 255), onOpenPlanner));
            cards.Add(new ShortcutCard("📌 边角待办任务", $"当前 HUD 追踪中：{pinnedTodoCount} 项\n实时盘点随身背包数量，兼容魔法储存", new Color(122, 232, 158), onOpenTodo));
            foreach (ShortcutCard c in cards)
                Append(c);
        }

        public float Reflow(float availableWidth)
        {
            float gap = 10f;
            float cardW = Math.Max(140f, (availableWidth - gap) * 0.5f);
            float cardH = 74f;
            foreach (ShortcutCard c in cards)
                cardH = Math.Max(cardH, c.MeasureWrappedHeight(cardW));

            for (int i = 0; i < cards.Count; i++)
            {
                int row = i / 2;
                int col = i % 2;
                cards[i].Left.Set(col * (cardW + gap), 0f);
                cards[i].Top.Set(row * (cardH + gap), 0f);
                cards[i].Width.Set(cardW, 0f);
                cards[i].Height.Set(cardH, 0f);
            }
            float total = cardH * 2 + gap;
            Width.Set(availableWidth, 0f);
            Height.Set(total, 0f);
            return total;
        }

        private sealed class ShortcutCard : UIElement
        {
            private readonly string title;
            private readonly string subtitle;
            private readonly Color accent;
            private readonly Action onClick;
            private string[] wrappedLines = [];

            public ShortcutCard(string title, string subtitle, Color accent, Action onClick)
            {
                this.title = title;
                this.subtitle = subtitle;
                this.accent = accent;
                this.onClick = onClick;
            }

            public float MeasureWrappedHeight(float cardWidth)
            {
                float textW = Math.Max(90f, cardWidth - 24f);
                List<string> lines = [];
                foreach (string para in subtitle.Split('\n'))
                    lines.AddRange(AdventureLayout.Wrap(para, textW, 0.70f));
                wrappedLines = lines.ToArray();
                return Math.Max(74f, 36f + wrappedLines.Length * 17f + 8f);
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
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, IsMouseHovering ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardAltBg, IsMouseHovering ? accent : VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);
                spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X + 2, rect.Y + 2, 4, Math.Max(1, rect.Height - 4)), accent);
                VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(rect.X + 14, rect.Y + 10), accent, 0.84f);
                for (int i = 0; i < wrappedLines.Length; i++)
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, wrappedLines[i], new Vector2(rect.X + 14, rect.Y + 34 + i * 17), VanillaWikiTheme.TextSecondary, 0.70f);
            }
        }
    }

    private sealed class EntryHeaderCard : UIElement, IReflowableElement
    {
        private readonly WikiEntry entry;
        private readonly InlineFlowElement? summaryFlow;
        private readonly VanillaIconButton todoBtn;
        private readonly VanillaIconButton? recipeTodoBtn;
        private readonly VanillaIconButton? planTreeBtn;
        private readonly bool hasIcon;

        public EntryHeaderCard(WikiEntry entry, Action onAddTodo, Action onTrackRecipe, Action onGenerateTree)
        {
            this.entry = entry;
            hasIcon = entry.PrimaryIcon is not null && entry.PrimaryIcon.Kind != WikiIconKind.None;

            todoBtn = new VanillaIconButton("+待办", "将当前词条加入游玩界面边角待办 HUD", onAddTodo);
            todoBtn.Width.Set(58f, 0f);
            todoBtn.Height.Set(24f, 0f);
            Append(todoBtn);

            bool hasRecipe = entry.RuntimeData?.Item is ItemRuntimeInfo item && item.CraftedFrom.Count > 0;
            if (hasRecipe)
            {
                recipeTodoBtn = new VanillaIconButton("+追踪配方", "将该物品及所需原料一键拆分为待办子任务", onTrackRecipe);
                recipeTodoBtn.Width.Set(78f, 0f);
                recipeTodoBtn.Height.Set(24f, 0f);
                Append(recipeTodoBtn);

                planTreeBtn = new VanillaIconButton("生成规划图", "在规划板自动展开多级合成树并连线", onGenerateTree);
                planTreeBtn.Width.Set(84f, 0f);
                planTreeBtn.Height.Set(24f, 0f);
                Append(planTreeBtn);
            }

            if (!string.IsNullOrWhiteSpace(entry.Summary))
            {
                summaryFlow = new InlineFlowElement([new TextInline(entry.Summary)], _ => { }, 0.82f, VanillaWikiTheme.TextSecondary);
                Append(summaryFlow);
            }
        }

        public float Reflow(float availableWidth)
        {
            float bx = hasIcon ? 74f : 14f;
            float by = 60f;
            todoBtn.Left.Set(bx, 0f); todoBtn.Top.Set(by, 0f); bx += 64f;
            if (recipeTodoBtn is not null)
            {
                recipeTodoBtn.Left.Set(bx, 0f); recipeTodoBtn.Top.Set(by, 0f); bx += 84f;
            }
            if (planTreeBtn is not null)
            {
                planTreeBtn.Left.Set(bx, 0f); planTreeBtn.Top.Set(by, 0f);
            }

            float baseH = 92f;
            if (summaryFlow is not null)
            {
                float sumH = summaryFlow.Reflow(Math.Max(100f, availableWidth - 24f));
                summaryFlow.Left.Set(12f, 0f);
                summaryFlow.Top.Set(baseH + 2f, 0f);
                baseH += sumH + 12f;
            }
            Width.Set(availableWidth, 0f);
            Height.Set(baseH, 0f);
            return baseH;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardBg, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

            if (hasIcon)
            {
                Rectangle iconRect = new(rect.X + 12, rect.Y + 12, 52, 52);
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, entry.PrimaryIcon, iconRect, drawSlotFrame: true, goldenSlot: entry.Kind == WikiEntryKind.Boss);
                if (iconRect.Contains(Main.MouseScreen.ToPoint()))
                    WikiHover.Offer(this,entry.PrimaryIcon, entry.Title);
            }

            float textX = hasIcon ? rect.X + 74 : rect.X + 14;
            Color titleColor = entry.RuntimeData?.Item is ItemRuntimeInfo itemInfo
                ? VanillaWikiTheme.GetItemRarityColor(itemInfo.Rarity)
                : VanillaWikiTheme.AccentGold;

            VanillaWikiTheme.DrawBorderedText(spriteBatch, entry.Title, new Vector2(textX, rect.Y + 10), titleColor, 1.02f);

            string meta = VanillaWikiTheme.GetKindLabel(entry.Kind);
            if (!string.IsNullOrWhiteSpace(entry.EnglishTitle))
                meta = $"{entry.EnglishTitle}  ·  {meta}";
            if (entry.Aliases.Count > 0)
                meta += $"  ·  别名: {string.Join("/", entry.Aliases.Take(3))}";
            VanillaWikiTheme.DrawBorderedText(spriteBatch, meta, new Vector2(textX, rect.Y + 37), VanillaWikiTheme.TextMuted, 0.74f);

            string originText = VanillaWikiTheme.GetOriginLabel(entry.Source.Origin);
            Color originCol = VanillaWikiTheme.GetOriginColor(entry.Source.Origin);
            Vector2 badgeSize = VanillaWikiTheme.MeasureText(originText, 0.70f);
            Rectangle badgeRect = new(rect.Right - (int)badgeSize.X - 24, rect.Y + 10, (int)badgeSize.X + 14, 24);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, badgeRect, VanillaWikiTheme.HeaderBg, originCol * 0.85f);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, originText, badgeRect, originCol, 0.70f);
        }
    }

    private sealed class SearchResultRow : UIElement
    {
        public string EntryId => hit.EntryId;
        public bool Selected { get; set; }

        private readonly SearchHit hit;
        private readonly bool hasOfflineGuide;
        private readonly bool hasIcon;
        private readonly Action onClick;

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
            Color fill = Selected
                ? VanillaWikiTheme.CardSelected
                : (IsMouseHovering ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardAltBg);
            Color border = Selected ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border);

            float textX = rect.X + 10;
            if (hasIcon)
            {
                Rectangle iconRect = new(rect.X + 6, rect.Y + 6, 30, 30);
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, hit.PrimaryIcon, iconRect, drawSlotFrame: true, goldenSlot: hasOfflineGuide);
                textX = rect.X + 42;
                if (iconRect.Contains(Main.MouseScreen.ToPoint()))
                    WikiHover.Offer(this,hit.PrimaryIcon, hit.Title);
            }

            float rightMargin = 22f;
            float maxTextW = Math.Max(40f, rect.Right - textX - rightMargin);
            string title = Truncate(hit.Title, maxTextW, 0.80f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(textX, rect.Y + 5), Selected ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.80f);

            string sub = string.IsNullOrWhiteSpace(hit.EnglishTitle)
                ? VanillaWikiTheme.GetKindLabel(hit.Kind)
                : $"{hit.EnglishTitle} · {VanillaWikiTheme.GetKindLabel(hit.Kind)}";
            if (hasOfflineGuide)
                sub = "★ " + sub;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, Truncate(sub, maxTextW, 0.68f), new Vector2(textX, rect.Y + 23), VanillaWikiTheme.TextMuted, 0.68f);

            // Subtle A-Z Pinyin initial tag on right edge
            if (hit.InitialLetter is >= 'A' and <= 'Z' or '#')
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, hit.InitialLetter.ToString(), new Vector2(rect.Right - 16, rect.Y + 12), VanillaWikiTheme.TextMuted * 0.7f, 0.68f);
            }
        }

        private static string Truncate(string s, float maxW, float scale)
        {
            if (string.IsNullOrEmpty(s) || VanillaWikiTheme.MeasureText(s, scale).X <= maxW)
                return s;
            for (int len = s.Length - 1; len > 1; len--)
            {
                string cand = s[..len] + "…";
                if (VanillaWikiTheme.MeasureText(cand, scale).X <= maxW)
                    return cand;
            }
            return s[..1];
        }
    }

    private sealed class VanillaIconButton : UIElement
    {
        public string Label { get; set; }
        public string Tooltip { get; }
        public bool Enabled { get; set; } = true;
        public bool HighlightGold { get; set; }
        private readonly Action onClick;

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
            Color fill = !Enabled
                ? VanillaWikiTheme.ButtonDisabled
                : (IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
            Color border = HighlightGold ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border);

            Color textColor = !Enabled
                ? VanillaWikiTheme.TextMuted * 0.6f
                : (HighlightGold || IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary);

            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, Label, rect, textColor, 0.74f);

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
            if(Disabled){VanillaWikiTheme.DrawVanillaBox(spriteBatch,rect,VanillaWikiTheme.WindowBg,VanillaWikiTheme.WindowBorder);
                VanillaWikiTheme.DrawCenteredButtonText(spriteBatch,Label,rect,VanillaWikiTheme.TextMuted,0.72f);
                if(IsMouseHovering)WikiHover.Offer(this,null,WikiL10n.T("距离下次可用：","Available in ")+AiVisitLimit.Countdown(FullAiWait));return;}
            Color fill = Selected
                ? VanillaWikiTheme.CardSelected
                : Color.Lerp(VanillaWikiTheme.ButtonBg, VanillaWikiTheme.ButtonHover, hoverLerp);
            Color border = Selected
                ? VanillaWikiTheme.AccentGold
                : Color.Lerp(VanillaWikiTheme.WindowBorder, VanillaWikiTheme.LinkColor * 0.75f, hoverLerp);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border, Selected ? VanillaWikiTheme.WindowInnerBorder : null);
            if (Selected && Tag is MainTab)
                VanillaWikiTheme.DrawActiveUnderline(spriteBatch, rect, VanillaWikiTheme.AccentGold, 2);

            Color textCol = Selected
                ? VanillaWikiTheme.AccentGold
                : Color.Lerp(VanillaWikiTheme.TextPrimary, VanillaWikiTheme.AccentGold, hoverLerp * 0.35f);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, Label, rect, textCol, 0.74f);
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
            VanillaWikiTheme.DrawBorderedText(spriteBatch, "目录：", new Vector2(rect.X + 10, rect.Y + 11), VanillaWikiTheme.AccentGold, 0.76f);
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
                OnlineFetchState.Loading => "当前已展示完整实时游戏数据，正在后台从官方 wiki.gg 联网加载中文/英文攻略正文（支持模糊搜索兜底，不阻塞游戏）...",
                OnlineFetchState.Disabled => string.IsNullOrWhiteSpace(detailMessage)
                    ? "当前已展示实时游戏数据。你在模组配置中关闭了联网兜底（EnableOnlineFallback），可在配置中开启以联网拉取正文。"
                    : detailMessage,
                OnlineFetchState.Unavailable => string.IsNullOrWhiteSpace(detailMessage)
                    ? "当前已展示完整实时游戏数据。未能从官方 wiki.gg 获取到对应正文（可能尚未收录该 Mod 站点、页面名不匹配或网络超时）。"
                    : detailMessage,
                _ => "当前已展示来自 tModLoader 内存的实时属性、合成、微光与掉落数据。"
            };

            messageFlow = new InlineFlowElement([new TextInline(text)], _ => { }, 0.78f, VanillaWikiTheme.TextSecondary);
            Append(messageFlow);

            if (state is OnlineFetchState.Unavailable or OnlineFetchState.Idle)
            {
                retryButton = new VanillaIconButton("联网重试", "重新尝试从官方 wiki.gg 拉取正文", onRetry);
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
                OnlineFetchState.Loading => "联网补充中（wiki.gg）...",
                OnlineFetchState.Disabled => "实时游戏数据词条（联网兜底已关闭）",
                OnlineFetchState.Unavailable => "实时游戏数据词条（暂未拉取到联网正文）",
                _ => "实时游戏数据词条"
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
            string rev = string.IsNullOrWhiteSpace(source.Version) ? "" : $" · 修订 {source.Version}";
            infoText = $"数据来源：{VanillaWikiTheme.GetOriginLabel(source.Origin)}{rev} · CC BY-NC-SA 4.0";

            copyBtn = new VanillaIconButton("复制链接", url, () => onCopyUrl(url));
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
