using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

/// <summary>
/// Draggable minimal Spotlight quick search + integrated lightweight Todo panel (toggled via L).
/// Keeps normal gameplay HUD 100% uncluttered: tap L to glance at tasks or search any item/boss, tap L or Esc to vanish.
/// </summary>
internal sealed class QuickSearchUIState : UIState
{
    private WikiFacade? facade;
    private WikiEntry? activeEntry;
    private PlayerSearchResults results = PlayerSearchResults.Empty;
    private const int VisibleHits = 8;
    private int firstHit;
    private Point lastSearchMouse;
    private int selectedIndex;
    private int todoScrollOffset;
    private CancellationTokenSource? enrichCts;
    private readonly ConcurrentQueue<(CancellationToken Token,string EntryId, OnlineLookupResult Result)> pendingEnrich = new();
    private string? onlineNote;
    private bool parallelText;
    private string lookupState="Idle";
    private long lookupStarted;

    private UIElement rootBox = null!;
    private VanillaSearchInput searchInput = null!;
    private SmoothScrollList detailList = null!;
    private UIScrollbar detailScrollbar = null!;
    private QuickButton backToSearchBtn = null!;
    private QuickButton openFullBtn = null!;
    private QuickButton manageTodoBtn = null!;
    private QuickButton closeBtn = null!;

    // Dragging & remembered position
    private readonly Stack<(WikiEntry? Entry,bool Chat,float Scroll)> back=[];
    internal Rectangle Bounds=>rootBox.GetDimensions().ToRectangle();
    public void OpenPreview(WikiEntry entry)
    {
        back.Clear();RestorePosition();ShowEntryMode(entry);
    }
    internal bool BackFromEntry()
    {
        if(activeEntry==null || !back.TryPop(out var prior))return false;
        if(prior.Entry!=null){ShowEntryMode(prior.Entry);detailScrollbar.ViewPosition=prior.Scroll;}
        else if(prior.Chat)OpenAi();else ShowSearchMode();
        return true;
    }
    private bool draggingWindow;
    private Vector2 dragOffset;
    private bool hasCustomPos;
    private Vector2 customPos;
    private bool prevLeftDown;

    private bool prevUpDown;
    private bool prevDownDown;
    private readonly List<(Rectangle Rect, Action OnClick, WikiIconRef? HoverIcon, string? HoverTip)> interactiveZones = [];

    private AdventureChatView chat=null!;
    private QuickButton toggleAi=null!;
    internal string? PreviewId=>activeEntry?.Id;
    internal bool ShowsAi {get;private set;}
    private bool hasPortableChat;
    private void EndPortableChat()
    {
        if(hasPortableChat)chat.ResetPortable();
        hasPortableChat=false;
    }
    public void OpenAi()
    {
        back.Clear();
        if(!AdventureChat.Settings.AiEnabled)return;
        // Inspecting a link and returning is still the same temporary session.
        if(!hasPortableChat){chat.ResetPortable();hasPortableChat=true;}
        searchInput.Blur();CancelEnrich();activeEntry=null;ShowsAi=true;interactiveZones.Clear();
        rootBox.RemoveAllChildren();rootBox.Append(chat);rootBox.Append(toggleAi);rootBox.Append(closeBtn);ApplyGeometry();
    }
    private void SyncAiButton()
    {
        if(AdventureChat.Settings.AiEnabled && toggleAi.Parent==null){rootBox.Append(toggleAi);toggleAi.Recalculate();}
        else if(!AdventureChat.Settings.AiEnabled && toggleAi.Parent!=null)toggleAi.Remove();
    }
    private const float HeaderHeight = 32f;

    public bool IsSearchFocused => chat?.Focused==true || activeEntry is null && searchInput?.Focused == true;

    public event Action? OnCloseRequested;
    public event Action<WikiLinkTarget>? OnOpenInFullWindow;
    public event Action? OnOpenTodoTab;

