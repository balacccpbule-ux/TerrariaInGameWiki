using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.UI;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal sealed class TodoManagerView : UIElement
{
    private readonly Action<WikiLinkTarget> onNavigateToWiki;
    private readonly Action<string> onStatusMessage;
    private readonly Action<TodoTask>? onConvertToPlanner;

    private WikiFacade? facade;
    private bool hideCompleted;
    private SmartGoalPickerOverlay? goalPicker;

    private VanillaSearchInput newTaskInput = null!;
    private SimpleBarButton addButton = null!;
    private SimpleBarButton hudButton = null!;
    private SimpleBarButton hideDoneButton = null!;
    private StageQuickAddStrip stageQuickStrip = null!;
    private SmoothScrollList taskList = null!;
    private UIScrollbar taskScrollbar = null!;
    private float lastListWidth = -1f;

    public bool IsAnyInputFocused => newTaskInput?.Focused == true || goalPicker?.IsInputFocused == true;

    public bool TryCancelTransientMode()
    {
        if (goalPicker is not null)
        {
            CloseGoalPicker();
            return true;
        }
        return false;
    }

    public TodoManagerView(Action<WikiLinkTarget> onNavigateToWiki, Action<string> onStatusMessage, Action<TodoTask>? onConvertToPlanner = null)
    {
        this.onNavigateToWiki = onNavigateToWiki;
        this.onStatusMessage = onStatusMessage;
        this.onConvertToPlanner = onConvertToPlanner;
        BuildLayout();
    }

    private void BuildLayout()
    {
        newTaskInput = new VanillaSearchInput
        {
            Placeholder = WikiUi.T("输入自定义任务（如：修建肉山跑道 / 刷日食），回车添加...","Type a task and press Enter...")
        };
        newTaskInput.Left.Set(12f, 0f);
        newTaskInput.Top.Set(10f, 0f);
        newTaskInput.OnSubmitted += _ => SubmitNewTask();
        Append(newTaskInput);

        addButton = new SimpleBarButton(WikiUi.T("+ 添加任务","+ Task"), SubmitNewTask);
        addButton.Top.Set(10f, 0f);
        addButton.Width.Set(96f, 0f);
        addButton.Height.Set(34f, 0f);
        Append(addButton);

        hideDoneButton = new SimpleBarButton(WikiUi.T("隐藏已完成","Hide done"), () =>
        {
            hideCompleted = !hideCompleted;
            hideDoneButton.Highlighted = hideCompleted;
            hideDoneButton.Label = hideCompleted ? WikiUi.T("显示已完成","Show done") : WikiUi.T("隐藏已完成","Hide done");
            RebuildTasks();
            SoundEngine.PlaySound(SoundID.MenuTick);
        });
        hideDoneButton.Top.Set(10f, 0f);
        hideDoneButton.Width.Set(96f, 0f);
        hideDoneButton.Height.Set(34f, 0f);
        Append(hideDoneButton);

        hudButton=new SimpleBarButton("",()=>{
            onStatusMessage(WikiSettingsView.ToggleTaskHud());
            SyncHudButton();
        });
        hudButton.Top.Set(10f,0f);
        hudButton.Width.Set(96f,0f);
        hudButton.Height.Set(34f,0f);
        Append(hudButton);
        SyncHudButton();

        stageQuickStrip = new StageQuickAddStrip(hit =>
        {
            if (facade is null) return;
            WikiEntry? entry = facade.Repository.GetById(hit.EntryId);
            bool recipe=RecipeRoute.Default(entry?.RuntimeData?.Item)!=null;
            if(entry!=null && facade.HasEntryPin(entry,recipe))
            {
                onStatusMessage(WikiUi.Format("已在追踪「{0}」，可前往待办查看。","Already tracking {0}. See Todo for progress.",entry.Title));
                return;
            }
            if (entry?.RuntimeData?.Npc is NpcRuntimeInfo npc)
                facade.Todos.AddBossTask(npc.NpcId, pinToHud: true);
            else if (entry?.RuntimeData?.Item is ItemRuntimeInfo item)
                facade.Todos.AddItemTask(item.ItemId, 1, expandRecipeIngredients: recipe, pinToHud: true);
            else
                facade.Todos.AddCustomTask(hit.Title, "", new WikiLinkTarget(EntryId: hit.EntryId), hit.PrimaryIcon, pinToHud: true);
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(WikiUi.Format("已从当前时期推荐加入边角待办：{0}","Pinned from stage suggestions: {0}",hit.Title));
        });
        stageQuickStrip.Left.Set(12f, 0f);
        stageQuickStrip.Top.Set(50f, 0f);
        stageQuickStrip.Height.Set(32f, 0f);
        Append(stageQuickStrip);

        taskList = new SmoothScrollList();
        taskList.Left.Set(12f, 0f);
        taskList.Top.Set(88f, 0f);
        taskList.ListPadding = 8f;
        Append(taskList);

        taskScrollbar = new UIScrollbar();
        taskScrollbar.Top.Set(90f, 0f);
        taskScrollbar.Width.Set(20f, 0f);
        taskList.SetScrollbar(taskScrollbar);
        Append(taskScrollbar);
    }

    public void BindFacade(WikiFacade wikiFacade)
    {
        if (facade is not null)
            facade.Todos.Changed -= RebuildTasks;
        facade = wikiFacade;
        facade.Todos.Changed += RebuildTasks;
        RebuildTasks();
    }

    public void Unbind()
    {
        CloseGoalPicker();
        if (facade is not null)
            facade.Todos.Changed -= RebuildTasks;
        facade = null;
        newTaskInput?.Blur();
    }

    public void BlurInput()
    {
        newTaskInput?.Blur();
        goalPicker?.BlurInput();
    }

    private void CloseGoalPicker()
    {
        if (goalPicker is not null)
        {
            goalPicker.BlurInput();
            goalPicker.Remove();
            goalPicker = null;
        }
    }

    private void PositionGoalPicker()
    {
        if (goalPicker is null) return;
        float pw = Math.Min(480f, Math.Max(280f, Width.Pixels - 36f));
        float ph = Math.Min(390f, Math.Max(220f, Height.Pixels - 36f));
        goalPicker.Width.Set(pw, 0f);
        goalPicker.Height.Set(ph, 0f);
        goalPicker.Left.Set((Width.Pixels - pw) * 0.5f, 0f);
        goalPicker.Top.Set(Math.Max(16f, (Height.Pixels - ph) * 0.42f), 0f);
        goalPicker.Recalculate();
    }

    private WikiEntry? ResolveGoalEntry(TodoGoal goal)
    {
        if (facade is null) return null;
        if (goal.LinkTarget is { } lt && facade.Repository.ResolveLink(lt) is { } byLink) return byLink;
        if (goal.TargetItemId is int itemId && facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: itemId)) is { } byItem) return byItem;
        if (goal.TargetNpcId is int npcId && facade.Repository.ResolveLink(new WikiLinkTarget(NpcId: npcId)) is { } byNpc) return byNpc;
        return null;
    }

    private void OpenGoalPicker(string header, WikiEntry? parentContext, Action<SmartGoalSelection> onPick, string? selectedRecipe=null)
    {
        if (facade is null) return;
        CloseGoalPicker();
        newTaskInput.Blur();
        goalPicker = new SmartGoalPickerOverlay(
            facade,
            header,
            parentContext,
            sel =>
            {
                CloseGoalPicker();
                onPick(sel);
                SoundEngine.PlaySound(SoundID.MenuTick);
            },
            CloseGoalPicker, selectedRecipe);
        Append(goalPicker);
        PositionGoalPicker();
        goalPicker.FocusInput();
    }

    public void UpdateSize(float width, float height)
    {
        Width.Set(width, 0f);
        Height.Set(height, 0f);

        float inputW = Math.Max(90f, width - 334f);
        newTaskInput.Width.Set(inputW, 0f);
        addButton.Left.Set(18f + inputW, 0f);
        hideDoneButton.Left.Set(120f + inputW, 0f);
        hudButton.Left.Set(222f+inputW,0f);

        float listW = Math.Max(260f, width - 48f);
        float listH = Math.Max(140f, height - 96f);
        stageQuickStrip.Width.Set(width - 24f, 0f);
        taskList.Width.Set(listW, 0f);
        taskList.Height.Set(listH, 0f);
        taskScrollbar.Left.Set(width - 28f, 0f);
        taskScrollbar.Height.Set(listH - 4f, 0f);

        PositionGoalPicker();
        Recalculate();
        if (Math.Abs(listW - lastListWidth) > 2f)
            ReflowTasks();
    }

    private void SubmitNewTask()
    {
        if (facade is null)
            return;
        string text = newTaskInput.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            OpenGoalPicker(WikiUi.T("+ 智能添加待办任务（关联推荐 / 自动补全）","+ Add a task with suggestions"), null, sel =>
            {
                if (sel.NpcId is int npcId)
                    facade.Todos.AddBossTask(npcId, pinToHud: true);
                else if (sel.ItemId is int itemId)
                    facade.Todos.AddItemTask(itemId, sel.Count, expandRecipeIngredients: false, pinToHud: true);
                else
                    facade.Todos.AddCustomTask(sel.Title, "", sel.Entry is not null ? new WikiLinkTarget(EntryId: sel.Entry.Id) : null, sel.Entry?.PrimaryIcon, pinToHud: true);
                onStatusMessage(WikiUi.T($"已添加待办并置顶到 HUD：{sel.Title}{(sel.Count > 1 ? $" ×{sel.Count}" : "")}",$"Task pinned: {sel.Title}{(sel.Count > 1 ? $" ×{sel.Count}" : "")}"));
            });
            return;
        }

        // Auto-match exact item/boss title if found
        // Use the same item-first tie-break as the encyclopedia. A page or tile
        // with the same name must not turn a craft target into a reading task.
        var hit=facade.SearchIndex.BrowseForPlayer(text,WikiBrowseCategory.All).Hits
            .FirstOrDefault(row=>!row.Suggested && string.Equals(row.Title,text,StringComparison.OrdinalIgnoreCase));
        if (hit is not null && facade.Repository.GetById(hit.EntryId) is { } matched)
        {
            if (matched.RuntimeData?.Npc is { } npc)
                facade.Todos.AddBossTask(npc.NpcId, pinToHud: true);
            else if (matched.RuntimeData?.Item is { } item)
                facade.Todos.AddItemTask(item.ItemId, 1, expandRecipeIngredients: false, pinToHud: true);
            else
                facade.Todos.AddCustomTask(matched.Title, "", new WikiLinkTarget(EntryId: matched.Id), matched.PrimaryIcon, pinToHud: true);
        }
        else
        {
            facade.Todos.AddCustomTask(text, pinToHud: true);
        }

        onStatusMessage(WikiUi.Format("已添加待办并置顶到边角 HUD：{0}","Task pinned: {0}",text));
        newTaskInput.SetText("", notify: false);
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void SyncHudButton()
    {
        bool visible=ModContent.GetInstance<WikiClientConfig>().ShowTodoHud;
        hudButton.Highlighted=visible;
        hudButton.Label=visible?WikiUi.T("边角待办 开","HUD on"):WikiUi.T("边角待办 关","HUD off");
    }

    public void RebuildTasks()
    {
        SyncHudButton();
        if (facade is null)
            return;

        stageQuickStrip?.SetPicks(facade.GetCurrentStageRecommendations(8),hit=>
            facade.Repository.GetById(hit.EntryId) is {} entry && facade.HasEntryPin(entry,RecipeRoute.Default(entry.RuntimeData?.Item)!=null));
        taskList.Clear();
        IReadOnlyList<TodoTask> tasks = facade.Todos.GetTasks();
        int shown = 0;

        foreach (TodoTask task in tasks)
        {
            if (hideCompleted && task.IsCompleted)
                continue;
            shown++;
            TodoTask captured = task;
            taskList.Add(new TodoTaskCard(
                captured,
                facade.Todos,
                onNavigate: target => onNavigateToWiki(target),
                onStartAddSubTask: parentSub =>
                {
                    WikiEntry? ctx = parentSub is not null ? ResolveGoalEntry(parentSub) : ResolveGoalEntry(captured);
                    string parentLabel = parentSub is not null ? parentSub.Title : captured.Title;
                    OpenGoalPicker(WikiUi.Format("为「{0}」添加子项（智能推荐 / 补全）","Add a subtask to {0}",parentLabel), ctx, sel =>
                    {
                        facade.Todos.AddNestedSubTask(captured.Id, parentSub?.Id, sel.Title, sel.ItemId, sel.Count, sel.NpcId);
                        onStatusMessage(WikiUi.T($"已为「{parentLabel}」添加子项：{sel.Title}{(sel.Count > 1 ? $" ×{sel.Count}" : "")}",$"Added to {parentLabel}: {sel.Title}{(sel.Count > 1 ? $" ×{sel.Count}" : "")}"));
                    }, parentSub is null ? captured.SelectedRecipe : parentSub.SelectedRecipe);
                },
                onConvertToPlanner: onConvertToPlanner is not null ? () => onConvertToPlanner(captured) : null,
                onMessage: onStatusMessage));
        }

        if (shown == 0)
        {
            var empty = new VanillaCalloutElement(
                new CalloutBlock(
                    CalloutKind.Tip,
                    WikiUi.T("还没有待办任务","No tasks yet"),
                    [new ParagraphBlock([
                        new TextInline(WikiUi.T("你可以在上方输入自定义任务，或者在任意百科词条页点击「+ 待办 / + 追踪配方」，也能从「时期推荐」或「规划板」一键送入这里。\n","Type a task above, track a recipe from the wiki or add goals from the planner or guide.\n")),
                        new TextInline(WikiUi.T("提示：材料进度按背包+猪猪+保险箱+护卫熔炉+虚空袋实时盘点（防反复丢弃误判），达标仅亮绿提示，永远由你手动勾选完成。魔法存储等工作区库存可在时期推荐查看。","Inventory includes your backpack and personal storage. Green means ready. Check tasks off manually. See the guide for workshop and Magic Storage counts."), HexColor: "#A4B3D6")
                    ])]),
                onNavigateToWiki,
                ReflowTasks);
            taskList.Add(empty);
        }

        lastListWidth = -1f;
        ReflowTasks();
    }

    private void ReflowTasks()
    {
        float availW = Math.Max(240f, Width.Pixels - 52f);
        lastListWidth = availW;
        foreach (UIElement el in taskList)
        {
            if (el is IReflowableElement r)
                r.Reflow(availW);
        }
        taskList.Recalculate();
    }

    private sealed class TodoTaskCard : UIElement, IReflowableElement
    {
        private readonly TodoTask task;
        private readonly ITodoService service;
        private readonly Action<WikiLinkTarget> onNavigate;
        private readonly NativeIconSlot? iconSlot;
        private string[] titleLines=[];
        private readonly List<SubTaskRow> subRows = [];
        private readonly SimpleBarButton? fold;

        private readonly SimpleBarButton checkBtn;
        private readonly SimpleBarButton pinBtn;
        private readonly SimpleBarButton? syncBtn;
        private readonly SimpleBarButton? toPlannerBtn;
        private readonly SimpleBarButton upBtn;
        private readonly SimpleBarButton downBtn;
        private readonly SimpleBarButton addSubBtn;
        private readonly SimpleBarButton delBtn;

        public TodoTaskCard(TodoTask task, ITodoService service, Action<WikiLinkTarget> onNavigate, Action<TodoSubTask?> onStartAddSubTask, Action? onConvertToPlanner, Action<string> onMessage)
        {
            this.task = task;
            this.service = service;
            this.onNavigate = onNavigate;

            checkBtn = new SimpleBarButton(task.IsCompleted ? "✓" : WikiUi.T("待","To do"), () =>
            {
                service.ToggleTaskCompleted(task.Id);
                SoundEngine.PlaySound(SoundID.MenuTick);
            }) { Highlighted = task.IsCompleted };
            Append(checkBtn);

            if (task.Icon is not null && task.Icon.Kind != WikiIconKind.None)
            {
                iconSlot = new NativeIconSlot(task.Icon, 32f, goldenFrame: task.IsCompleted, fallbackTooltip: task.Title, onActivated: () =>
                {
                    if (task.LinkTarget is not null)
                        onNavigate(task.LinkTarget);
                });
                Append(iconSlot);
            }

            pinBtn = new SimpleBarButton(task.PinnedToHud ? WikiUi.T("已置顶","Pinned") : WikiUi.T("置顶", "Pin"), () =>
            {
                bool next = !task.PinnedToHud;
                service.SetPinned(task.Id, next);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onMessage(next
                    ? WikiUi.T($"已置顶到边角 HUD：{task.Title}", $"Pinned to HUD: {task.Title}")
                    : WikiUi.T($"已取消 HUD 置顶：{task.Title}", $"Unpinned from HUD: {task.Title}"));
            }) { Highlighted = task.PinnedToHud };
            Append(pinBtn);

            if (WikiMultiplayerSync.CanOfferShare)
            {
                syncBtn = new SimpleBarButton(WikiUi.T("⇄同步", "⇄Sync"), () =>
                {
                    string result = WikiMultiplayerSync.BroadcastTodo(task);
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    onMessage(result);
                });
                Append(syncBtn);
            }

            if (onConvertToPlanner is not null)
            {
                toPlannerBtn = new SimpleBarButton(WikiUi.T("↗规划", "↗Plan"), () =>
                {
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    onConvertToPlanner();
                });
                Append(toPlannerBtn);
            }

            upBtn = new SimpleBarButton("↑", () => { service.MoveTask(task.Id, -1); SoundEngine.PlaySound(SoundID.MenuTick); });
            downBtn = new SimpleBarButton("↓", () => { service.MoveTask(task.Id, 1); SoundEngine.PlaySound(SoundID.MenuTick); });
            addSubBtn = new SimpleBarButton(WikiUi.T("+子项", "+Sub"), () => onStartAddSubTask(null));
            delBtn = new SimpleBarButton("×", () => { service.RemoveTask(task.Id); SoundEngine.PlaySound(SoundID.MenuTick); });
            Append(upBtn);
            Append(downBtn);
            Append(addSubBtn);
            Append(delBtn);

            if(task.SubTasks.Count>0){fold=new SimpleBarButton(task.IsCollapsed?"+":"-",()=>service.ToggleTaskCollapsed(task.Id));Append(fold);}
            foreach (var visible in TodoTreeRow.Visible(task).Skip(1))
            {
                TodoSubTask subGoal = (TodoSubTask)visible.Goal;
                var row = new SubTaskRow(task.Id, subGoal, service, onNavigate, () => onStartAddSubTask(subGoal), visible.HasChildren);
                subRows.Add(row);
                Append(row);
            }
        }

        public float Reflow(float availableWidth)
        {
            if(fold!=null){fold.Left.Set(3,0);fold.Top.Set(9,0);fold.Width.Set(22,0);fold.Height.Set(26,0);}
            checkBtn.Left.Set(28f, 0f); checkBtn.Top.Set(9f, 0f); checkBtn.Width.Set(26f, 0f); checkBtn.Height.Set(26f, 0f);
            if (iconSlot is not null)
            {
                iconSlot.Left.Set(59f, 0f);
                iconSlot.Top.Set(6f, 0f);
            }

            float rx = availableWidth - 8f;
            delBtn.Width.Set(26f, 0f); delBtn.Height.Set(24f, 0f); rx -= 26f; delBtn.Left.Set(rx, 0f); delBtn.Top.Set(10f, 0f);
            rx -= 4f;
            addSubBtn.Width.Set(48f, 0f); addSubBtn.Height.Set(24f, 0f); rx -= 48f; addSubBtn.Left.Set(rx, 0f); addSubBtn.Top.Set(10f, 0f);
            rx -= 4f;
            if (toPlannerBtn is not null)
            {
                toPlannerBtn.Width.Set(50f, 0f); toPlannerBtn.Height.Set(24f, 0f); rx -= 50f; toPlannerBtn.Left.Set(rx, 0f); toPlannerBtn.Top.Set(10f, 0f);
                rx -= 4f;
            }
            if (syncBtn is not null)
            {
                syncBtn.Width.Set(50f, 0f); syncBtn.Height.Set(24f, 0f); rx -= 50f; syncBtn.Left.Set(rx, 0f); syncBtn.Top.Set(10f, 0f);
                rx -= 4f;
            }
            downBtn.Width.Set(24f, 0f); downBtn.Height.Set(24f, 0f); rx -= 24f; downBtn.Left.Set(rx, 0f); downBtn.Top.Set(10f, 0f);
            rx -= 3f;
            upBtn.Width.Set(24f, 0f); upBtn.Height.Set(24f, 0f); rx -= 24f; upBtn.Left.Set(rx, 0f); upBtn.Top.Set(10f, 0f);
            rx -= 4f;
            pinBtn.Width.Set(54f, 0f); pinBtn.Height.Set(24f, 0f); rx -= 54f; pinBtn.Left.Set(rx, 0f); pinBtn.Top.Set(10f, 0f);

            float titleX=iconSlot!=null?96:60;
            titleLines=AdventureLayout.Wrap(task.Title+(task.IsCompleted?WikiUi.T("（已完成）","(Done)"):""),Math.Max(50,rx-titleX-5),0.84f);
            float headerH=46+Math.Max(0,titleLines.Length-1)*23;
            float y=headerH;
            float subW = Math.Max(140f, availableWidth - 46f);
            foreach (SubTaskRow sub in subRows)
            {
                float indent=Math.Min((sub.Depth-1)*20,Math.Max(0,subW-160));
                float sh = sub.Reflow(subW-indent);
                sub.Left.Set(38f+indent, 0f);
                sub.Top.Set(y, 0f);
                y += sh + 4f;
            }

            float total = subRows.Count > 0 ? y + 4f : headerH;
            Width.Set(availableWidth, 0f);
            Height.Set(total, 0f);
            return total;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            TodoProgressState prog = service.EvaluateProgress(task);

            Color border = task.IsCompleted
                ? new Color(108, 226, 146) * 0.85f
                : (prog.IsReady || prog.BossDefeated ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
            var background=fold!=null?rect:new Rectangle(rect.X+27,rect.Y,rect.Width-27,rect.Height);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, background, VanillaWikiTheme.CardBg, border, VanillaWikiTheme.WindowInnerBorder);

            float titleX = rect.X + (iconSlot is not null ? 96 : 60);
            Color titleCol = task.IsCompleted ? new Color(142, 228, 168) : VanillaWikiTheme.TextPrimary;
            for(int i=0;i<titleLines.Length;i++)VanillaWikiTheme.DrawBorderedText(spriteBatch,titleLines[i],new Vector2(titleX,rect.Y+6+23*i),titleCol,0.84f);
            string status = BuildProgressLabel(task, prog);
            if (!string.IsNullOrEmpty(status))
            {
                Color statusCol = (prog.IsReady || prog.BossDefeated) ? new Color(118, 240, 156) : VanillaWikiTheme.TextMuted;
                VanillaWikiTheme.DrawBorderedText(spriteBatch, status, new Vector2(titleX, rect.Y + 25+Math.Max(0,titleLines.Length-1)*23), statusCol, 0.72f);
            }
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if(evt.Target==this && task.LinkTarget is {} link && evt.MousePosition.Y<GetDimensions().Y+44)onNavigate(link);
        }
        private static string BuildProgressLabel(TodoGoal goal, TodoProgressState prog)
        {
            if (prog.RecipeUnavailable) return WikiUi.T("所选配方已失效，请在词条中重新选择","Recipe unavailable. Select another in the wiki.");
            if(prog.UnconfirmedLabel is {} unknown)return unknown;
            if (goal.MaterialRequirement != null && prog.RequiredCount==0) return WikiUi.T("上级材料已满足","Parent fulfilled");
            if (goal.MaterialRequirement != null) return WikiUi.Format("分配到的材料：{0}/{1}","Materials allocated: {0}/{1}",prog.OwnedCount,prog.RequiredCount);
            if (goal.SelectedRecipe != null) return WikiUi.Format("所选配方 · 成品库存 {0}/{1}","Selected recipe · Product stock {0}/{1}",prog.OwnedCount,prog.RequiredCount);
            if (goal.TargetNpcId.HasValue)
                return prog.BossDefeated ? WikiUi.T("世界已击败 ✓（可手动勾选完成）","Boss defeated ✓ Check off manually") : WikiUi.T("等待击败 Boss","Defeat the boss");
            if (goal.TargetItemId.HasValue || !string.IsNullOrEmpty(goal.TargetModItemFullName))
            {
                return prog.IsReady
                    ? WikiUi.Format("随身持有 {0} / {1} ✓ 可勾选完成","Carrying {0} / {1} ✓ Ready to check off",prog.OwnedCount,prog.RequiredCount)
                    : WikiUi.Format("随身持有 {0} / {1}","Carrying {0} / {1}",prog.OwnedCount,prog.RequiredCount);
            }
            return goal is TodoTask t && !string.IsNullOrWhiteSpace(t.Note) ? t.Note : "";
        }
    }

    private sealed class SubTaskRow : UIElement, IReflowableElement
    {
        private readonly TodoSubTask sub;
        private readonly Action<WikiLinkTarget> navigate;
        private readonly ITodoService service;
        private readonly SimpleBarButton checkBtn;
        private readonly NativeIconSlot? iconSlot;
        private readonly SimpleBarButton addChildBtn;
        private readonly SimpleBarButton delBtn;

        private string[] labelLines=[];
        public int Depth=>sub.Depth;
        private readonly SimpleBarButton? fold;
        public SubTaskRow(string taskId, TodoSubTask sub, ITodoService service, Action<WikiLinkTarget> onNavigate, Action onAddChild, bool hasChildren)
        {
            this.sub = sub;navigate=onNavigate;
            this.service = service;

            if(hasChildren){fold=new SimpleBarButton(sub.IsCollapsed?"+":"-",()=>service.ToggleSubTaskCollapsed(taskId,sub.Id));Append(fold);}
            checkBtn = new SimpleBarButton(sub.IsCompleted ? "✓" : WikiUi.T("待","To do"), () =>
            {
                service.ToggleSubTaskCompleted(taskId, sub.Id);
                SoundEngine.PlaySound(SoundID.MenuTick);
            }) { Highlighted = sub.IsCompleted };
            Append(checkBtn);

            if (sub.Icon is not null && sub.Icon.Kind != WikiIconKind.None)
            {
                iconSlot = new NativeIconSlot(sub.Icon, 24f, fallbackTooltip: sub.Title, onActivated: () =>
                {
                    if (sub.LinkTarget is not null)
                        onNavigate(sub.LinkTarget);
                });
                Append(iconSlot);
            }

            addChildBtn = new SimpleBarButton(WikiUi.T("+子","+ Sub"), onAddChild);
            Append(addChildBtn);

            delBtn = new SimpleBarButton("×", () =>
            {
                service.RemoveSubTask(taskId, sub.Id);
                SoundEngine.PlaySound(SoundID.MenuTick);
            });
            Append(delBtn);
        }

        public float Reflow(float availableWidth)
        {
            if(fold!=null){fold.Left.Set(2,0);fold.Top.Set(4,0);fold.Width.Set(20,0);fold.Height.Set(22,0);}
            checkBtn.Left.Set(24f, 0f); checkBtn.Top.Set(4f, 0f); checkBtn.Width.Set(22f, 0f); checkBtn.Height.Set(22f, 0f);
            if (iconSlot is not null)
            {
                iconSlot.Left.Set(50f, 0f);
                iconSlot.Top.Set(3f, 0f);
            }
            delBtn.Left.Set(availableWidth - 26f, 0f); delBtn.Top.Set(4f, 0f); delBtn.Width.Set(22f, 0f); delBtn.Height.Set(22f, 0f);
            addChildBtn.Left.Set(availableWidth - 62f, 0f); addChildBtn.Top.Set(4f, 0f); addChildBtn.Width.Set(32f, 0f); addChildBtn.Height.Set(22f, 0f);

            Width.Set(availableWidth, 0f);
            float reserve=sub.TargetItemId.HasValue || sub.TargetModItemFullName!=null?100:0;
            labelLines=AdventureLayout.Wrap(sub.Title,Math.Max(50,availableWidth-(iconSlot!=null?80:52)-68-reserve),0.74f);
            float height=30+(labelLines.Length-1)*20;Height.Set(height,0);return height;
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);if(evt.Target==this && sub.LinkTarget is {} link)navigate(link);
        }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            TodoProgressState prog = service.EvaluateSubTaskProgress(sub);
            var background=fold!=null?rect:new Rectangle(rect.X+23,rect.Y,rect.Width-23,rect.Height);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, background, VanillaWikiTheme.CardAltBg, sub.IsCompleted ? new Color(108, 226, 146) * 0.6f : VanillaWikiTheme.WindowBorder);

            float tx = rect.X + (iconSlot is not null ? 80 : 52);
            Color textCol = sub.IsCompleted ? new Color(142, 228, 168) : VanillaWikiTheme.TextPrimary;
            string line = "";
            if (sub.TargetItemId.HasValue || !string.IsNullOrEmpty(sub.TargetModItemFullName))
            {
                string tag = prog.IsReady ? $"  [{prog.OwnedCount}/{prog.RequiredCount} ✓]" : $"  [{prog.OwnedCount}/{prog.RequiredCount}]";
                line += prog.RecipeUnavailable ? WikiUi.T("配方已失效","Recipe unavailable") : prog.UnconfirmedLabel??(prog.RequiredCount==0?WikiUi.T("上级已满足","Parent fulfilled"):tag);
                if (!sub.IsCompleted && prog.IsReady)
                    textCol = new Color(118, 240, 156);
            }
            for(int i=0;i<labelLines.Length;i++)VanillaWikiTheme.DrawBorderedText(spriteBatch,labelLines[i],new Vector2(tx,rect.Y+6+20*i),textCol,0.74f);
            float chipX=rect.Right-68-VanillaWikiTheme.MeasureText(line,0.70f).X;
            float textEnd=tx+VanillaWikiTheme.MeasureText(labelLines.FirstOrDefault()??"",.74f).X;
            if(prog.Sources is {} source)
            {
                float sx=chipX-12-VanillaWikiTheme.MeasureText(source,.66f).X;
                if(sx>textEnd+10)VanillaWikiTheme.DrawBorderedText(spriteBatch,source,new Vector2(sx,rect.Y+7),VanillaWikiTheme.TextMuted,.66f);
                if(IsMouseHovering)WikiHover.Offer(this,sub.Icon,source);
            }
            if(chipX<textEnd+4 && line.Length>0)
            {
                if(IsMouseHovering)WikiHover.Offer(this,sub.Icon,line);
                line=prog.RecipeUnavailable?"!":prog.UnconfirmedLabel!=null?$"{prog.OwnedCount}/{prog.RequiredCount} ?":prog.RequiredCount==0?"✓":line;
                chipX=rect.Right-68-VanillaWikiTheme.MeasureText(line,.70f).X;
            }
            if(chipX>=textEnd+4)VanillaWikiTheme.DrawBorderedText(spriteBatch,line,new Vector2(chipX,rect.Y+6),textCol,.70f);
        }
    }

    private sealed class SimpleBarButton : UIElement
    {
        public string Label { get; set; }
        public bool Highlighted { get; set; }
        private readonly Action onClick;
        public SimpleBarButton(string label, Action onClick) { Label = label; this.onClick = onClick; }
        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            Color fill = Highlighted ? VanillaWikiTheme.CardSelected : (IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
            Color border = Highlighted ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, Label, rect, Highlighted || IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.74f);
        }
    }

    private sealed class StageQuickAddStrip : UIElement
    {
        private readonly Action<SearchHit> onAdd;
        private IReadOnlyList<SearchHit> picks = [];
        private readonly List<(Rectangle Rect, SearchHit Hit)> chipZones = [];

        public StageQuickAddStrip(Action<SearchHit> onAdd) => this.onAdd = onAdd;
        private Rectangle moreBox;
        private int first,next;
        private (string Text,int Width,bool Tracked)[] labels=[];

        public void SetPicks(IReadOnlyList<SearchHit> list,Func<SearchHit,bool> pinned)
        {
            if(!picks.Select(p=>p.EntryId).SequenceEqual(list.Select(p=>p.EntryId)))first=0;
            picks=list;
            labels=list.Select(hit=>{
                bool tracked=pinned(hit);
                string label=VanillaWikiTheme.FitSearchText(hit.Title,236,.68f);
                int w=44+(int)Math.Ceiling(VanillaWikiTheme.MeasureText(label,.68f).X);
                return (label,Math.Max(64,w),tracked);
            }).ToArray();
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            Point pt = evt.MousePosition.ToPoint();
            if(moreBox.Contains(pt))
            {
                first=next;
                SoundEngine.PlaySound(SoundID.MenuTick);
                return;
            }
            foreach (var (r, hit) in chipZones)
            {
                if (r.Contains(pt))
                {
                    onAdd(hit);
                    return;
                }
            }
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            chipZones.Clear();
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.HeaderBg * 0.85f, VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("★ 当前时期快加：","★ Quick add"), new Vector2(rect.X + 8, rect.Y + 7), VanillaWikiTheme.AccentGold, 0.72f);

            int x=rect.X+124;
            Point mouse=Main.MouseScreen.ToPoint();
            moreBox=Rectangle.Empty;
            int i=first;
            for(;i<picks.Count;i++)
            {
                var hit=picks[i];
                var (title,w,tracked)=labels[i];
                // Reserve a paging button if there are more recommendations.
                int reserve=i+1<picks.Count || first>0?40:6;
                if(x+w>rect.Right-reserve)break;
                string label=(tracked?"✓ ":"+ ")+title;
                Rectangle chip = new(x, rect.Y + 4, w, 24);
                chipZones.Add((chip, hit));
                bool hover = chip.Contains(mouse);
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, chip, hover ? VanillaWikiTheme.CardSelected : VanillaWikiTheme.ButtonBg, hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder);
                if (hit.PrimaryIcon is not null && hit.PrimaryIcon.Kind != WikiIconKind.None)
                    VanillaWikiTheme.DrawNativeIcon(spriteBatch, hit.PrimaryIcon, new Rectangle(chip.X + 3, chip.Y + 3, 18, 18), drawSlotFrame: false);
                Color caption=tracked?new Color(134,234,194):VanillaWikiTheme.TextPrimary;
                VanillaWikiTheme.DrawBorderedText(spriteBatch,label,new Vector2(chip.X+23,chip.Y+4),hover?VanillaWikiTheme.AccentGold:caption,.68f);
                if (hover)
                    WikiHover.Offer(this,hit.PrimaryIcon,tracked?
                        WikiUi.Format("已在追踪「{0}」，可前往待办查看。","Already tracking {0}. See Todo for progress.",hit.Title):
                        WikiUi.Format("一键将「{0}」加入边角待办 HUD","Pin {0} to the task HUD",hit.Title));
                x += w + 5;
            }
            if(first==0 && i==picks.Count)return;
            next=i==picks.Count?0:i;
            moreBox=new Rectangle(rect.Right-34,rect.Top+4,28,24);
            bool hot=moreBox.Contains(mouse);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch,moreBox,hot?VanillaWikiTheme.CardSelected:VanillaWikiTheme.ButtonBg,
                hot?VanillaWikiTheme.AccentGold:VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch,next==0?"|<":">",moreBox,VanillaWikiTheme.AccentGold,.76f);
            if(hot)WikiHover.Offer(this,null,next==0?WikiUi.T("返回第一组","First suggestions"):WikiUi.T("更多推荐","More suggestions"));
        }
    }
}
