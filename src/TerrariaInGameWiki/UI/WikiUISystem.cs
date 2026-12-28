using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem : ModSystem
{
    internal static bool ApplyingAgentPage {get;private set;}
    private AgentPage? lastNonChatPage;
    private string agentEpoch=Guid.NewGuid().ToString("N");
    private UserInterface? wikiInterface;
    private WikiMainUIState? mainState;
    private UserInterface? quickInterface;
    private QuickSearchUIState? quickState;
    private UserInterface? aiInterface;
    private AiPlannerUIState? aiState;
    private UserInterface? todoHudInterface;
    private TodoHudUIState? todoHudState;

    private WikiFacade? boundFacade;
    private GameTime? lastUpdateTime;
    private bool isOpen;
    private bool isQuickOpen;
    private bool isAiOpen;
    private bool prevEscDown;
    private int suppressInventoryFrames;
    private bool savedPlayerInventory;
    private bool savedOptionsWindow;

    internal void ObserveFullVisit()=>AiVisitPlayer.Current?.Observe(isOpen,isOpen && mainState?.ShowsChat==true && AdventureChat.Settings.AiEnabled,AiVisitPlayer.Now);
    private static long FullWait=>AiVisitPlayer.Current?.WaitSeconds(AiVisitPlayer.Now)??0;
    public bool IsWikiOpen => readingNote || isOpen || isQuickOpen || isAiOpen;

    public override void Load()
    {
        if (Main.dedServ)
            return;

        // UI labels are created here, before Mod.Load on some loaders.
        WikiL10n.IsChineseProvider??=static ()=>RuntimeNames.Chinese;
        AdventureChat.ViewBoard+=ShowChatBoard;
        On_UserInterface.Update+=GuardOtherInterface;
        On_UIElement.GetElementAt+=GuardExternalHitTest;
        On_LegacyGameInterfaceLayer.DrawSelf+=GuardInventoryLayer;
        UiLanguageSession.Start();
        WikiButtonsUI.Load();
        BuildViews();
        WikiSystem.Ready += HandleFacadeReady;
        if (WikiFacade.Instance is { } existing)
            HandleFacadeReady(existing);
    }

    private int viewLanguage;
    private void BuildViews()
    {
        viewLanguage=UiLanguageSession.Revision;
        wikiInterface = new UserInterface();
        mainState = new WikiMainUIState();
        mainState.OnCloseRequested += CloseWiki;
        mainState.OnOpenAiPlannerRequested += ToggleAiPlanner;
        mainState.OnOpenAiPlannerNodeRequested += OpenAiPlannerForNode;
        mainState.OnKeyword += WorkspaceKeyword;
        mainState.Activate();

        quickInterface = new UserInterface();
        quickState = new QuickSearchUIState();
        quickState.OnCloseRequested += CloseQuickSearch;
        quickState.OnOpenInFullWindow += HandleOpenFullFromQuick;
        quickState.OnOpenTodoTab += HandleOpenTodoTabFromHud;
        quickState.Activate();

        aiInterface = new UserInterface();
        aiState = new AiPlannerUIState();
        aiState.OnCloseRequested += CloseAiPlanner;
        aiState.OpenEntry += PlannerKeyword;
        aiState.BoardReference=()=>mainState?.BoardReference()??"";
        aiState.Activate();

        todoHudInterface = new UserInterface();
        todoHudState = new TodoHudUIState();
        todoHudState.OnOpenWikiEntry += HandleOpenWikiFromHud;
        todoHudState.OnOpenTodoTab += HandleOpenTodoTabFromHud;
        todoHudState.Activate();
        todoHudInterface.SetState(todoHudState);
    }

    public override void Unload()
    {
        SourcePresentation.Clear();
        WikiHorizon.Clear();
        WikiTextField.Active?.Blur();
        AdventureChat.ViewBoard-=ShowChatBoard;
        if(!Main.dedServ)
        {
            On_UserInterface.Update-=GuardOtherInterface;
            On_UIElement.GetElementAt-=GuardExternalHitTest;
            On_LegacyGameInterfaceLayer.DrawSelf-=GuardInventoryLayer;
        }
        WikiSystem.Ready -= HandleFacadeReady;
        UiLanguageSession.Stop();
        ReleaseViews();
    }

    private void ReleaseViews()
    {
        UnbindFacade();
        if (mainState is not null)
        {
            mainState.OnCloseRequested -= CloseWiki;
            mainState.OnOpenAiPlannerRequested -= ToggleAiPlanner;
            mainState.OnOpenAiPlannerNodeRequested -= OpenAiPlannerForNode;
            mainState.OnKeyword -= WorkspaceKeyword;
            mainState.OnClosed();
            mainState.UnbindFacade();
        }
        if (quickState is not null)
        {
            quickState.OnCloseRequested -= CloseQuickSearch;
            quickState.OnOpenInFullWindow -= HandleOpenFullFromQuick;
            quickState.OnOpenTodoTab -= HandleOpenTodoTabFromHud;
            quickState.OnClosed();
        }
        if (aiState is not null)
        {
            aiState.OnCloseRequested -= CloseAiPlanner;
            aiState.OpenEntry -= PlannerKeyword;
            aiState.OnClosed();
        }
        if (todoHudState is not null)
        {
            todoHudState.OnOpenWikiEntry -= HandleOpenWikiFromHud;
            todoHudState.OnOpenTodoTab -= HandleOpenTodoTabFromHud;
            todoHudState.Unbind();
        }
        wikiInterface = null;
        mainState = null;
        quickInterface = null;
        quickState = null;
        aiInterface = null;
        aiState = null;
        todoHudInterface = null;
        todoHudState = null;
        isOpen = false;
        isQuickOpen = false;
        isAiOpen = false;
    }

    public override void OnWorldUnload()
    {
        ResetField();
        UiLanguageSession.Cancel();
        WikiTextField.Active?.Blur();
        CloseAiPlanner();
        readingNote=false;
        agentEpoch=Guid.NewGuid().ToString("N");lastNonChatPage=null;mainState?.AgentTrailView.ClearTrail();
        AdventureChat.Clear();WikiHover.Clear();pointerCapture=null;inputFilter.Clear();shieldedUis.Clear();pointerShield.Clear();
        CloseWiki();
        CloseQuickSearch();
    }

    private void HandleFacadeReady(WikiFacade facade)
    {
        if (ReferenceEquals(boundFacade, facade))
            return;
        UnbindFacade();
        boundFacade = facade;
        boundFacade.OnToggleWikiRequested += ToggleWiki;
        boundFacade.OnQuickSearchRequested += ToggleQuickSearch;
        boundFacade.OnInspectRequested += HandleInspectRequested;
        boundFacade.OnEntryNavigated += HandleEntryNavigated;
        mainState?.BindFacade(facade);
        quickState?.BindFacade(facade);
        if(mainState!=null)
        {
            facade.Agent.GetTrail=()=>mainState.AgentTrailView.CaptureAgentTrail(agentEpoch);
            facade.Agent.SetTrail=t=>mainState.AgentTrailView.RestoreAgentTrail(t);
            facade.Agent.GetPage=CaptureAgentPage;facade.Agent.SetPage=RestoreAgentPage;
            facade.Agent.ViewingReceiptFrom=hash=>CaptureAgentPage().Page is ("ai" or "quick_ai" or "portable_ai" or "planner_popup") && lastNonChatPage!=null && AgentJson.Hash(AgentJson.Of(lastNonChatPage))==hash;
        }
        AdventureChat.Bind(facade);
        todoHudState?.BindFacade(facade);
    }

    private AgentPage CaptureAgentPage()
    {
        string main=mainState?.PageName??"encyclopedia";
        var entry=main=="encyclopedia"?mainState?.DisplayedEntry:null;
        if(isQuickOpen)return new(agentEpoch,quickState?.ShowsAi==true?"portable_ai":"portable",quickState?.PreviewId,
            isOpen?main:null,isOpen?entry:null);
        return isAiOpen?new(agentEpoch,"planner_popup",null):isOpen?new(agentEpoch,main,entry):new(agentEpoch,"closed",null);
    }
    private void RestoreAgentPage(AgentPage page)
    {
        if(page.InstanceId!=agentEpoch)throw new InvalidOperationException(WikiUi.T("页面会话已结束。","Session ended."));
        void MainPage(string name,string? id)
        {
            if(!isOpen)OpenWiki(false);
            mainState!.SwitchTab(name switch {"todo"=>WikiMainUIState.MainTab.Todo,"planner" or "planner_popup"=>WikiMainUIState.MainTab.Planner,
                "progression"=>WikiMainUIState.MainTab.Progression,"ai"=>WikiMainUIState.MainTab.Ai,"quick_ai"=>WikiMainUIState.MainTab.QuickAi,"settings"=>WikiMainUIState.MainTab.Settings,_=>WikiMainUIState.MainTab.Wiki});
            if(name=="encyclopedia"){
                if(id!=null && boundFacade?.Repository.GetById(id) is {} e)mainState.ShowEntry(e);else mainState.ShowWelcomeScreen();}
            if(name=="planner_popup")OpenAiPlanner();
        }
        ApplyingAgentPage=true;
        try{
            CloseAiPlanner();CloseQuickSearch();
            if(page.Page=="closed"){CloseWiki();return;}
            if(page.Page is "portable" or "portable_ai"){
                if(page.BasePage!=null)MainPage(page.BasePage,page.BaseEntry);else CloseWiki();
                isQuickOpen=true;quickInterface!.SetState(quickState!);
                if(page.EntryId!=null && boundFacade?.Repository.GetById(page.EntryId) is {} entry)quickState!.OpenPreview(entry);
                else {quickState!.OnOpened();if(page.Page=="portable_ai")quickState.OpenAi();}
            }else MainPage(page.Page,page.EntryId);
        }
        finally{ApplyingAgentPage=false;}
    }

    private void UnbindFacade()
    {
        CancelRecipeBuild();
        if (boundFacade is null)
            return;
        boundFacade.OnToggleWikiRequested -= ToggleWiki;
        boundFacade.OnQuickSearchRequested -= ToggleQuickSearch;
        boundFacade.OnInspectRequested -= HandleInspectRequested;
        boundFacade.OnEntryNavigated -= HandleEntryNavigated;
        boundFacade = null;
    }

    private void ToggleWiki()
    {
        if (isOpen)
            CloseWiki();
        else
            OpenWiki(autoFocusSearch: false);
    }

    private void ShowChatBoard(AiChatMode source,string id,string[] nodes)
    {
        if(boundFacade?.Planner is not {} planner || !planner.BoardHeaders.Any(b=>b.Id==id))
        {AdventureChat.Notify(WikiUi.T("这张画板已移除。","Board removed."));return;}
        if(planner.ActiveBoardId!=id && !planner.SwitchBoard(id)){AdventureChat.Notify(WikiUi.T("画板未能打开。","Cannot open board."));return;}
        CloseAiPlanner();CloseQuickSearch();if(!isOpen)OpenWiki(false);
        mainState?.FocusChatBoard(nodes,()=>{
            if(source==AiChatMode.MinimalL){OpenQuickSearch();quickState?.OpenAi();}
            else if(source==AiChatMode.PlannerPopup)OpenAiPlanner();
            else mainState.SwitchTab(source==AiChatMode.QuickTab?WikiMainUIState.MainTab.QuickAi:WikiMainUIState.MainTab.Ai);
        });
    }

    internal void OpenHotkeyConfig()
    {
        if(Main.gameMenu || Main.inFancyUI || Main.ingameOptionsWindow)return;
        bool fromNote=readingNote,inventory=Main.playerInventory;
        var world=agentEpoch;
        readingNote=false;
        CloseQuickSearch();
        CloseAiPlanner();
        CloseWiki();
        pointerCapture=null;
        suppressInventoryFrames=0;
        // tML owns the entire input surface until the native config page closes.
        ModContent.GetInstance<WikiHotkeyConfig>().Open(onClose:()=>{
            if(Main.gameMenu || world!=agentEpoch || Main.LocalPlayer.dead)return;
            Main.playerInventory=inventory;
            prevEscDown=Keyboard.GetState().IsKeyDown(Keys.Escape);
            if(fromNote)ReadFieldNote();
            else OpenWiki(false);
        });
    }

    private void OpenWiki(bool autoFocusSearch)
    {
        if (mainState is null || wikiInterface is null)
            return;
        if (boundFacade is null && WikiFacade.Instance is { } ready)
            HandleFacadeReady(ready);

        CloseQuickSearch();
        isOpen = true;
        wikiInterface.SetState(mainState);
        mainState.OnOpened(autoFocusSearch);
        SoundEngine.PlaySound(SoundID.MenuOpen);
    }

    private void CloseWiki()
    {
        CancelRecipeBuild();
        if (!isOpen)
            return;
        if(isQuickOpen)CloseQuickSearch();
        CloseAiPlanner();isOpen = false;
        ObserveFullVisit();mainState?.OnClosed();
        wikiInterface?.SetState(null);
        SoundEngine.PlaySound(SoundID.MenuClose);
    }

    private void ToggleQuickSearch()
    {
        if (isQuickOpen)
            CloseQuickSearch();
        else
            OpenQuickSearch();
    }

    private void OpenQuickSearch()
    {
        if (quickState is null || quickInterface is null)
            return;
        if (boundFacade is null && WikiFacade.Instance is { } ready)
            HandleFacadeReady(ready);

        CloseWiki();
        isQuickOpen = true;
        quickInterface.SetState(quickState);
        quickState.OnOpened();
        SoundEngine.PlaySound(SoundID.MenuOpen);
    }

    private void CloseQuickSearch()
    {
        if (!isQuickOpen)
            return;
        pointerCapture=null;WikiHover.Clear();isQuickOpen = false;
        quickState?.OnClosed();
        quickInterface?.SetState(null);
        SoundEngine.PlaySound(SoundID.MenuClose);
    }

    private void ToggleAiPlanner()
    {
        if (isAiOpen)
            CloseAiPlanner();
        else
            OpenAiPlanner(null);
    }

    private void OpenAiPlannerForNode(PlannerNode? node)
    {
        OpenAiPlanner(node);
    }

    private void OpenAiPlanner(PlannerNode? focusedNode = null)
    {
        if (!AdventureChat.Settings.AiEnabled || aiState is null || aiInterface is null)
            return;
        if (boundFacade is null && WikiFacade.Instance is { } ready)
            HandleFacadeReady(ready);

        mainState?.BlurSearch();
        aiState.SetFocusedNode(focusedNode);
        isAiOpen = true;
        aiInterface.SetState(aiState);
        aiState.OnOpened();
        SoundEngine.PlaySound(SoundID.MenuOpen);
    }

    private void CloseAiPlanner()
    {
        if (!isAiOpen)
            return;
        WikiHover.Clear();pointerCapture=null;isAiOpen = false;
        aiState?.OnClosed();
        aiInterface?.SetState(null);
        SoundEngine.PlaySound(SoundID.MenuClose);
    }

    private void HandleJumpToPlannerFromAi()
    {
        CloseAiPlanner();
        if (!isOpen)
            OpenWiki(autoFocusSearch: false);
        mainState?.FocusPlannerAndFit();
    }

    private void HandleJumpToTodoFromAi()
    {
        CloseAiPlanner();
        OpenQuickSearch();
    }

    internal static bool ShiftDown=>Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift);

    private void PlannerKeyword(WikiLinkTarget target)
    {
        if(WikiInteraction.Keyword(true,ShiftDown)==KeywordAction.Encyclopedia){HandleOpenFullFromQuick(target);return;}
        if(boundFacade?.Repository.ResolveLink(target)==null)return;
        CloseAiPlanner();mainState?.PlaceKeyword(target);
    }
    private void WorkspaceKeyword(WikiLinkTarget target)
    {
        if(WikiInteraction.Keyword(false,ShiftDown)==KeywordAction.Encyclopedia){HandleOpenFullFromQuick(target);return;}
        if(quickState==null || quickInterface==null || boundFacade?.Repository.ResolveLink(target) is not {} entry)return;
        mainState?.BlurSearch();WikiHover.Clear();pointerCapture=null;
        isQuickOpen=true;quickInterface.SetState(quickState);quickState.OpenPreview(entry);
    }

    private void HandleOpenFullFromQuick(WikiLinkTarget target)
    {
        CloseAiPlanner();CloseQuickSearch();
        if(!isOpen)OpenWiki(autoFocusSearch: false);
        mainState?.SwitchTab(WikiMainUIState.MainTab.Wiki);
        mainState?.NavigateTo(target);
    }

    private void HandleInspectRequested(ContextResolveResult result)=>HandleOpenFullFromQuick(result.Target);

    private void HandleOpenWikiFromHud(WikiLinkTarget target)=>WorkspaceKeyword(target);

    private void HandleOpenTodoTabFromHud()
    {
        CloseQuickSearch();
        if (!isOpen)
            OpenWiki(autoFocusSearch: false);
        mainState?.SwitchTab(WikiMainUIState.MainTab.Todo);
    }

    internal void ChooseRecipe(WikiRecipe recipe, bool toTodo,string? signature=null,int goalCount=1)
    {
        if (boundFacade == null || mainState == null) return;
        try
        {
            if(toTodo && signature!=null && new RecipeTree(boundFacade.Repository,GoalEntities.Item(boundFacade.Repository,recipe.ResultId),recipe,goalCount).Signature!=signature)
                throw new InvalidOperationException(WikiUi.T("这条多级路线已变更，请重新核验。","This route changed. Check it again."));
            if (toTodo)
            {
                var task=boundFacade.TrackRecipe(recipe,goalCount);
                HandleOpenTodoTabFromHud();
                mainState.ShowStatusMessage(WikiUi.Format("已追踪「{0}」及 {1} 项材料。","Tracking {0} · Materials {1}",task.Title,task.SubTasks.Count));
            }
            else
            {
                StartRecipeBuild(recipe.ResultId,RecipeRoute.Key(recipe),goalCount,signature);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Main.NewText(ex.Message, Color.Orange);
        }
    }

    private readonly WikiInputFilter inputFilter=new();
    private readonly WikiPointerShield pointerShield=new();
    private readonly HashSet<UserInterface> shieldedUis=[];
    private bool HitsWindow(Point p)=>readingNote ||
        isOpen && mainState!=null && (mainState.IsMaximized || mainState.Bounds.Contains(p)) ||
        isQuickOpen && quickState?.Bounds.Contains(p)==true ||
        isAiOpen && aiState?.Bounds.Contains(p)==true ||
        ShouldShowTodoHud() && todoHudState?.Hits(p)==true ||
        ShowCapsule && CapsuleBounds().Contains(p);
    // These vanilla layers handle clicks while drawing, after the trigger sets have
    // already been filtered. DrawSelf runs after tML has applied the layer's UI scale.
    private bool GuardInventoryLayer(On_LegacyGameInterfaceLayer.orig_DrawSelf orig,LegacyGameInterfaceLayer layer)
    {
        if(Main.gameMenu || layer.Name.StartsWith("TerrariaInGameWiki:",StringComparison.Ordinal))return orig(layer);
        bool covered=pointerShield.Active || HitsWindow(Main.MouseScreen.ToPoint());
        if(!covered)return orig(layer);
        // Mouse Text picks up hover state from the world and from earlier mod layers.
        // The wiki renders its own hovered item and native tooltip after this layer.
        if(WikiPointerShield.IsWorldTooltipLayer(layer.Name))return true;
        if(layer.Name.StartsWith("Vanilla:",StringComparison.Ordinal) &&
            !WikiPointerShield.IsGuardedVanillaLayer(layer.Name))return orig(layer);

        int x=Main.mouseX,y=Main.mouseY,px=PlayerInput.MouseX,py=PlayerInput.MouseY;
        bool left=Main.mouseLeft,right=Main.mouseRight,middle=Main.mouseMiddle,x1=Main.mouseXButton1,x2=Main.mouseXButton2;
        bool leftRelease=Main.mouseLeftRelease,rightRelease=Main.mouseRightRelease;
        int wheel=PlayerInput.ScrollWheelDelta,uiWheel=PlayerInput.ScrollWheelDeltaForUI;
        try
        {
            Main.mouseX=Main.mouseY=PlayerInput.MouseX=PlayerInput.MouseY=-10000;
            Main.mouseLeft=Main.mouseRight=Main.mouseMiddle=Main.mouseXButton1=Main.mouseXButton2=false;
            Main.mouseLeftRelease=Main.mouseRightRelease=false;
            PlayerInput.ScrollWheelDelta=PlayerInput.ScrollWheelDeltaForUI=0;
            return orig(layer);
        }
        finally
        {
            Main.mouseX=x;Main.mouseY=y;PlayerInput.MouseX=px;PlayerInput.MouseY=py;
            Main.mouseLeft=left;Main.mouseRight=right;Main.mouseMiddle=middle;Main.mouseXButton1=x1;Main.mouseXButton2=x2;
            Main.mouseLeftRelease=leftRelease;Main.mouseRightRelease=rightRelease;
            PlayerInput.ScrollWheelDelta=wheel;PlayerInput.ScrollWheelDeltaForUI=uiWheel;
        }
    }

    // Independent UI frameworks can run their own hover/click loop before DrawSelf, without
    // a UserInterface. Only redirect real pointer tests at foreign roots, never layout queries.
    private UIElement GuardExternalHitTest(On_UIElement.orig_GetElementAt orig,UIElement root,Vector2 point)
    {
        if(root.Parent==null && !Main.gameMenu && IsWikiOpen && point==Main.MouseScreen &&
            root!=wikiInterface?.CurrentState && root!=quickInterface?.CurrentState &&
            root!=aiInterface?.CurrentState && root!=todoHudInterface?.CurrentState &&
            (pointerShield.Captured || HitsWindow(point.ToPoint())))
            return orig(root,new Vector2(-10000,-10000));
        return orig(root,point);
    }

    private void GuardOtherInterface(On_UserInterface.orig_Update orig,UserInterface other,GameTime time)
    {
        if(!pointerShield.Active || other==wikiInterface || other==quickInterface || other==aiInterface || other==todoHudInterface)
        {shieldedUis.Remove(other);orig(other,time);return;}
        if(shieldedUis.Add(other))other.ResetLasts();
        int x=Main.mouseX,y=Main.mouseY,px=PlayerInput.MouseX,py=PlayerInput.MouseY;
        bool left=Main.mouseLeft,right=Main.mouseRight,middle=Main.mouseMiddle,x1=Main.mouseXButton1,x2=Main.mouseXButton2;
        int wheel=PlayerInput.ScrollWheelDeltaForUI;
        try
        {
            Main.mouseLeft=Main.mouseRight=Main.mouseMiddle=Main.mouseXButton1=Main.mouseXButton2=false;
            PlayerInput.ScrollWheelDeltaForUI=0;
            Main.mouseX=Main.mouseY=PlayerInput.MouseX=PlayerInput.MouseY=-10000;
            orig(other,time);
        }
        finally
        {
            Main.mouseLeft=left;Main.mouseRight=right;Main.mouseMiddle=middle;Main.mouseXButton1=x1;Main.mouseXButton2=x2;
            Main.mouseX=x;Main.mouseY=y;PlayerInput.MouseX=px;PlayerInput.MouseY=py;
            PlayerInput.ScrollWheelDeltaForUI=wheel;
        }
    }
    private bool OverWiki()
    {
        // Trigger processing sees unscaled mouse coordinates. Bounds use UI pixels.
        float scale=Math.Max(0.01f,Main.UIScale);
        return HitsWindow(new Point((int)(PlayerInput.MouseX/scale),(int)(PlayerInput.MouseY/scale)));
    }
    // HoverItem can still describe the previous frame. Do not use the
    // general mouseInterface flag here: inspecting an inventory slot is valid.
    internal bool BlocksWorldInspect=>pointerShield.Captured || OverWiki();

    private void FilterWorldInput()
    {
        bool hit=OverWiki();
        bool pressed=Main.mouseLeft || Main.mouseRight || Main.mouseMiddle || Main.mouseXButton1 || Main.mouseXButton2;
        // A press that started on a panel stays owned by it through drag, close and
        // release. The next independent press outside a window is normal game input.
        bool shielded=pointerShield.Update(hit,pressed);
        if(pressed && !shielded && WikiTextField.Active!=null)
            WikiTextField.Active.Blur();
        bool typing=IsWikiOpen && WikiTextField.Active!=null;
        var keys=PlayerInput.Triggers;
        inputFilter.Apply(keys.Current.KeyStatus,keys.JustPressed.KeyStatus,keys.JustReleased.KeyStatus,keys.Old.KeyStatus,shielded,typing);
        if(!shielded)shieldedUis.Clear();
        if(shielded)
        {
            Main.LocalPlayer.mouseInterface=true;
            PlayerInput.LockVanillaMouseScroll("TerrariaInGameWiki: Window");
        }
    }
    public override void PostUpdateInput()
    {
        if (Main.dedServ || Main.gameMenu)
            return;

        if(WikiTextField.Active is {} field)
        {
            UIElement owner=field;
            while(owner.Parent!=null)owner=owner.Parent;
            if(owner==wikiInterface?.CurrentState || owner==quickInterface?.CurrentState || owner==aiInterface?.CurrentState)
                field.ClaimTextInput();
            else field.Blur();
        }
        FilterWorldInput();
        if (suppressInventoryFrames > 0)
        {
            suppressInventoryFrames--;
            PlayerInput.Triggers.JustPressed.Inventory = false;
            PlayerInput.Triggers.Current.Inventory = false;
            PlayerInput.Triggers.JustReleased.Inventory = false;
            Main.playerInventory = savedPlayerInventory;
            Main.ingameOptionsWindow = savedOptionsWindow;
        }

        if (!IsWikiOpen)
        {
            prevEscDown = Keyboard.GetState().IsKeyDown(Keys.Escape);
            return;
        }

        KeyboardState kb = Keyboard.GetState();
        bool escDown = kb.IsKeyDown(Keys.Escape);
        bool escTriggered = (escDown && !prevEscDown) || PlayerInput.Triggers.JustPressed.Inventory;
        prevEscDown = escDown;

        if (escTriggered)
        {
            // Swallow vanilla Esc/Inventory trigger completely so Terraria NEVER opens backpack or options menu!
            savedPlayerInventory = Main.playerInventory;
            savedOptionsWindow = Main.ingameOptionsWindow;
            suppressInventoryFrames = 3;
            PlayerInput.Triggers.JustPressed.Inventory = false;
            PlayerInput.Triggers.Current.Inventory = false;
            PlayerInput.Triggers.Old.Inventory = true;
            if(WikiTextField.Active?.ImeOwnsKeys==true)return;
            Main.clrInput();
            HandleLayeredEscapeClose();
        }
    }

    private void HandleLayeredEscapeClose()
    {
        if(recipeBuild!=null){CancelRecipeBuild();return;}
        if(AdventureChatView.CancelQuestion())return;
        if(readingNote){readingNote=false;return;}
        if(WikiTextField.Active is {} input){input.CancelEditing();return;}
        if (isAiOpen)
        {
            CloseAiPlanner();
            return;
        }
        if (isQuickOpen)
        {
            if(quickState?.BackFromEntry()==true)return;
            CloseQuickSearch();
            return;
        }
        if (isOpen)
        {
            if (mainState?.TryCancelTransientMode() == true)
                return;
            CloseWiki();
        }
    }

    private void HandleEntryNavigated(WikiEntry entry)
    {
        mainState?.ShowEntry(entry);
    }

    private bool ShouldShowTodoHud()
    {
        return !Main.dedServ
            && !Main.gameMenu
            && !Main.inFancyUI
            && !isOpen
            && !isQuickOpen
            && !isAiOpen
            && boundFacade is not null
            && ModContent.GetInstance<WikiClientConfig>().ShowTodoHud;
    }

    public override void UpdateUI(GameTime gameTime)
    {
        lastUpdateTime = gameTime;
        if (Main.dedServ || Main.gameMenu)
            return;

        UiLanguageSession.Poll();
        // Some buttons are initialized only once. Recreate them between visits, never during edits.
        if(viewLanguage!=UiLanguageSession.Revision && !IsWikiOpen && recipeBuild==null && !AdventureChat.Working)
        {
            var trail=mainState?.AgentTrailView.CaptureAgentTrail(agentEpoch);
            ReleaseViews();
            BuildViews();
            if(WikiFacade.Instance is {} current)
            {
                HandleFacadeReady(current);
                if(trail is {Nodes.Count:>0} && trail.Nodes.All(n=>current.Repository.GetById(n.EntryId)!=null))
                    mainState?.AgentTrailView.RestoreAgentTrail(trail);
            }
        }

        if (boundFacade is null && WikiFacade.Instance is { } ready)
            HandleFacadeReady(ready);

        if(refreshWorld && boundFacade!=null){AdventureChat.Refresh();refreshWorld=string.IsNullOrWhiteSpace(AdventureChat.Snapshot?.WorldKey);}
        var observed=CaptureAgentPage();if(observed.Page is not ("ai" or "quick_ai" or "portable_ai" or "planner_popup"))lastNonChatPage=observed;
        ObserveFullVisit();WikiTextField.Active?.DeliverSubmit();
        AdventureChat.Pump();
        if(recipeBuild!=null)
        {
            Main.LocalPlayer.mouseInterface=true;
            PumpRecipeBuild();
            return;
        }
        if(readingNote)
        {
            UpdateFieldNote();
            return;
        }
        UpdateCapsule();
        if(ShouldShowTodoHud())todoHudInterface?.Update(gameTime);

        if (!IsWikiOpen)
            return;

        if (suppressInventoryFrames > 0)
        {
            Main.playerInventory = savedPlayerInventory;
            Main.ingameOptionsWindow = savedOptionsWindow;
        }

        if(isAiOpen && (!AdventureChat.Settings.AiEnabled || mainState?.ShowsPlanner!=true))CloseAiPlanner();
        var active=ActiveInterface();
        if((Main.mouseLeft || Main.mouseRight) && pointerCapture==null && HitsWindow(Main.MouseScreen.ToPoint()))
        {
            pointerCapture=active;
            if(WikiTextField.Active is {} focused)
            {
                UIElement? owner=focused;while(owner?.Parent!=null)owner=owner.Parent;
                if(owner!=active?.CurrentState)focused.Blur();
            }
        }
        (pointerCapture??active)?.Update(gameTime);
        ObserveFullVisit();
        if(!Main.mouseLeft && !Main.mouseRight)pointerCapture=null;

        if ((isOpen || isQuickOpen || isAiOpen) &&
            Main.netMode == NetmodeID.SinglePlayer &&
            ModContent.GetInstance<WikiClientConfig>().AutoPauseInSingleplayer)
        {
            Main.gamePaused = true;
        }
    }

    private UserInterface? pointerCapture;
    private bool capsuleDown;
    private bool refreshWorld;
    public override void OnWorldLoad()
    {
        if(!Main.dedServ)UiLanguageSession.FollowGame();
        refreshWorld=true;
    }
    private UserInterface? ActiveInterface()=>isAiOpen && aiState!=null &&
        (aiState.CapturesMouse || aiState.Bounds.Contains(Main.MouseScreen.ToPoint()))?aiInterface:
        isQuickOpen?quickInterface:isOpen?wikiInterface:ShouldShowTodoHud()?todoHudInterface:null;
    private bool ShowCapsule=>!Main.inFancyUI && AdventureChat.Settings.AiEnabled && (AdventureChat.Working || AdventureChat.ShowUntil>DateTimeOffset.UtcNow)
        && !isAiOpen && !(isOpen && (mainState?.ShowsChat==true || mainState?.ShowsQuickAi==true)) && !(isQuickOpen && quickState?.ShowsAi==true);
    private static Rectangle CapsuleBounds()=>new(12,Math.Max(4,Main.screenHeight-68),212,30);
    private void UpdateCapsule()
    {
        bool pressed=Main.mouseLeft && !capsuleDown;capsuleDown=Main.mouseLeft;
        if(!ShowCapsule || !CapsuleBounds().Contains(Main.MouseScreen.ToPoint()))return;
        Main.LocalPlayer.mouseInterface=true;
        if(!pressed || FullWait>0)return;
        if(AdventureChat.Mode==AiChatMode.MinimalL){if(!isQuickOpen)OpenQuickSearch();quickState?.OpenAi();}
        else if(AdventureChat.Mode==AiChatMode.PlannerPopup){if(!isOpen)OpenWiki(false);mainState?.SwitchTab(WikiMainUIState.MainTab.Planner);OpenAiPlanner();}
        else {if(!isOpen)OpenWiki(false);mainState?.SwitchTab(WikiMainUIState.MainTab.Ai);}
    }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if(Main.dedServ || Main.gameMenu)return;
        WikiHover.Clear();WikiHover.Active=(pointerCapture??ActiveInterface())?.CurrentState;
        // Vanilla's chat draw reconciles the IME enabled state even when player chat is closed.
        // A nonmodal wiki input can still own the keyboard while the pointer is over another UI.
        if(WikiTextField.Active!=null)
        {
            int chatLayer=layers.FindIndex(l=>l.Name=="Vanilla: Player Chat");
            if(chatLayer>=0)layers.Insert(chatLayer,new LegacyGameInterfaceLayer("TerrariaInGameWiki: Text Input",
                ()=>{WikiTextField.Active?.ClaimTextInput();return true;},InterfaceScaleType.UI));
        }
        int mouseText=layers.FindIndex(l=>l.Name=="Vanilla: Mouse Text");
        if(stopTracking>Environment.TickCount64 || (boundFacade?.Field.Book.Value.Goal!=null && WikiButtonsUI.Has(WikiButton.FieldGuide)))
            layers.Insert(mouseText<0?layers.Count:mouseText,new LegacyGameInterfaceLayer("TerrariaInGameWiki: Field guide",DrawFieldHud,InterfaceScaleType.UI));
        if(ShouldShowTodoHud())layers.Insert(mouseText<0?layers.Count:mouseText,Layer("Todo HUD",todoHudInterface));
        int cursor=layers.FindIndex(l=>l.Name=="Vanilla: Cursor");
        if(cursor<0)cursor=layers.Count;
        if(isOpen)layers.Insert(cursor++,Layer("Main Panel",wikiInterface));
        if(isQuickOpen)layers.Insert(cursor++,Layer("Quick Search",quickInterface));
        if(isAiOpen)layers.Insert(cursor++,Layer("AI Planner",aiInterface));
        if(readingNote)
        {
            layers.Insert(cursor,new LegacyGameInterfaceLayer("TerrariaInGameWiki: Field Note",()=>{
                FieldNoteArt.Draw(Main.spriteBatch,Main.MouseScreen.ToPoint());
                return true;
            },InterfaceScaleType.UI));
            return;
        }
        if(!isOpen && !isQuickOpen && !isAiOpen && !ShouldShowTodoHud() && !ShowCapsule)return;
        layers.Insert(cursor,new LegacyGameInterfaceLayer("TerrariaInGameWiki: Activity and Tooltip",()=>{
            if(ShowCapsule)
            {
                var rect=CapsuleBounds();
                long wait=FullWait;
                VanillaWikiTheme.DrawVanillaBox(Main.spriteBatch,rect,VanillaWikiTheme.WindowBg,wait>0?VanillaWikiTheme.WindowBorder:VanillaWikiTheme.AccentGold);
                string text=wait>0?WikiUi.Format("完整 AI · {0} 后解锁","Full AI · Available in {0}",AiVisitLimit.Countdown(wait)):AdventureChat.Working?"✦ "+AdventureChat.Status:AdventureChat.Notice+WikiUi.T("（点击查看）"," (click to view)");
                float fade=AdventureChat.Working?1:Math.Clamp((float)(AdventureChat.ShowUntil-DateTimeOffset.UtcNow).TotalSeconds,0,1);
                VanillaWikiTheme.DrawCenteredButtonText(Main.spriteBatch,text,rect,(wait>0?VanillaWikiTheme.TextMuted:VanillaWikiTheme.AccentGold)*fade,0.72f);
            }
            if(recipeBuild!=null){DrawRecipeBuild(Main.spriteBatch);return true;}
            WikiHover.Draw();WikiTextField.Active?.DrawCandidates();return true;
        },InterfaceScaleType.UI));
    }
    private GameInterfaceLayer Layer(string name,UserInterface? ui)=>new LegacyGameInterfaceLayer("TerrariaInGameWiki: "+name,()=>{
        if(ui?.CurrentState!=null && lastUpdateTime!=null)
        {
            float previous=VanillaWikiTheme.SurfaceAlpha;
            try
            {
                if(ui!=todoHudInterface)VanillaWikiTheme.SurfaceAlpha=Math.Clamp(ModContent.GetInstance<WikiClientConfig>().WikiBackgroundOpacity,0,100)/100f;
                ui.Draw(Main.spriteBatch,lastUpdateTime);
            }
            finally{VanillaWikiTheme.SurfaceAlpha=previous;}
        }
        return true;
    },InterfaceScaleType.UI);
}