    public override void OnInitialize()
    {
        rootBox = new UIElement();
        Append(rootBox);

        searchInput = new VanillaSearchInput
        {
            HintWhileFocused = true,
            ShowSearchIcon = true,
            Placeholder = WikiUi.T("名称 / 拼音 / @模组 / #描述 · 留空查看待办", "Name / @mod / #effect · clear for tasks")
        };
        searchInput.Left.Set(12f, 0f);
        searchInput.Top.Set(HeaderHeight + 8f, 0f);
        searchInput.Height.Set(34f, 0f);
        searchInput.OnTextChanged += _ => RefreshHits();
        searchInput.OnSubmitted += _ => ActivateSelectedHit();
        searchInput.OnPageRequested += direction => ScrollHits(direction * VisibleHits);

        backToSearchBtn = new QuickButton(WikiUi.T("← 返回", "← Back"), () =>
        {
            if(!BackFromEntry())OnCloseRequested?.Invoke();
            SoundEngine.PlaySound(SoundID.MenuTick);
        });
        backToSearchBtn.Left.Set(8f, 0f);
        backToSearchBtn.Top.Set(4f, 0f);
        backToSearchBtn.Width.Set(66f, 0f);
        backToSearchBtn.Height.Set(24f, 0f);

        manageTodoBtn = new QuickButton(WikiUi.T("管理待办", "Todos"), () =>
        {
            SoundEngine.PlaySound(SoundID.MenuTick);
            OnOpenTodoTab?.Invoke();
        });
        manageTodoBtn.Top.Set(4f, 0f);
        manageTodoBtn.Width.Set(72f, 0f);
        manageTodoBtn.Height.Set(24f, 0f);

        openFullBtn = new QuickButton(WikiUi.T("↗ 百科", "↗ Full Wiki"), () =>
        {
            if (activeEntry is not null)
                OnOpenInFullWindow?.Invoke(new WikiLinkTarget(EntryId: activeEntry.Id));
        });
        openFullBtn.Top.Set(4f, 0f);
        openFullBtn.Width.Set(84f, 0f);
        openFullBtn.Height.Set(24f, 0f);

        closeBtn = new QuickButton("×", () => OnCloseRequested?.Invoke());
        closeBtn.Top.Set(4f, 0f);
        closeBtn.Width.Set(24f, 0f);
        closeBtn.Height.Set(24f, 0f);

        detailList = new SmoothScrollList();
        detailList.Left.Set(12f, 0f);
        detailList.Top.Set(HeaderHeight + 10f, 0f);
        detailList.ListPadding = 8f;

        detailScrollbar = new UIScrollbar();
        detailScrollbar.Top.Set(HeaderHeight + 12f, 0f);
        detailScrollbar.Width.Set(18f, 0f);
        detailList.SetScrollbar(detailScrollbar);

        chat=new AdventureChatView(AiChatMode.MinimalL,NavigateWithinMinimal,()=>{},()=>"");
        toggleAi=new QuickButton(WikiUi.T("速查 / 快速 AI", "Search / AI"),()=>{if(ShowsAi)ShowSearchMode();else OpenAi();});
        toggleAi.Top.Set(4,0);toggleAi.Width.Set(88,0);toggleAi.Height.Set(24,0);
        ShowSearchMode();
    }

    public void BindFacade(WikiFacade wikiFacade)
    {
        facade = wikiFacade;
        RefreshHits();
    }

    public void OnOpened()
    {
        back.Clear();RestorePosition();
        todoScrollOffset = 0;
        // Leave the hotkey available until the player clicks the input.
        ShowSearchMode();
        searchInput.SetText("", notify: false);
        RefreshHits();
    }
    private void RestorePosition()
    {
        WindowLayoutState saved = WindowLayoutStore.Load();
        if (saved.HasQuickPos)
        {
            hasCustomPos = true;
            customPos = new Vector2(saved.QuickX, saved.QuickY);
        }

    }

    public void OnClosed()
    {
        CancelEnrich();
        EndPortableChat();ShowsAi=false;back.Clear();
        searchInput?.Blur();chat?.Blur();
        draggingWindow = false;
        activeEntry = null;
    }

    private void SaveQuickPosition()
    {
        if (!hasCustomPos)
            return;
        WindowLayoutState cur = WindowLayoutStore.Load();
        WindowLayoutStore.Save(cur with
        {
            HasQuickPos = true,
            QuickX = customPos.X,
            QuickY = customPos.Y
        });
    }

    private void CancelEnrich()
    {
        if (enrichCts is not null)
        {
            try { enrichCts.Cancel(); } catch { }
            enrichCts.Dispose();
            enrichCts = null;
        }
        while (pendingEnrich.TryDequeue(out _)) { }
    }

    private void ShowSearchMode()
    {
        ShowsAi=false;chat.Blur();interactiveZones.Clear();
        CancelEnrich();
        activeEntry = null;
        onlineNote = null;
        rootBox.RemoveAllChildren();
        rootBox.Append(searchInput);
        rootBox.Append(manageTodoBtn);SyncAiButton();
        rootBox.Append(closeBtn);
        ApplyGeometry();
        searchInput.Blur();
    }

    private void ShowEntryMode(WikiEntry entry)
    {
        CancelEnrich();
        ShowsAi=false;chat.Blur();interactiveZones.Clear();activeEntry = entry;
        expandedArticle=null;
        parallelText=false;lookupState="Idle";
        preferOriginalTranslation = false;
        onlineNote = null;
        searchInput.Blur();
        rootBox.RemoveAllChildren();
        rootBox.Append(backToSearchBtn);
        rootBox.Append(openFullBtn);SyncAiButton();
        rootBox.Append(closeBtn);
        rootBox.Append(detailList);
        rootBox.Append(detailScrollbar);
        ApplyGeometry();
        RebuildSingleDetail(entry);

        if (!WikiUISystem.ApplyingAgentPage && entry.Sections.Count==0)Lookup(entry,false);
    }

