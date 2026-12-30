using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiMainUIState
{
    private const int WindowBarHeight = 34;
    private sealed record Reading(float Scroll, CollapsibleSectionCard.ReadingState[] Sections);
    private sealed class BrowserWindow
    {
        internal WikiHistoryManager.Navigation History = new([null], 0);
        internal ExplorationTrailSidebar.BoardView? Board;
        internal WikiEntry? Entry;
        internal string? Guide, Source;
        internal string Query = "";
        internal FilterMode Filter;
        internal int Page;
        internal float SearchOffset;
        internal bool Original, Expanded;
        internal readonly Dictionary<string,Reading> Places = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly List<BrowserWindow> windows = [new()];
    private BrowserWindow ActiveWindow => windows[windowIndex];
    private int windowIndex, navigationGeneration;
    private readonly UIElement windowBar = new();
    private WindowPrompt? windowPrompt;
    private string? pendingTrailFit;
    internal bool HasWindowPrompt => windowPrompt != null;
    private BrowserWindow? compareWith;
    private readonly SmoothScrollList comparison = new() { ManualSortMethod = static _ => { }, ListPadding = 8f };
    private readonly UIScrollbar comparisonScroll = new();
    private float comparisonWidth;
    // The opt-out is global. Reading the hint only dismisses it for this world visit.
    private enum ComparisonHelp { Hidden, Button, Tip }
    private long compareHintUntil;
    private ComparisonHelp displayedHelp;
    private ComparisonHelp ComparisonHelpNow =>
        !ModContent.GetInstance<WikiClientConfig>().ShowComparisonHint ? ComparisonHelp.Hidden :
        compareHintUntil == 0 ? ComparisonHelp.Button :
        Environment.TickCount64 < compareHintUntil ? ComparisonHelp.Tip : ComparisonHelp.Hidden;

    private sealed class ComparisonTip(string text) : UIElement
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var area = GetDimensions().ToRectangle();
            float scale = Math.Min(.78f, (area.Width-6) / Math.Max(1f, VanillaWikiTheme.MeasureText(text,1).X));
            WikiChrome.Label(sb,text,area,WikiChrome.Gold,scale);
        }
    }

    private void RememberReading()
    {
        if (currentEntry == null || editorId != null || sheet != Sheet.None || guideMod != null) return;
        var places = ActiveWindow.Places;
        places[currentEntry.Id] = new(detailScrollbar.ViewPosition,
            detailList.OfType<CollapsibleSectionCard>().Select(c=>c.CaptureReading()).ToArray());
        if (places.Count > 32) places.Remove(places.Keys.First());
    }

    private void ResumeReading()
    {
        if (currentEntry == null || !ActiveWindow.Places.TryGetValue(currentEntry.Id, out var saved)) return;
        var cards = detailList.OfType<CollapsibleSectionCard>().ToArray();
        for (int i = 0; i < cards.Length && i < saved.Sections.Length; ++i)
            cards[i].RestoreReading(saved.Sections[i]);
        ReflowDetailList();
        detailScrollbar.ViewPosition = saved.Scroll;
        detailList.SyncToScrollbar();
        detailList.Recalculate();
    }

    private void RememberWindow()
    {
        if (facade == null) return;
        RememberReading();
        var window = ActiveWindow;
        window.History = facade.Pages.CaptureNavigation();
        window.Board = trailSidebar.CaptureBoard();
        window.Entry = currentEntry;
        window.Guide = guideMod;
        window.Query = pickerQuery ?? searchInput.Text;
        window.Filter = filterMode;
        window.Source = selectedSourceMod;
        window.Page = searchPage;
        window.SearchOffset = searchScrollbar.ViewPosition;
        window.Original = preferOriginalTranslation;
        window.Expanded = expandedArticle != null;
    }

    private void RestoreSearchPage(int page, float offset)
    {
        RefreshSearchResults();
        int last = Math.Max(0, (results.Count - 1) / SearchPageSize);
        if (Math.Min(page,last) > 0) { searchPage = Math.Min(page,last); RenderSearchPage(); }
        searchScrollbar.ViewPosition = offset;
        searchList.SyncToScrollbar();
    }

    private void RestoreWindow(int index)
    {
        if (facade == null) return;
        WikiTextField.Active?.Blur();
        BlurSearch();
        LeaveGuide();
        CancelPendingEnrich();
        WikiHover.Clear();
        navigationGeneration++;
        ModContent.GetInstance<WikiUISystem>().ChangedBrowserWindow();
        windowIndex = index;
        var window = ActiveWindow;
        nextNavigationIsLink = false;
        facade.Pages.RestoreNavigation(window.History);
        currentEntry = window.Entry;
        if (currentEntry != null && facade.Repository.GetById(currentEntry.Id) is { } live)
            currentEntry = currentEntry.Source.Origin == WikiOrigin.OnlineCache
                ? live with { Summary=currentEntry.Summary, Sections=currentEntry.Sections, Source=currentEntry.Source }
                : live;
        preferOriginalTranslation = window.Original;
        expandedArticle = window.Expanded ? currentEntry : null;
        onlineDetailMessage = null;
        onlineFetchState = currentEntry?.Sections.Count > 0 ? OnlineFetchState.Loaded : OnlineFetchState.Idle;
        if (window.Board is { } board)
        {
            trailSidebar.RestoreBoard(board);
            window.Board = null;
        }
        else
        {
            trailSidebar.ClearTrail();
            if (currentEntry != null) trailSidebar.RecordVisit(currentEntry, false);
        }
        trailSidebar.ResetInteraction();
        pickerQuery = pickerSource = null;
        searchInput.Placeholder = SearchLabel;
        searchInput.SetText(window.Query, false);
        filterMode = window.Filter;
        selectedSourceMod = window.Source;
        UpdateFilterChipHighlights();
        RestoreSearchPage(window.Page,window.SearchOffset);
        BuildComparison();
        ApplyWindowGeometry(false);
        detailList.Clear();
        if (window.Guide != null) ShowModHome(window.Guide);
        else
        {
            RebuildDetailView();
            statusHint = currentEntry == null ? StartHint() : EntryHint(currentEntry);
            if (currentEntry is { Sections.Count: 0 }) TriggerOnlineEnrich(currentEntry, false);
            ResumeReading();
        }
        UpdateNavButtons();
        UpdateSearchSelectionHighlight();
        LayoutWindowBar();
        detailList.SyncToScrollbar();
    }

    private bool CanChangeWindow()
    {
        if (facade == null || windowPrompt != null) return false;
        if (editorId == null && sheet == Sheet.None && confirmation == null && incoming == null &&
            !removingPack && !trailSidebar.HasPendingGhost) return true;
        statusHint = WikiUi.T("先完成当前操作，或按 Esc 返回词条。","Finish the current action or press Esc to return to the entry.");
        return false;
    }

    private void NewWindow()
    {
        if (!CanChangeWindow()) return;
        RememberWindow();
        // Open a preview in a separate window without adding it to the source page's history.
        var entry = trailSidebar.PreviewEntry ?? currentEntry;
        var next = new BrowserWindow { Entry = entry, History = new([entry?.Id], 0),
            Query = ActiveWindow.Query, Filter = filterMode, Source = selectedSourceMod,
            Page = searchPage, SearchOffset = searchScrollbar.ViewPosition };
        windows.Insert(windowIndex+1,next);
        if (compareWith != null && currentEntry != null) compareWith = ActiveWindow;
        RestoreWindow(windowIndex+1);
    }

    private void SelectWindow(BrowserWindow next)
    {
        int index = windows.IndexOf(next);
        if (index < 0 || index == windowIndex || !CanChangeWindow()) return;
        RememberWindow();
        if (compareWith == next) compareWith = currentEntry == null ? null : ActiveWindow;
        RestoreWindow(index);
    }

    internal Action<WikiMainUIState> PreserveWindows()
    {
        RememberWindow();
        var snapshot = windows.ToArray();
        int active = windowIndex;
        var comparing = compareWith;
        long hintUntil = compareHintUntil;
        return state =>
        {
            state.windows.Clear();
            state.windows.AddRange(snapshot);
            state.compareWith = comparing;
            state.compareHintUntil = hintUntil;
            state.RestoreWindow(active);
        };
    }

    internal void ResetWindows()
    {
        DismissWindowPrompt();
        pendingTrailFit=null;
        windows.Clear();
        windows.Add(new());
        windowIndex = 0;
        compareWith = null;
        compareHintUntil = 0;
        comparison.Remove();
        comparisonScroll.Remove();
        comparison.Clear();
        comparisonWidth = 0;
        navigationGeneration++;
        trailSidebar?.ClearTrail();
        currentEntry = null;
        LeaveGuide();
        facade?.Pages.RestoreNavigation(new([null],0));
        detailList?.Clear();
        currentSectionCards.Clear();
        displayedForCompanion = null;
        LayoutWindowBar();
    }

    private void LayoutWindowBar()
    {
        if (windowBar.Parent == null) return;
        int width = (int)(panelWidth - SidebarWidth - 20);
        windowBar.Width.Set(width,0);
        windowBar.RemoveAllChildren();
        VanillaIconButton Add(int x, int w, string text, string tip, Action action, bool gold = false)
        {
            var button = new VanillaIconButton(text,tip,action){ HighlightGold = gold };
            return AdventureLayout.Place(windowBar,button,x,0,w,26);
        }

        int right = width;
        displayedHelp = ComparisonHelpNow;
        if (displayedHelp == ComparisonHelp.Button)
        {
            Add(right -= 88, 88, WikiUi.T("并排对比","Compare"),
                WikiUi.T("查看并排对比快捷键","Show the comparison shortcut"), () =>
                {
                    compareHintUntil = Environment.TickCount64 + 5000;
                    LayoutWindowBar();
                });
            right -= 4;
        }
        else if (displayedHelp == ComparisonHelp.Tip)
        {
            string text = WikiUi.T("Shift + 左键点另一个标签，并排对比","Shift-click another tab to compare");
            int slot = Math.Clamp(width - 365, 140, 288);
            AdventureLayout.Place(windowBar,new ComparisonTip(text),right -= slot,0,slot,26);
            right -= 4;
        }
        Add(right -= 90, 90, WikiUi.T("+ 新窗口","+ New"),
            WikiUi.T("在独立窗口打开速览或当前词条","Open the preview or current entry in its own window"), NewWindow);
        right -= 8;

        int capacity = Math.Max(1,right / 132);
        bool paging = windows.Count > capacity;
        int left = 0;
        if (paging)
        {
            Add(0,24,"←",WikiUi.T("上一个窗口","Previous window"),
                ()=>SelectWindow(windows[Math.Max(0,windowIndex-1)])).Enabled = windowIndex > 0;
            Add(right - 24,24,"→",WikiUi.T("下一个窗口","Next window"),
                ()=>SelectWindow(windows[Math.Min(windows.Count-1,windowIndex+1)])).Enabled = windowIndex < windows.Count-1;
            left += 28;
            right -= 28;
            capacity = Math.Max(1,(right-left)/112);
        }
        int count = Math.Min(windows.Count,capacity);
        int first = Math.Clamp(windowIndex-count/2,0,windows.Count-count);
        int size = Math.Min(204,(right-left)/count);
        for (int i=first;i<first+count;i++)
        {
            var tab = windows[i];
            bool active = tab == ActiveWindow;
            string name = (active ? currentEntry?.Title ?? guideMod : tab.Entry?.Title ?? tab.Guide) ?? WikiUi.T("首页","Home");
            bool paired = compareWith == tab;
            string label = $"{i+1}  "+(paired ? WikiUi.T("对照 · ","Side · ") : "")+name;
            bool canCompare=!active && tab.Entry!=null;
            string hint=paired ? WikiUi.T("右键关闭 · Shift + 左键取消并排","Right-click to close · Shift-click to stop comparing")
                : canCompare ? WikiUi.T("右键关闭 · Shift + 左键并排对比","Right-click to close · Shift-click to compare")
                : WikiUi.T("右键关闭窗口","Right-click to close");
            var button = Add(left,size-4,SourcePresentation.Fit(label,size-20,.76f),label+"  ·  "+hint,()=>
            {
                if (canCompare && (Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift)))
                    ToggleCompare(compareWith==tab ? null : tab);
                else SelectWindow(tab);
            },active);
            button.OnRightClick += (_,_)=>RequestCloseWindow(tab);
            left += size;
        }
        windowBar.Recalculate();
    }

    private void ToggleCompare(BrowserWindow? target)
    {
        if (!CanChangeWindow()) return;
        compareWith = target;
        BuildComparison();
        ApplyWindowGeometry(false);
        if (target != null && comparisonWidth <= 0)
        {
            statusHint = WikiUi.T("请拉宽百科或切换全屏，两个窗口将自动并排。","Widen the wiki or maximize it to see both entries.");
        }
    }

    // The comparison column is a local browser. Only tabs can replace the main window.
    private readonly Stack<WikiEntry> comparisonPath=[];
    private void BuildComparison()
    {
        comparisonPath.Clear();
        if(compareWith?.Entry is {} seed)comparisonPath.Push(seed);
        RenderComparison();
    }

    private void RenderComparison()
    {
        comparison.Clear();
        if (!comparisonPath.TryPeek(out var source))return;
        var entry=TrailPreview.DisplayEntry(source,facade);
        void Jump(WikiLinkTarget target)
        {
            if(facade?.Repository.ResolveLink(target) is not {} next || next.Id==source.Id)return;
            comparisonPath.Push(next);
            RenderComparison();
        }
        void Back()
        {
            if(comparisonPath.Count>1)comparisonPath.Pop();
            RenderComparison();
        }
        if(comparisonPath.Count>1)
            comparison.Add(new GuideRow(1,(WikiUi.T("← 返回对照词条","← Back in comparison"),Back)));
        List<WikiInline> title = [];
        if (entry.PrimaryIcon != null) title.Add(new IconInline(entry.PrimaryIcon));
        title.Add(new TextInline("  "+entry.Title, Bold:true, HexColor:"#FFE398"));
        comparison.Add(new InlineFlowElement(title,Jump,.96f));
        if (!string.IsNullOrWhiteSpace(entry.Summary))
            comparison.Add(new InlineFlowElement([new TextInline(entry.Summary)],Jump,.78f));
        foreach (var card in RuntimeDataCardBuilder.BuildCards(entry,Jump,ReflowComparison,Jump,SlotContext.Comparison))
            comparison.Add(card);
        foreach (var section in entry.Sections)
            comparison.Add(RichTextFlowRenderer.CreateSectionCard(section,Jump,ReflowComparison));
        comparisonScroll.ViewPosition = 0;
        comparison.SyncToScrollbar();
        ReflowComparison();
    }

    private void ReflowComparison()
    {
        if (comparisonWidth <= 0) return;
        foreach (UIElement element in comparison)
            if (element is IReflowableElement row) row.Reflow(comparisonWidth-38);
        comparison.Recalculate();
    }

    private void LayoutComparison(float width, float height)
    {
        comparisonWidth = compareWith?.Entry != null && width >= 654 ? MathF.Floor(width*.49f) : 0;
        if (comparisonWidth <= 0)
        {
            comparison.Remove();
            comparisonScroll.Remove();
            return;
        }
        if (comparison.Parent == null)
        {
            wikiContainer.Append(comparison);
            wikiContainer.Append(comparisonScroll);
        }
        comparison.Left.Set(SidebarWidth + 44 + width - comparisonWidth,0);
        comparison.Top.Set(WindowBarHeight+8,0);
        comparison.Width.Set(comparisonWidth-34,0);
        comparison.Height.Set(height,0);
        comparisonScroll.Top.Set(WindowBarHeight+10,0);
        comparisonScroll.Left.Set(SidebarWidth + 34 + width,0);
        comparisonScroll.Width.Set(20,0);
        comparisonScroll.Height.Set(height-4,0);
        ReflowComparison();
    }

    private void RemoveWindow(BrowserWindow target)
    {
        int index=windows.IndexOf(target);
        if(index<0)return;
        bool active=target==ActiveWindow;
        windows.RemoveAt(index);
        if(active)
        {
            if(windows.Count==0)windows.Add(new());
            int next=Math.Min(index,windows.Count-1);
            if(compareWith==windows[next] || windows.Count<2)compareWith=null;
            RestoreWindow(next);
            return;
        }
        // Closing a background tab must not consume the live tab's snapshot,
        // scroll position, history or temporary board.
        if(index<windowIndex)windowIndex--;
        if(compareWith==target)
        {
            compareWith=null;
            BuildComparison();
            ApplyWindowGeometry(false);
        }
        LayoutWindowBar();
    }

    private void RequestCloseWindow(BrowserWindow target)
    {
        int index=windows.IndexOf(target);
        if (index<0 || !CanChangeWindow()) return;
        BlurSearch();
        WikiTextField.Active?.Blur();
        WikiHover.Clear();
        bool active=target==ActiveWindow;
        if(active)trailSidebar.ResetInteraction();
        var data = active ? trailSidebar.BuildExportSubgraph() : trailSidebar.ExportSnapshot(target.Board);
        if(data.Nodes.Count==0){RemoveWindow(target);return;}
        WindowPrompt? prompt=null;
        void Close(bool save)
        {
            if (prompt==null || windowPrompt!=prompt || !windows.Contains(target) || facade==null) return;
            PlannerBoard? saved = null;
            if (save)
            {
                try
                {
                    saved = data.SaveTo(facade.Planner);
                }
                catch (Exception)
                {
                    windowPrompt.Failed = true;
                    return;
                }
            }
            DismissWindowPrompt();
            RemoveWindow(target);
            if (saved != null)
            {
                pendingTrailFit=saved.Id;
                statusHint = WikiUi.Format("已保存到规划板「{0}」","Saved board: {0}",saved.Name);
            }
        }

        string name=(active ? currentEntry?.Title ?? guideMod : target.Entry?.Title ?? target.Guide) ?? WikiUi.T("首页","Home");
        windowPrompt = prompt = new WindowPrompt(index+1,name,data.Nodes.Count,DismissWindowPrompt,Close);
        Append(windowPrompt);
        windowPrompt.Recalculate();
    }

    private void DismissWindowPrompt()
    {
        if (windowPrompt == null) return;
        windowPrompt.Remove();
        windowPrompt = null;
        prevMouseLeft = Main.mouseLeft;
    }

    private sealed class WindowPrompt : UIElement
    {
        private readonly string title;
        private readonly UIElement card = new();
        internal bool Failed;
        internal WindowPrompt(int index,string name,int nodes,Action cancel,Action<bool> close)
        {
            Width.Set(0,1);
            Height.Set(0,1);
            title = WikiUi.Format("关闭窗口 {0}「{1}」？  ·  临时板有 {2} 个节点","Close tab {0} “{1}”?  ·  {2} nodes",
                index,SourcePresentation.Fit(name,182,.9f),nodes);
            card.Width.Set(552,0);
            card.Height.Set(156,0);
            card.HAlign = card.VAlign = .5f;
            Append(card);
            AdventureLayout.Place(card,new AdventureButton(WikiUi.T("取消","Cancel"),cancel){Selected=true},18,108,118,31);
            AdventureLayout.Place(card,new AdventureButton(WikiUi.T("保存为规划板并关闭","Save as board and close"),()=>close(true)),144,108,246,31);
            AdventureLayout.Place(card,new AdventureButton(WikiUi.T("直接删除","Discard"),()=>close(false)),398,108,136,31);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            var r = card.GetDimensions().ToRectangle();
            sb.Draw(TextureAssets.MagicPixel.Value,GetDimensions().ToRectangle(),Color.Black*.55f);
            VanillaWikiTheme.DrawVanillaBox(sb,r,VanillaWikiTheme.HeaderBg,WikiChrome.Steel,opacity:1f);
            void Line(string text,int y,Color color,float scale) =>
                VanillaWikiTheme.DrawBorderedText(sb,text,new Vector2(r.X+18,r.Y+y),color,scale);
            Line(title,14,WikiChrome.Gold,.90f);
            Line(WikiUi.T("删除后，未保存的临时规划板将无法恢复。是否继续？",
                "Unsaved work on this board will be lost. Continue?"),49,VanillaWikiTheme.TextPrimary,.80f);
            Line(Failed ? WikiUi.T("保存失败，窗口已保留。请重试。","Could not save. The window is still open.")
                : WikiUi.T("其他窗口和已保存的规划板不会受到影响。","Other windows and saved boards will be kept."),
                75,Failed ? Color.Salmon : VanillaWikiTheme.TextSecondary,.74f);
        }
    }
}
