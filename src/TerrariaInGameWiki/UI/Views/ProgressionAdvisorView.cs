using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class ProgressionAdvisorView : UIElement
{
    private readonly Action<WikiLinkTarget> onNavigateToWiki;
    private readonly Action<string> onStatusMessage;
    private readonly Action onSwitchToPlanner;

    private WikiFacade? facade;
    private WorldProgressSnapshot? progress;
    private ProgressionStageId selectedStage = ProgressionStageId.PreBoss;
    private PlayerClassRole selectedClass = PlayerClassRole.Melee;
    private readonly StageSelection selection = new();

    private UIList stageList = null!;
    private UIScrollbar stageScrollbar = null!;
    private UIList contentList = null!;
    private UIScrollbar contentScrollbar = null!;
    private float lastContentWidth = -1f;
    private const float StageSidebarWidth = 216f;

    private RefreshProgressButton refreshButton = null!;
    private ClassTableHostCard? classTableHost;

    public ProgressionAdvisorView(Action<WikiLinkTarget> onNavigateToWiki, Action<string> onStatusMessage, Action onSwitchToPlanner)
    {
        this.onNavigateToWiki = onNavigateToWiki;
        this.onStatusMessage = onStatusMessage;
        this.onSwitchToPlanner = onSwitchToPlanner;
        BuildLayout();
    }

    private void BuildLayout()
    {
        refreshButton = new RefreshProgressButton(() =>
        {
            Refresh(syncToCurrentStage: true);
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(WikiUi.T("已重新扫描当前世界进度。","World progress updated."));
        });
        refreshButton.Left.Set(8f, 0f);
        refreshButton.Top.Set(8f, 0f);
        refreshButton.Width.Set(StageSidebarWidth - 16f, 0f);
        refreshButton.Height.Set(30f, 0f);
        Append(refreshButton);

        stageList = new UIList();
        stageList.Left.Set(8f, 0f);
        stageList.Top.Set(44f, 0f);
        stageList.Width.Set(StageSidebarWidth - 32f, 0f);
        stageList.ListPadding = 4f;
        stageList.ManualSortMethod=static _=>{};
        stageList.OverflowHidden=true;
        Append(stageList);

        stageScrollbar = new UIScrollbar();
        stageScrollbar.Left.Set(StageSidebarWidth - 20f, 0f);
        stageScrollbar.Top.Set(46f, 0f);
        stageScrollbar.Width.Set(18f, 0f);
        stageList.SetScrollbar(stageScrollbar);
        Append(stageScrollbar);

        contentList = new UIList();
        contentList.Left.Set(StageSidebarWidth + 12f, 0f);
        contentList.Top.Set(8f, 0f);
        contentList.ListPadding = 8f;
        contentList.ManualSortMethod=static _=>{};
        contentList.OverflowHidden=true;
        Append(contentList);

        contentScrollbar = new UIScrollbar();
        contentScrollbar.Top.Set(10f, 0f);
        contentScrollbar.Width.Set(20f, 0f);
        contentList.SetScrollbar(contentScrollbar);
        Append(contentScrollbar);
    }

    public void BindFacade(WikiFacade wikiFacade)
    {
        facade = wikiFacade;
        ReadOutfits();
        Refresh(syncToCurrentStage: false);
    }

    public void Refresh(bool syncToCurrentStage)
    {
        if (facade is null)
            return;
        if(syncToCurrentStage){forceStock=true;ReadOutfits();}
        progress = facade.Progression.CaptureCurrentProgress();
        if(!manualClass && progress.IsWorldLoaded && !Main.gameMenu && !Main.dedServ)
        {
            var held=Main.LocalPlayer.HeldItem;
            string? mod=held.ModItem?.Mod.Name;
            extraRole=OutfitCatalog.HeldRole(mod,held.DamageType?.Name??"");
            chosenSource=extraRole=="Rogue"?OutfitCatalog.Cal:mod;
            selectedClass=held.CountsAsClass(Terraria.ModLoader.DamageClass.Ranged)?PlayerClassRole.Ranged:
                held.CountsAsClass(Terraria.ModLoader.DamageClass.Magic)?PlayerClassRole.Magic:
                held.CountsAsClass(Terraria.ModLoader.DamageClass.Summon)?PlayerClassRole.Summoner:
                held.CountsAsClass(Terraria.ModLoader.DamageClass.Melee)?PlayerClassRole.Melee:PlayerClassRole.Mixed;
        }
        pick=0;
        selectedStage = selection.Resolve(Main.ActiveWorldFileData?.UniqueId, progress.CurrentStage, syncToCurrentStage);

        RebuildStageList();
        RebuildStageContent(resetScroll: true);
    }

    public void UpdateSize(float width, float height)
    {
        Width.Set(width, 0f);
        Height.Set(height, 0f);

        float stageH = Math.Max(140f, height - 52f);
        stageList.Height.Set(stageH, 0f);
        stageScrollbar.Height.Set(stageH - 4f, 0f);

        float rightW = Math.Max(260f, width - StageSidebarWidth - 42f);
        float rightH = Math.Max(160f, height - 16f);
        contentList.Width.Set(rightW, 0f);
        contentList.Height.Set(rightH, 0f);
        contentScrollbar.Left.Set(width - 26f, 0f);
        contentScrollbar.Height.Set(rightH - 4f, 0f);

        Recalculate();
        if (Math.Abs(ContentWidth - lastContentWidth) > 2f)
            ReflowContent();
    }

    private void RebuildStageList()
    {
        if (facade is null)
            return;
        stageList.Clear();
        ProgressionStageId current = progress?.CurrentStage ?? ProgressionStageId.PreBoss;

        foreach (var (stageId, definition) in StageCatalog.Stages)
        {
            bool isCurrent = stageId == current;
            bool isPassed = (int)stageId < (int)current;
            var row = new StageListItem(StageName(stageId), isCurrent, isPassed, stageId == selectedStage, () =>
            {
                selection.Preview(stageId);
                selectedStage = stageId;
                RebuildStageList();
                RebuildStageContent(resetScroll: true);
                SoundEngine.PlaySound(SoundID.MenuTick);
            });
            stageList.Add(row);
        }
        stageList.Recalculate();
    }

    private void RebuildStageContent(bool resetScroll)
    {
        if (facade is null)
            return;

        float savedScroll = contentScrollbar.ViewPosition;
        contentList.Clear();
        if (resetScroll)
            contentScrollbar.ViewPosition = 0f;

        StageRecommendation rec = facade.Progression.GetStageRecommendation(selectedStage, progress);
        ProgressionStageId current = progress?.CurrentStage ?? ProgressionStageId.PreBoss;
        string stageBadge = rec.Stage == current
            ? WikiUi.T("★ 当前存档所处阶段","★ Current stage")
            : ((int)rec.Stage < (int)current ? WikiUi.T("✓ 已通过阶段","✓ Completed") : WikiUi.T("后续预览阶段","Coming up"));

        contentList.Add(new StageTitleBanner(StageName(rec.Stage), stageBadge, rec.Stage == current));
        bool showGear=progress?.IsWorldLoaded==true && rec.Stage==current && !Main.gameMenu && !Main.dedServ;
        if(showGear)AddLoadout(rec,GoalRow);
        contentList.Add(new InlineFlowElement([new TextInline(GuideText.Show(rec.Summary))], onNavigateToWiki, 0.80f, VanillaWikiTheme.TextSecondary));

        StageGoalRow GoalRow(StageGoalItem goal) => new(goal,
            onWiki: () =>
            {
                if (goal.TargetLink is { } link)
                    onNavigateToWiki(link);
            },
            onAddTodo: () =>
            {
                StageGoalActions.AddTodo(goal, facade.Todos);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.T("已追踪 ","Tracking ")+goal.Title);
            },
            onAddPlanner: () =>
            {
                int count = facade.Planner.CurrentBoard.Nodes.Count;
                StageGoalActions.AddPlannerNode(goal, facade.Planner, 80f + count % 4 * 230f, 80f + count / 4 * 96f);
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.Format("规划板 · {0}","On the board · {0}",goal.Title));
                onSwitchToPlanner();
            });

        void AddGoalSection(StageGoalKind kind, string heading)
        {
            var rows = rec.KeyGoals.Where(goal => goal.Kind == kind).Select(GoalRow).Cast<UIElement>().ToList();
            if (rows.Count > 0)
                contentList.Add(new CollapsibleSectionCard(heading, false, rows, ReflowContent));
        }
        AddGoalSection(StageGoalKind.Progression, rec.Stage == ProgressionStageId.PreBoss ? WikiUi.T("推进目标 · 按世界任选其一","Next goal · Choose for your world") : WikiUi.T("推进目标","Next goal"));
        AddGoalSection(StageGoalKind.Preparation, rec.Stage == ProgressionStageId.Endgame ? WikiUi.T("长期制作目标","Long-term crafting") : WikiUi.T("建议准备","Preparation"));
        AddGoalSection(StageGoalKind.OptionalChallenge, rec.Stage == ProgressionStageId.Endgame ? WikiUi.T("重复挑战","Repeatable") : WikiUi.T("可选挑战","Optional"));

        if(!showGear)
            contentList.Add(new ClassSwitcherBar(selectedClass,ChangeClass));
        classTableHost = new ClassTableHostCard(rec, selectedClass, onNavigateToWiki, ReflowContent);
        contentList.Add(classTableHost);

        // Tier 3 (Bottom): Stage Explanation & Related Official Guides
        var guideBlocks = rec.KeyGoals.Where(goal => goal.Kind == StageGoalKind.Guide).Select(GoalRow).Cast<UIElement>().ToList();
        var otherGuides = rec.RelatedGuides.Where(link => !rec.KeyGoals.Any(goal => goal.TargetLink == link)).ToList();

        if (otherGuides.Count > 0)
        {
            var inlines = new List<WikiInline> { new TextInline(WikiUi.T("延伸官方指南：","Official guide: "), HexColor: "#FFE745") };
            for (int i = 0; i < otherGuides.Count; i++)
            {
                WikiLinkTarget link = otherGuides[i];
                string rawLabel = facade.Repository.ResolveLink(link)?.Title ?? link.Title ?? WikiUi.T("相关指南","Related");
                string label = rawLabel.StartsWith("wiki:", StringComparison.OrdinalIgnoreCase) ? rawLabel[5..] : rawLabel;
                if (i > 0) inlines.Add(new TextInline("   "));
                inlines.Add(new LinkInline(label, link));
            }
            guideBlocks.Add(new InlineFlowElement(inlines, onNavigateToWiki, 0.80f));
        }

        if (guideBlocks.Count > 0)
            contentList.Add(new CollapsibleSectionCard(WikiUi.T("延伸攻略","Guides"), false, guideBlocks, ReflowContent));

        lastContentWidth = -1f;
        ReflowContent();
        if (!resetScroll)
            contentScrollbar.ViewPosition = savedScroll;
    }

    private float ContentWidth => Math.Max(240f, Width.Pixels - StageSidebarWidth - 46f);

    private void ReflowContent()
    {
        float availW = ContentWidth;
        lastContentWidth = availW;
        foreach (UIElement el in contentList)
        {
            if (el is IReflowableElement r)
                r.Reflow(availW);
        }
        contentList.Recalculate();
    }

    internal static string StageName(ProgressionStageId stage)
    {
        string en=stage switch
        {
            ProgressionStageId.PreBoss=>"Pre-boss",
            ProgressionStageId.PreSkeletron=>"Pre-Skeletron",
            ProgressionStageId.PreWallOfFlesh=>"Pre-Wall of Flesh",
            ProgressionStageId.PreMechBosses=>"Pre-mechanical bosses",
            ProgressionStageId.PrePlantera=>"Pre-Plantera",
            ProgressionStageId.PreGolem=>"Pre-Golem",
            ProgressionStageId.PreCultist=>"Pre-Cultist",
            ProgressionStageId.PreMoonLord=>"Pre-Moon Lord",
            _=>"Endgame"
        };
        return WikiUi.T(StageCatalog.Stages[stage].Heading,en);
    }

    private static string GetRoleName(PlayerClassRole role) => role switch
    {
        PlayerClassRole.Melee => WikiUi.T("近战","Melee"),
        PlayerClassRole.Ranged => WikiUi.T("远程","Ranged"),
        PlayerClassRole.Magic => WikiUi.T("魔法","Magic"),
        PlayerClassRole.Summoner => WikiUi.T("召唤","Summon"),
        PlayerClassRole.Mixed => WikiUi.T("混合","Mixed"),
        _ => WikiUi.T("职业","Class")
    };

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        Rectangle side = new(rect.X, rect.Y, (int)StageSidebarWidth, rect.Height);
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, side, VanillaWikiTheme.SidebarBg*VanillaWikiTheme.SurfaceAlpha);
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(side.Right, side.Y, 2, side.Height), VanillaWikiTheme.WindowBorder);
    }

    private sealed class RefreshProgressButton : UIElement
    {
        private readonly Action onClick;
        public RefreshProgressButton(Action onClick) => this.onClick = onClick;
        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg, VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, WikiUi.T("↻ 同步当前世界进度","↻ Sync world progress"), rect, VanillaWikiTheme.AccentGold, 0.76f);
        }
    }

    private sealed class StageTitleBanner : UIElement, IReflowableElement
    {
        private readonly string heading;
        private readonly string badge;
        private readonly bool isCurrent;

        public StageTitleBanner(string heading, string badge, bool isCurrent)
        {
            this.heading = heading;
            this.badge = badge;
            this.isCurrent = isCurrent;
        }

        public float Reflow(float availableWidth)
        {
            Width.Set(availableWidth, 0f);
            Height.Set(42f, 0f);
            return 42f;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardBg, isCurrent ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, heading, new Vector2(rect.X + 12, rect.Y + 10), VanillaWikiTheme.AccentGold, 0.96f);

            Vector2 sz = VanillaWikiTheme.MeasureText(badge, 0.72f);
            Rectangle badgeRect = new(rect.Right - (int)sz.X - 24, rect.Y + 9, (int)sz.X + 14, 24);
            Color badgeCol = isCurrent ? VanillaWikiTheme.AccentGold : new Color(132, 232, 160);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, badgeRect, VanillaWikiTheme.HeaderBg, badgeCol * 0.85f);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, badge, badgeRect, badgeCol, 0.72f);
        }
    }

    private sealed class ClassSwitcherBar : UIElement, IReflowableElement
    {
        private readonly List<ClassRoleButton> buttons = [];
        private PlayerClassRole currentRole;

        public ClassSwitcherBar(PlayerClassRole initialRole, Action<PlayerClassRole> onSelect)
        {
            currentRole = initialRole;
            (PlayerClassRole Role, string Label)[] roles =
            [
                (PlayerClassRole.Melee, WikiUi.T("近战","Melee")),
                (PlayerClassRole.Ranged, WikiUi.T("远程","Ranged")),
                (PlayerClassRole.Magic, WikiUi.T("魔法","Magic")),
                (PlayerClassRole.Summoner, WikiUi.T("召唤","Summon")),
                (PlayerClassRole.Mixed, WikiUi.T("混合","Mixed"))
            ];
            foreach (var (role, label) in roles)
            {
                PlayerClassRole captured = role;
                var btn = new ClassRoleButton(label, () =>
                {
                    currentRole = captured;
                    UpdateHighlights();
                    onSelect(captured);
                }) { Role = role };
                buttons.Add(btn);
                Append(btn);
            }
            UpdateHighlights();
        }

        private void UpdateHighlights()
        {
            foreach (ClassRoleButton b in buttons)
                b.Selected = b.Role == currentRole;
        }

        public float Reflow(float availableWidth)
        {
            float x = Math.Min(112f,availableWidth*.25f);
            float step=Math.Min(74f,(availableWidth-x-4)/5f);
            float y = 7f;
            foreach (ClassRoleButton b in buttons)
            {
                b.Left.Set(x, 0f);
                b.Top.Set(y, 0f);
                b.Width.Set(step-5, 0f);
                b.Height.Set(28f, 0f);
                x += step;
            }
            Width.Set(availableWidth, 0f);
            Height.Set(42f, 0f);
            return 42f;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.HeaderBg * 0.92f, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, rect.Width<445?WikiUi.T("职业","Class"):WikiUi.T("切换职业装备：","Class setup"), new Vector2(rect.X + 10, rect.Y + 12), VanillaWikiTheme.AccentGold, 0.76f);
        }
    }

    private sealed class ClassTableHostCard : UIElement, IReflowableElement
    {
        private readonly StageRecommendation rec;
        private readonly Action<WikiLinkTarget> onNavigate;
        private readonly Action onLayoutChanged;
        private PlayerClassRole activeRole;
        private CollapsibleSectionCard? currentCard;

        public ClassTableHostCard(StageRecommendation rec, PlayerClassRole initialRole, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged)
        {
            this.rec = rec;
            this.onNavigate = onNavigate;
            this.onLayoutChanged = onLayoutChanged;
            SetClass(initialRole);
        }

        public void SetClass(PlayerClassRole role)
        {
            activeRole = role;
            RemoveAllChildren();
            if (rec.ClassTables.TryGetValue(role, out IReadOnlyList<WikiBlock>? blocks) && blocks.Count > 0)
            {
                var els = new List<UIElement>(blocks.Count);
                foreach (WikiBlock b in blocks)
                    els.Add(RichTextFlowRenderer.CreateBlockElement(b, onNavigate, onLayoutChanged));
                currentCard = new CollapsibleSectionCard(WikiUi.Format("官方《{0} · {1}》推荐装备表","Class setup · {0} · {1}",StageName(rec.Stage),GetRoleName(role)), false, els, onLayoutChanged);
                Append(currentCard);
            }
            else
            {
                currentCard = new CollapsibleSectionCard(WikiUi.Format("官方《{0} · {1}》推荐装备表","Class setup · {0} · {1}",StageName(rec.Stage),GetRoleName(role)), false,
                    [new InlineFlowElement([new TextInline(WikiUi.T("该职业在此阶段暂无单独表格，请参考「混合」或其他职业。","No setup at this stage. Try Mixed or another class."), HexColor: "#A4B3D6")], onNavigate, 0.78f)],
                    onLayoutChanged);
                Append(currentCard);
            }
        }

        public float Reflow(float availableWidth)
        {
            float h = currentCard is not null ? currentCard.Reflow(availableWidth) : 32f;
            if (currentCard is not null)
            {
                currentCard.Left.Set(0f, 0f);
                currentCard.Top.Set(0f, 0f);
            }
            Width.Set(availableWidth, 0f);
            Height.Set(h, 0f);
            return h;
        }
    }

    private sealed class ClassRoleButton : UIElement
    {
        public PlayerClassRole Role { get; set; }
        public bool Selected { get; set; }
        private readonly string label;
        private readonly Action onClick;
        public ClassRoleButton(string label, Action onClick) { this.label = label; this.onClick = onClick; }
        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            Color fill = Selected ? VanillaWikiTheme.CardSelected : (IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
            Color border = Selected ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, label, rect, Selected ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.78f);
        }
    }

    private sealed class StageListItem : UIElement
    {
        private readonly string heading;
        private readonly bool isCurrent;
        private readonly bool isPassed;
        private readonly bool selected;
        private readonly Action onClick;

        public StageListItem(string heading, bool isCurrent, bool isPassed, bool selected, Action onClick)
        {
            this.heading = heading;
            this.isCurrent = isCurrent;
            this.isPassed = isPassed;
            this.selected = selected;
            this.onClick = onClick;
            Width.Set(0f, 1f);
            Height.Set(38f, 0f);
        }

        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            Color fill = selected ? VanillaWikiTheme.CardSelected : (IsMouseHovering ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardAltBg);
            Color border = isCurrent ? VanillaWikiTheme.AccentGold : (selected ? VanillaWikiTheme.LinkColor : VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, border);

            string prefix = isCurrent ? "★ " : (isPassed ? "✓ " : "· ");
            Color textCol = isCurrent ? VanillaWikiTheme.AccentGold : (isPassed ? new Color(132, 232, 160) : VanillaWikiTheme.TextPrimary);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, prefix + heading, new Vector2(rect.X + 10, rect.Y + 10), textCol, 0.80f);
        }
    }

    private sealed class StageGoalRow : UIElement, IReflowableElement
    {
        private readonly StageGoalItem goal;
        private readonly NativeIconSlot iconSlot;
        private readonly InlineFlowElement descFlow;
        private readonly MiniActionButton wikiBtn;
        private readonly MiniActionButton todoBtn;
        private readonly MiniActionButton planBtn;

        public StageGoalRow(StageGoalItem goal, Action onWiki, Action onAddTodo, Action onAddPlanner,bool recipe=false)
        {
            this.goal = goal;
            iconSlot = new NativeIconSlot(goal.Icon, 34f, goldenFrame: goal.IsCompleted, fallbackTooltip: goal.Title, onActivated: onWiki);
            Append(iconSlot);

            var inlines = new List<WikiInline>
            {
                new TextInline(goal.Title, Bold: true, HexColor: goal.IsCompleted ? "#84E8A0" : "#FFE745"),
                new TextInline(goal.IsCompleted ? WikiUi.T("  [已达成 ✓]","  [Done ✓]") : "")
            };
            if (!string.IsNullOrWhiteSpace(goal.Description))
                inlines.Add(new TextInline("\n" + GuideText.Show(goal.Description), HexColor: "#CED9F2"));
            descFlow = new InlineFlowElement(inlines, _ => { }, 0.76f);
            Append(descFlow);

            wikiBtn = new MiniActionButton(WikiUi.T("词条","Wiki"), onWiki);
            todoBtn = new MiniActionButton(WikiUi.T("+待办","+ Task"), onAddTodo);
            planBtn = new MiniActionButton(recipe?WikiUi.T("合成树","Crafting tree"):WikiUi.T("+规划","+ Plan"), onAddPlanner);
            Append(wikiBtn);
            Append(todoBtn);
            Append(planBtn);
        }

        public float Reflow(float availableWidth)
        {
            iconSlot.Left.Set(6f, 0f);
            iconSlot.Top.Set(6f, 0f);

            float btnsWidth = 158f;
            float textW = Math.Max(90f, availableWidth - 52f - btnsWidth);
            float h = descFlow.Reflow(textW);
            descFlow.Left.Set(46f, 0f);
            descFlow.Top.Set(6f, 0f);

            float bx = availableWidth - btnsWidth;
            wikiBtn.Left.Set(bx, 0f); wikiBtn.Top.Set(10f, 0f); wikiBtn.Width.Set(46f, 0f); wikiBtn.Height.Set(24f, 0f);
            todoBtn.Left.Set(bx + 50f, 0f); todoBtn.Top.Set(10f, 0f); todoBtn.Width.Set(50f, 0f); todoBtn.Height.Set(24f, 0f);
            planBtn.Left.Set(bx + 104f, 0f); planBtn.Top.Set(10f, 0f); planBtn.Width.Set(50f, 0f); planBtn.Height.Set(24f, 0f);

            float total = Math.Max(46f, h + 12f);
            Width.Set(availableWidth, 0f);
            Height.Set(total, 0f);
            return total;
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, goal.IsCompleted ? new Color(108, 226, 146) * 0.75f : VanillaWikiTheme.WindowBorder);
        }
    }

    private sealed class MiniActionButton : UIElement
    {
        private readonly string label;
        private readonly Action onClick;
        public MiniActionButton(string label, Action onClick) { this.label = label; this.onClick = onClick; }
        public override void LeftClick(UIMouseEvent evt) { base.LeftClick(evt); onClick(); }
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            Rectangle rect = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, IsMouseHovering ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg, VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, label, rect, IsMouseHovering ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.70f);
        }
    }
}