    private void Lookup(WikiEntry entry,bool refresh)
    {
        if (facade is not null && ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback)
        {
            CancelEnrich();
            var place=refresh?ArticleReading.Capture(detailList,detailScrollbar):null;
            lookupState="Loading";lookupStarted=Environment.TickCount64;
            onlineNote = WikiUi.T("正在后台联网拉取 wiki.gg 正文...","Checking wiki.gg...");
            RebuildSingleDetail(entry);
            place?.Restore(detailList,detailScrollbar,ReflowDetail);
            var cts = new CancellationTokenSource();
            enrichCts = cts;
            CancellationToken token = cts.Token;
            WikiFacade captured = facade;
            _ = Task.Run(async () =>
            {
                try
                {
                    OnlineLookupResult res = await (refresh ? captured.RefreshArticleAsync(entry,token) : captured.TryEnrichOnlineDetailedAsync(entry, token)).ConfigureAwait(false);
                    if (!token.IsCancellationRequested)
                        pendingEnrich.Enqueue((token,entry.Id,res));
                }
                catch (OperationCanceledException) { }
                catch { pendingEnrich.Enqueue((token,entry.Id,new(OnlineLookupStatus.NetworkOrRateLimited,entry,WikiUi.T("请求失败","Lookup failed")))); }
            }, token);
        }
    }

    private void NavigateWithinMinimal(WikiLinkTarget target)
    {
        if (facade is null)
            return;
        if(WikiInteraction.Keyword(false,WikiUISystem.ShiftDown)==KeywordAction.Encyclopedia){OnOpenInFullWindow?.Invoke(target);return;}
        WikiEntry? next = facade.Repository.ResolveLink(target);
        if (next is not null && next.Id!=activeEntry?.Id)
        {back.Push((activeEntry,ShowsAi,detailScrollbar.ViewPosition));ShowEntryMode(next);}
    }

    private bool IsShowingTodos => !ShowsAi && activeEntry is null && string.IsNullOrWhiteSpace(searchInput?.Text);

    private IReadOnlyList<TodoTask> GetDisplayTodos()
    {
        if (facade is null)
            return [];
        return facade.Todos.GetTasks().OrderByDescending(t=>t.PinnedToHud).ToArray();
    }

    private readonly TileGroups tileGroups=new();
    private void RefreshHits()
    {
        if (facade is null)
            return;
        string q = searchInput.Text.Trim();
        results = tileGroups.Reset(q.Length == 0 ? PlayerSearchResults.Empty : facade.SearchIndex.BrowseForPlayer(q, WikiBrowseCategory.All));
        interactiveZones.Clear();
        lastSearchMouse = Main.MouseScreen.ToPoint();
        firstHit = selectedIndex = 0;
        ApplyGeometry();
    }

    private void ActivateSelectedHit()
    {
        if (facade == null || results.Count == 0 || ShowsAi || activeEntry != null) return;
        if (results.Choices.Length > 0)
        {
            searchInput.SetText(results.Select(results.Choices[selectedIndex]));
            searchInput.Focus();
            return;
        }
        SoundEngine.PlaySound(SoundID.MenuTick);
        if(results.Hits[selectedIndex] is {TileVariants:>0} group)
        {
            results=tileGroups.Toggle(group.EntryId);
            firstHit=Math.Clamp(firstHit,0,Math.Max(0,results.Count-VisibleHits));
            interactiveZones.Clear();
            ApplyGeometry();
            return;
        }
        NavigateWithinMinimal(new(EntryId:results.Hits[selectedIndex].EntryId));
    }

    private void ScrollHits(int delta)
    {
        int previous = firstHit;
        firstHit = Math.Clamp(firstHit + delta, 0, Math.Max(0, results.Count - VisibleHits));
        selectedIndex += firstHit - previous;
        if (previous != firstHit) interactiveZones.Clear();
    }

    internal void RefreshTranslation()
    {
        if(activeEntry==null)return;
        float position=detailScrollbar.ViewPosition;
        preferOriginalTranslation=false;
        RebuildSingleDetail(activeEntry);
        detailScrollbar.ViewPosition=position;
    }
    private WikiEntry? expandedArticle;
    private bool preferOriginalTranslation;
    private WikiEntry? displayedForCompanion;
    internal WikiEntry? CompanionPage=>!ShowsAi && activeEntry!=null?displayedForCompanion:null;

    private void RebuildSingleDetail(WikiEntry entry, bool[]? collapsed = null, string? translationNotice = null)
    {
        detailList.Clear();
        detailScrollbar.ViewPosition = 0f;

        var translation = facade?.Translator.Inspect(entry);
        var cachedTrans = translation?.Entry;
        var view=facade==null ? new LocalArticle.View(entry) :
            LocalArticle.Present(entry,translation,facade.Repository,facade.PlanningMaterials,facade.TileDisplayName,
                ReferenceEquals(expandedArticle,entry),preferOriginalTranslation);
        bool canPair=translation?.Entry!=null || view.ToggleLabel!=null;
        var display=parallelText && canPair
            ? ArticleReview.Compare(LocalArticle.Present(entry,translation,facade!.Repository,facade.PlanningMaterials,facade.TileDisplayName).Entry,entry)
            : view.Entry;
        bool brief=view.Brief && !parallelText;
        displayedForCompanion=display;

        detailList.Add(new MinimalHeaderCard(display));
        if(!parallelText && view.ToggleLabel is {} label)
        {
            detailList.Add(new WikiMainUIState.GuideRow(1,(label,()=>{
                expandedArticle=brief?entry:null;
                RebuildSingleDetail(entry);
            })));
        }
        WikiTranslateBarElement? bar = null;
        var cards = new List<CollapsibleSectionCard>();
        if (facade is not null && translation is { Total: > 0 } && (cachedTrans != null || WikiTranslationService.NeedsTranslation(entry)))
        {
            bar = new WikiTranslateBarElement(facade,entry,translation,view.Translated,(nowTranslated,notice) =>
            {
                if (!ReferenceEquals(activeEntry,entry)) return;
                float position = detailScrollbar.ViewPosition;
                preferOriginalTranslation = !nowTranslated;
                parallelText=false;
                RebuildSingleDetail(entry,cards.Select(card=>card.Collapsed).ToArray(),notice);
                detailScrollbar.ViewPosition = position;
            },translationNotice,brief);
            detailList.Add(bar);
        }
        detailList.Add(ArticleTools.Row(entry,lookupState, lookupState=="Loading" ? null : ()=>Lookup(entry,true),
            parallelText,canPair ? ()=>{parallelText=!parallelText;RebuildSingleDetail(entry);} : null,
            msg=>Main.NewText(msg),translation?.Entry!=null));
        foreach (UIElement rtCard in RuntimeDataCardBuilder.BuildCards(display, NavigateWithinMinimal, ReflowDetail))
            detailList.Add(rtCard);
        for (int i=0; i<display.Sections.Count; i++)
        {
            var section = display.Sections[i];
            if (collapsed != null && i < collapsed.Length) section = section with { DefaultCollapsed = collapsed[i] };
            var card = RichTextFlowRenderer.CreateSectionCard(section,NavigateWithinMinimal,ReflowDetail);
            if(!brief)bar?.Attach(card,i);
            cards.Add(card);
            detailList.Add(card);
        }
        if (!string.IsNullOrWhiteSpace(onlineNote) && lookupState!="Loading")
        {
            detailList.Add(new VanillaCalloutElement(
                new CalloutBlock(CalloutKind.Note, WikiUi.T("联网补全状态", "Online Enrichment"), [new ParagraphBlock([new TextInline(onlineNote)])]),
                NavigateWithinMinimal,
                ReflowDetail));
        }

        ReflowDetail();
    }

    private void ReflowDetail()
    {
        float availW = Math.Max(260f, rootBox.Width.Pixels - 48f);
        foreach (UIElement el in detailList)
        {
            if (el is IReflowableElement r)
                r.Reflow(availW);
        }
        detailList.Recalculate();
    }

    private void ApplyGeometry()
    {
        float w;
        float h;
        if (activeEntry is null)
        {
            w=Math.Max(280,Math.Min(700,Main.screenWidth-32));
            if(ShowsAi)h=Math.Max(210,Math.Min(510,Main.screenHeight-56));
            else if(IsShowingTodos)
            {
                int needed=GetDisplayTodos().SelectMany(TodoTreeRow.Visible).Sum(r=>32+19*(LabelLines(r,new Rectangle(0,0,(int)w,0)).Length-1));
                h=Math.Clamp(HeaderHeight+84+needed,155,Math.Max(155,Math.Min(510,Main.screenHeight-56)));
            }
            else
            {
                int rows = Math.Min(results.Count, VisibleHits);
                h = HeaderHeight + 54f + (rows > 0 ? rows * 38f + 38f : 44f);
            }
        }
        else
        {
            w = Math.Clamp(680f, 520f, Math.Max(520f, Main.screenWidth - 60f));
            h = Math.Clamp(540f, 400f, Math.Max(400f, Main.screenHeight - 60f));
        }

        float left = hasCustomPos
            ? Math.Clamp(customPos.X, 8f, Math.Max(8f, Main.screenWidth - w - 8f))
            : (Main.screenWidth - w) * 0.5f;
        float top = hasCustomPos
            ? Math.Clamp(customPos.Y, 8f, Math.Max(8f, Main.screenHeight - h - 8f))
            : (activeEntry is null
                ? Math.Clamp(Main.screenHeight * 0.14f, 44f, Math.Max(44f, Main.screenHeight - h - 24f))
                : (Main.screenHeight - h) * 0.5f);

        rootBox.Width.Set(w, 0f);
        rootBox.Height.Set(h, 0f);
        rootBox.Left.Set(left, 0f);
        rootBox.Top.Set(top, 0f);

        toggleAi.Left.Set(w-214,0);
        chat.Left.Set(6,0);chat.Top.Set(HeaderHeight+2,0);chat.Width.Set(w-12,0);chat.Height.Set(h-HeaderHeight-29,0);
        closeBtn.Left.Set(w - 32f, 0f);
        if (activeEntry is null)
        {
            manageTodoBtn.Left.Set(w - 110f, 0f);
            searchInput.Width.Set(w - 24f, 0f);
        }
        else
        {
            openFullBtn.Left.Set(w - 122f, 0f);
            detailList.Width.Set(w - 44f, 0f);
            detailList.Height.Set(h - HeaderHeight - 43f, 0f);
            detailScrollbar.Left.Set(w - 26f, 0f);
            detailScrollbar.Height.Set(h - HeaderHeight - 24f, 0f);
        }

        Recalculate();
    }

    public override void Update(GameTime gameTime)
    {
        while (pendingEnrich.TryDequeue(out var item))
        {
            if (item.Token.IsCancellationRequested || activeEntry is null || item.EntryId != activeEntry.Id)
                continue;
            var place=ArticleReading.Capture(detailList,detailScrollbar);
            lookupState=item.Result.Status.ToString();
            ArticleTools.Record(activeEntry.SourceMod,item.Result,lookupStarted);
            if (item.Result.Status == OnlineLookupStatus.Success && item.Result.Entry is { } enriched && enriched.Sections.Count > 0)
            {
                expandedArticle=ReferenceEquals(expandedArticle,activeEntry)?enriched:null;
                activeEntry = enriched;
                onlineNote = item.Result.FallbackPreserved?WikiUi.T("已保留本地中文正文。","Kept the cached Chinese article."):null;
                RebuildSingleDetail(enriched);
            }
            else
            {
                onlineNote = string.IsNullOrWhiteSpace(item.Result.Message) ? WikiUi.T("暂未获取到联网正文。","Online article unavailable.") : item.Result.Message;
                RebuildSingleDetail(activeEntry);
            }
            place.Restore(detailList,detailScrollbar,ReflowDetail);
        }

        if(hasPortableChat && !AdventureChat.Settings.AiEnabled)
        {
            EndPortableChat();
            if(ShowsAi)ShowSearchMode();
            back.Clear();
        }
        SyncAiButton();base.Update(gameTime);

        Rectangle box = rootBox.GetDimensions().ToRectangle();
        Point mouse = Main.MouseScreen.ToPoint();
        bool leftDown = Main.mouseLeft;
        bool leftPressed = leftDown && !prevLeftDown;
        bool leftReleased = !leftDown && prevLeftDown;

        if (box.Contains(mouse) || draggingWindow)
        {
            Main.LocalPlayer.mouseInterface = true;
            PlayerInput.LockVanillaMouseScroll("TerrariaInGameWiki_Quick");
        }

        if (!ShowsAi && activeEntry == null && results.Count > VisibleHits && box.Contains(mouse))
        {
            int wheel = PlayerInput.ScrollWheelDeltaForUI;
            if (wheel != 0) ScrollHits(wheel > 0 ? -3 : 3);
        }

        // Scroll inside integrated Todo list
        if (IsShowingTodos && box.Contains(mouse))
        {
            int wheel = PlayerInput.ScrollWheelDeltaForUI;
            if (wheel != 0)
            {
                int maxOff=MaxScroll(GetDisplayTodos().SelectMany(TodoTreeRow.Visible).ToArray(),box);
                todoScrollOffset = Math.Clamp(todoScrollOffset + (wheel > 0 ? -1 : 1), 0, maxOff);
                ApplyGeometry();
            }
        }

        // Drag header bar freely (in both Search/Todo mode and Single-Entry mode!)
        Rectangle dragBar = activeEntry is null
            ? new Rectangle(box.X + 4, box.Y + 2, Math.Max(40, box.Width - 122), (int)HeaderHeight)
            : new Rectangle(box.X + 78, box.Y + 2, Math.Max(40, box.Width - 206), (int)HeaderHeight);

        if (leftPressed && dragBar.Contains(mouse) && IsFreeHeader(mouse))
        {
            draggingWindow = true;
            dragOffset = Main.MouseScreen - new Vector2(rootBox.Left.Pixels, rootBox.Top.Pixels);
        }
        else if (draggingWindow && leftDown)
        {
            hasCustomPos = true;
            customPos = Main.MouseScreen - dragOffset;
            ApplyGeometry();
        }
        else if (draggingWindow && leftReleased)
        {
            draggingWindow = false;
            hasCustomPos = true;
            customPos = new Vector2(rootBox.Left.Pixels, rootBox.Top.Pixels);
            SaveQuickPosition();
        }

        // Keyboard up/down navigation in search hits
        if (!ShowsAi && activeEntry is null && results.Count > 0)
        {
            KeyboardState kb = Keyboard.GetState();
            bool up = kb.IsKeyDown(Keys.Up);
            bool down = kb.IsKeyDown(Keys.Down);
            bool choosing=WikiTextField.Active?.ImeOwnsKeys==true;
            if (!choosing && up && !prevUpDown)
                selectedIndex = (selectedIndex - 1 + results.Count) % results.Count;
            if (!choosing && down && !prevDownDown)
                selectedIndex = (selectedIndex + 1) % results.Count;
            firstHit = Math.Clamp(firstHit, Math.Max(0, selectedIndex - VisibleHits + 1), selectedIndex);
            prevUpDown = up;
            prevDownDown = down;
        }

        prevLeftDown = leftDown;
    }

    private bool IsFreeHeader(Point pt)=>rootBox.GetElementAt(pt.ToVector2())==rootBox;
    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if (ShowsAi || activeEntry is not null || draggingWindow)
            return;

        Point pt = evt.MousePosition.ToPoint();
        for (int i = interactiveZones.Count - 1; i >= 0; i--)
        {
            if (interactiveZones[i].Rect.Contains(pt))
            {
                interactiveZones[i].OnClick();
                return;
            }
        }
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle box = rootBox.GetDimensions().ToRectangle();
        Texture2D px = TextureAssets.MagicPixel.Value;
        VanillaWikiTheme.DrawShadow(spriteBatch, box, spread: 5, alpha: 0.34f);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, box, WikiChrome.Deep, WikiChrome.Steel, VanillaWikiTheme.WindowInnerBorder);

        Rectangle header = new(box.X + 2, box.Y + 2, box.Width - 4, (int)HeaderHeight);
        VanillaWikiTheme.DrawVerticalGradient(spriteBatch, header, WikiPalette.Classic?new Color(33,50,95):WikiPalette.Current.Card, WikiChrome.Deep, bands: 6);
        spriteBatch.Draw(px, new Rectangle(box.X + 2, header.Bottom, box.Width - 4, 1), VanillaWikiTheme.WindowBorder);

        string hint = !ShowsAi && activeEntry == null && results.Choices.Length > 0
            ? WikiUi.T("点击模组或按 Enter 查看词条", "Click a mod or press Enter")
            : WikiUi.T("按住 Shift+左键前往百科", "Shift+click to open the wiki");
        VanillaWikiTheme.DrawBorderedText(spriteBatch,hint,new Vector2(box.X+14,box.Bottom-23),VanillaWikiTheme.TextMuted,0.70f);
        if(ShowsAi){VanillaWikiTheme.DrawBorderedText(spriteBatch,WikiUi.T("⋮⋮ 快速 AI","⋮⋮ Quick AI"),new Vector2(box.X+10,box.Y+7),VanillaWikiTheme.AccentGold,0.8f);return;}
        if (activeEntry is not null)
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"⋮⋮ {activeEntry.Title}", new Vector2(box.X + 82, box.Y + 7), VanillaWikiTheme.AccentGold, 0.84f);
            return;
        }

        VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("⋮⋮ 便携百科 · 速查与待办","⋮⋮ Quick search · Tasks"), new Vector2(box.X + 10, box.Y + 9), WikiChrome.Gold, 0.78f);

        interactiveZones.Clear();
        Point mouse = Main.MouseScreen.ToPoint();
        int bodyTop = box.Y + (int)HeaderHeight + 48;

        if (IsShowingTodos)
        {
            DrawIntegratedTodos(spriteBatch, box, bodyTop, mouse);
            return;
        }

        if (results.Count == 0)
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, results.EmptyHint, new Vector2(box.X + 16, bodyTop + 8), VanillaWikiTheme.TextMuted, 0.78f);
            return;
        }

        int y = bodyTop;
        int last = Math.Min(firstHit + VisibleHits, results.Count);
        string range = $"{firstHit + 1}–{last} / {results.Count}";
        if (last < results.Count || firstHit > 0) range = WikiUi.T("滚轮 / ↑↓ / PgUp PgDn  ", "Scroll / ↑↓ / PgUp PgDn  ") + range;
        VanillaWikiTheme.DrawBorderedText(spriteBatch, range,
            new Vector2(box.Right - 14 - VanillaWikiTheme.MeasureText(range, .70f).X, box.Bottom - 23), VanillaWikiTheme.TextMuted,.70f);
        for (int i = firstHit; i < last; i++)
        {
            ModSource? mod = results.Choices.Length > 0 ? results.Choices[i] : null;
            SearchHit? hit = mod == null ? results.Hits[i] : null;
            string title = hit?.Title ?? (mod!.Id == "Terraria" ? WikiUi.T("原版", "Vanilla") :
                mod.Name == mod.Id ? "@" + mod.Id : $"{mod.Name}  ·  @{mod.Id}");
            if(hit is {Kind:WikiEntryKind.Tile,TileVariants:0} && facade?.Repository.GetById(hit.EntryId)?.RuntimeData?.Tile?.PlacedBy.FirstOrDefault() is >0 and int id &&
                facade.Repository.ResolveLink(new(ItemId:id)) is {} placed && placed.Title!=title)
                title=placed.Title;
            string tag = hit is {TileVariants:>0}?WikiMainUIState.TileCaption(hit):hit != null ? VanillaWikiTheme.GetKindLabel(hit.Kind)
                : WikiUi.T($"{mod!.Count} 条", $"{mod!.Count} entries");
            if(hit?.Suggested==true)tag=WikiUi.T("相近名称","Similar");
            Rectangle row = new(box.X + 12, y, box.Width - 24, 34);
            int index = i;
            interactiveZones.Add((row, () =>
            {
                selectedIndex = index;
                ActivateSelectedHit();
            }, hit?.PrimaryIcon, title));
            if (row.Contains(mouse) && mouse != lastSearchMouse) selectedIndex = i;
            bool isSel = i == selectedIndex;
            WikiChrome.ListTile(spriteBatch,row,isSel,row.Contains(mouse));

            float tx = row.X + 10;
            if (hit?.PrimaryIcon is { Kind: not WikiIconKind.None } icon)
            {
                Rectangle ic = new(row.X + 5, row.Y + 4, 26, 26);
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, icon, ic, drawSlotFrame: true);
                tx = ic.Right + 8;
            }
            if(mod!=null)
            {
                SourcePresentation.Icon(spriteBatch,mod.Id,new(row.X+6,row.Y+4,26,26));
                tx=row.X+38;
            }
            float tagX = row.Right - VanillaWikiTheme.MeasureText(tag, .72f).X - 10;
            if(hit?.DescriptionMatch!=null)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, VanillaWikiTheme.FitSearchText(title,tagX-tx-8,.72f),
                    new(tx,row.Y+1),isSel?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,.72f);
                SourcePresentation.Snippet(spriteBatch,hit,new(tx,row.Y+17),tagX-tx-6,.65f);
            }
            else VanillaWikiTheme.DrawBorderedText(spriteBatch, mod==null?VanillaWikiTheme.FitSearchText(title,tagX-tx-8,.8f):
                SourcePresentation.Fit(title,tagX-tx-8,.8f),new(tx,row.Y+10),isSel?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,.8f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, tag, new Vector2(tagX, row.Y + 11), VanillaWikiTheme.TextMuted, .72f);
            if (row.Contains(mouse)) WikiHover.Offer(this, hit?.PrimaryIcon, title);
            y += 38;
        }
        lastSearchMouse = mouse;
    }

    private static string[] LabelLines(TodoTreeRow row,Rectangle box)
    {
        int indent=Math.Min(row.Depth*18,box.Width/3);
        return AdventureLayout.Wrap(row.Goal.Title,Math.Max(50,box.Width-indent-(row.Goal.Icon!=null?200:178)),0.76f);
    }
    private static int MaxScroll(TodoTreeRow[] rows,Rectangle box)
    {
        int available=box.Height-(int)HeaderHeight-76;
        for(int i=rows.Length-1;i>=0;i--)
        {
            available-=32+(LabelLines(rows[i],box).Length-1)*19;
            if(available<0)return Math.Min(i+1,rows.Length-1);
        }
        return 0;
    }
    private void DrawIntegratedTodos(SpriteBatch sb, Rectangle box, int startY, Point mouse)
    {
        if(facade==null)return;
        var rows=GetDisplayTodos().SelectMany(TodoTreeRow.Visible).ToArray();
        todoScrollOffset=Math.Clamp(todoScrollOffset,0,MaxScroll(rows,box));
        if(rows.Length==0)VanillaWikiTheme.DrawBorderedText(sb,WikiUi.T("暂无待办","No tasks"),new Vector2(box.X+16,startY+4),VanillaWikiTheme.TextMuted,0.76f);
        foreach(var row in rows.Skip(todoScrollOffset))
        {
            var task=row.Task;var g=row.Goal;
            int indent=Math.Min(row.Depth*18,box.Width/3);
            var lines=LabelLines(row,box);
            int height=30+(lines.Length-1)*19;
            if(startY+height>box.Bottom-25 && startY>box.Y+HeaderHeight+48)break;
            height=Math.Clamp(height,1,Math.Max(1,box.Bottom-25-startY));
            var r=new Rectangle(box.X+12+indent,startY,box.Width-24-indent,height);
            // Start a leaf's background at the checkbox. A surrounding border would
            // visually turn the empty aligned fold gutter into another square control.
            var background=row.HasChildren?r:new Rectangle(r.X+26,r.Y,r.Width-26,r.Height);
            VanillaWikiTheme.DrawVanillaBox(sb,background,row.Depth==0?VanillaWikiTheme.CardBg:VanillaWikiTheme.CardAltBg,VanillaWikiTheme.WindowBorder);
            var fold=new Rectangle(r.X+2,r.Y+2,22,26);var check=new Rectangle(r.X+26,r.Y+2,26,26);
            if(row.HasChildren)
            {
                VanillaWikiTheme.DrawCenteredButtonText(sb,g.IsCollapsed?"+":"-",fold,Color.White,0.8f);
                interactiveZones.Add((fold,()=>{if(row.Depth==0)facade.Todos.ToggleTaskCollapsed(task.Id);else facade.Todos.ToggleSubTaskCollapsed(task.Id,g.Id);},null,null));
            }
            VanillaWikiTheme.DrawVanillaBox(sb,check,VanillaWikiTheme.ButtonBg,VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(sb,g.IsCompleted?"✓":WikiUi.T("待","To do"),check,g.IsCompleted?Color.LightGreen:VanillaWikiTheme.TextMuted,0.75f);
            interactiveZones.Add((check,()=>{if(row.Depth==0)facade.Todos.ToggleTaskCompleted(task.Id);else facade.Todos.ToggleSubTaskCompleted(task.Id,g.Id);},null,null));
            var body=new Rectangle(check.Right+4,r.Y,r.Right-check.Right-4,r.Height);
            var progress=g is TodoSubTask sub?facade.Todos.EvaluateSubTaskProgress(sub):facade.Todos.EvaluateProgress(task);
            string qty=progress.RecipeUnavailable?WikiUi.T("配方已失效","Recipe unavailable"):g.TargetItemId.HasValue || g.TargetModItemFullName!=null?$"{progress.OwnedCount}/{progress.RequiredCount}":g.TargetNpcId.HasValue?(progress.BossDefeated?WikiUi.T("已击败","Defeated"):WikiUi.T("待挑战","Undefeated")):"";
            float progressW=VanillaWikiTheme.MeasureText(qty,0.72f).X;
            int textX=body.X;
            if(g.Icon is {} icon){VanillaWikiTheme.DrawNativeIcon(sb,icon,new Rectangle(textX,body.Y+3,24,24));textX+=28;}
            for(int i=0;i<lines.Length && 19*i+18<=height;i++)
                VanillaWikiTheme.DrawBorderedText(sb,lines[i],new Vector2(textX,body.Y+5+i*19),g.LinkTarget!=null?VanillaWikiTheme.LinkColor:Color.White,0.76f);
            VanillaWikiTheme.DrawBorderedText(sb,qty,new Vector2(r.Right-progressW-6,r.Y+6),progress.IsReady?Color.LightGreen:VanillaWikiTheme.TextMuted,0.72f);
            if(g.LinkTarget is {} link)interactiveZones.Add((body,()=>NavigateWithinMinimal(link),g.Icon,g.Title));
            if(body.Contains(mouse))WikiHover.Offer(this,g.Icon,g.Title,body);
            startY+=height+2;
        }
    }

    private sealed class MinimalHeaderCard : UIElement, IReflowableElement
    {
        private readonly WikiEntry entry;
        private readonly InlineFlowElement? summaryFlow;

        public MinimalHeaderCard(WikiEntry entry)
        {
            this.entry = entry;
            if (!string.IsNullOrWhiteSpace(entry.Summary))
            {
                summaryFlow = new InlineFlowElement([new TextInline(entry.Summary)], _ => { }, 0.80f, VanillaWikiTheme.TextSecondary);
                Append(summaryFlow);
            }
        }

        public float Reflow(float availableWidth)
        {
            float baseH = 66f;
            if (summaryFlow is not null)
            {
                float sh = summaryFlow.Reflow(Math.Max(100f, availableWidth - 20f));
                summaryFlow.Left.Set(10f, 0f);
                summaryFlow.Top.Set(baseH, 0f);
                baseH += sh + 10f;
            }
            Width.Set(availableWidth, 0f);
            Height.Set(baseH, 0f);
            return baseH;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardBg, VanillaWikiTheme.WindowBorder);
            bool hasIcon = entry.PrimaryIcon is not null && entry.PrimaryIcon.Kind != WikiIconKind.None;
            if (hasIcon)
            {
                Rectangle ic = new(rect.X + 10, rect.Y + 10, 46, 46);
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, entry.PrimaryIcon, ic, drawSlotFrame: true);
                if (ic.Contains(Main.MouseScreen.ToPoint()))
                    WikiHover.Offer(this,entry.PrimaryIcon, entry.Title);
            }
            float tx = hasIcon ? rect.X + 66 : rect.X + 12;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, entry.Title, new Vector2(tx, rect.Y + 10), VanillaWikiTheme.AccentGold, 0.96f);
            string sub = string.IsNullOrWhiteSpace(entry.EnglishTitle)||entry.EnglishTitle==entry.Title ? VanillaWikiTheme.GetKindLabel(entry.Kind) : $"{entry.EnglishTitle} · {VanillaWikiTheme.GetKindLabel(entry.Kind)}";
            VanillaWikiTheme.DrawBorderedText(spriteBatch, sub, new Vector2(tx, rect.Y + 36), VanillaWikiTheme.TextMuted, 0.74f);
        }
    }

    private sealed class QuickButton : UIElement
    {
        private readonly string label;
        private readonly Action onClick;
        public QuickButton(string label, Action onClick) { this.label = label; this.onClick = onClick; }
        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            WikiChrome.Button(spriteBatch,rect,true,IsMouseHovering,false);
            WikiChrome.Label(spriteBatch, label, rect, IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.70f);
        }
    }
}
