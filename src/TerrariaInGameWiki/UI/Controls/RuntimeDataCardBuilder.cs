using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal enum SlotContext { Encyclopedia, Portable, Planner, Comparison }

internal static class RuntimeDataCardBuilder
{
    internal static string Hint(SlotContext context)=>context switch {
        SlotContext.Encyclopedia=>WikiUi.T("左键速览 · 右键打开 · 自动加入临时板","Click to preview · Right-click to open · Both add to the board"),
        SlotContext.Comparison=>WikiUi.T("仅在对照栏查看 · 不加入规划板","Browse here only · No board changes"),
        SlotContext.Planner=>WikiUi.T("单击放置方块 · Shift+左键前往百科","Click to place · Shift-click for wiki"),
        _=>WikiUi.T("单击原位预览 · Shift+左键前往百科","Click to preview · Shift-click for wiki")
    };
    public static List<UIElement> BuildCards(
        WikiEntry entry,
        Action<WikiLinkTarget> onNavigate,
        Action onLayoutChanged,
        Action<WikiLinkTarget>? onPickToTrail = null, SlotContext context=SlotContext.Portable,
        Action<WikiLinkTarget>? onPickProduct = null, string? selectedRecipe = null,PlannerNode? planNode=null,Action<WikiLinkTarget,WikiRecipe,bool>? visitRecipe=null)
    {
        var cards = new List<UIElement>();
        RuntimeEntitySnapshot? rt = entry.RuntimeData;
        if (rt is null)
            return cards;

        Action<WikiLinkTarget> pickOrNav = onPickToTrail ?? onNavigate;

        if (rt.Item is ItemRuntimeInfo item)
            BuildItemCards(item, cards, onNavigate, pickOrNav, onLayoutChanged, context, onPickProduct ?? pickOrNav, selectedRecipe,planNode,visitRecipe);

        if (rt.Npc is NpcRuntimeInfo npc)
            BuildNpcCards(npc, cards, onNavigate, pickOrNav, onLayoutChanged,context);

        if (rt.Buff is BuffRuntimeInfo buff)
            BuildBuffCards(buff, cards, onNavigate, onLayoutChanged);

        if (rt.Tile is TileRuntimeInfo tile)
            BuildTileCards(tile, cards, onNavigate, onLayoutChanged, pickOrNav, context);

        return cards;
    }

    private static void BuildItemCards(
        ItemRuntimeInfo item,
        List<UIElement> cards,
        Action<WikiLinkTarget> onNavigate,
        Action<WikiLinkTarget> onPickToTrail,
        Action onLayoutChanged, SlotContext context, Action<WikiLinkTarget> onPickProduct, string? selectedRecipe,PlannerNode? planNode,Action<WikiLinkTarget,WikiRecipe,bool>? visitRecipe)
    {
        var statRows = new List<InfoboxRow>();
        if (item.Damage > 0)
        {
            string dmgText = string.IsNullOrWhiteSpace(item.DamageType)
                ? item.Damage.ToString()
                : $"{item.Damage}（{item.DamageType}）";
            statRows.Add(new InfoboxRow(WikiUi.T("伤害", "Damage"), [new TextInline(dmgText, Bold: true)]));
        }
        if (item.Crit > 0)
            statRows.Add(new InfoboxRow(WikiUi.T("暴击率", "Crit Chance"), [new TextInline($"{item.Crit}%")]));
        if (item.UseTime > 0)
            statRows.Add(new InfoboxRow(WikiUi.T("使用时间", "Use Time"), [new TextInline(item.UseTime.ToString())]));
        if (item.Knockback > 0.01f)
            statRows.Add(new InfoboxRow(WikiUi.T("击退", "Knockback"), [new TextInline(item.Knockback.ToString("0.#"))]));
        if (item.Defense > 0)
            statRows.Add(new InfoboxRow(WikiUi.T("防御", "Defense"), [new TextInline(item.Defense.ToString(), Bold: true)]));

        Color rarityCol = VanillaWikiTheme.GetItemRarityColor(item.Rarity);
        string rarityHex = $"#{rarityCol.R:X2}{rarityCol.G:X2}{rarityCol.B:X2}";
        statRows.Add(new InfoboxRow(WikiUi.T("稀有度 / 售价", "Rarity / Value"), [
            new BadgeInline(WikiUi.T($"稀有度 {item.Rarity}", $"Rarity {item.Rarity}"), rarityHex),
            new TextInline("  " + VanillaWikiTheme.FormatCoins(item.Value))
        ]));

        if (item.Tooltip.Count > 0)
        {
            statRows.Add(new InfoboxRow(WikiUi.T("游戏内描述", "Tooltip"), [new TextInline(string.Join("\n", item.Tooltip))]));
        }

        cards.Add(new CollapsibleSectionCard(
            WikiUi.T("实时物品属性", "Live Item Stats"),
            false,
            [new VanillaInfoboxElement(new InfoboxBlock(statRows), onNavigate)],
            onLayoutChanged));

        if (item.CraftedFrom.Count > 0)
        {
            var elements = new List<UIElement>
            {
                new InlineFlowElement([new TextInline(Hint(context), HexColor: "#A4B3D6")], onNavigate, 0.72f)
            };
            var selected = selectedRecipe == null ? null : RecipeRoute.Find(item,selectedRecipe);
            RecipeRowElement Row(WikiRecipe recipe)
            {
                var row=new RecipeRowElement(recipe,
                    visitRecipe==null?onNavigate:t=>visitRecipe(t,recipe,true),
                    visitRecipe==null?onPickToTrail:t=>visitRecipe(t,recipe,false),context,ReferenceEquals(recipe,selected));
                if(ReferenceEquals(recipe,selected) && planNode!=null && WikiFacade.Instance is {} facade)
                    row.BindPlanningNode(facade.Repository,planNode);
                return row;
            }
            if (item.CraftedFrom.Count > RecipePageElement.PageSize)
                elements.Add(new RecipePageElement(item.CraftedFrom, Row, onLayoutChanged, selected == null ? 0 : item.CraftedFrom.IndexOf(selected)));
            else
                elements.AddRange(item.CraftedFrom.Select(Row));

            cards.Add(new CollapsibleSectionCard(WikiUi.T($"合成方式（{item.CraftedFrom.Count}）", $"Recipes ({item.CraftedFrom.Count})"), false, elements, onLayoutChanged));
        }

        if (item.UsedIn.Count > 0)
        {
            var products = RecipeProduct.Group(item.UsedIn);
            var grid = new UsedInGridElement(products, item.ItemId, onNavigate, onPickProduct, onLayoutChanged, context);
            List<UIElement> contents = [];
            if (context == SlotContext.Encyclopedia)
                contents.Add(new InlineFlowElement([new TextInline(Hint(context), HexColor:"#A4B3D6")],onNavigate,.72f));
            contents.Add(grid);
            cards.Add(new CollapsibleSectionCard(
                WikiUi.T($"用于合成（{products.Count} 种成品 · {item.UsedIn.Count} 条配方）", $"Used In ({products.Count} items · {item.UsedIn.Count} recipes)"),
                products.Count > 18,
                contents,
                onLayoutChanged));
        }

        if (item.ShimmerTo.HasValue || item.ShimmerFrom.Count > 0)
        {
            var elements = new List<UIElement>
            {
                new ShimmerPanelElement(item.ItemId, item.ShimmerFrom, item.ShimmerTo, onNavigate, onPickToTrail,context)
            };
            cards.Add(new CollapsibleSectionCard(WikiUi.T("微光转化", "Shimmer Transmutation"), false, elements, onLayoutChanged));
        }

        if (item.SoldBy.Count > 0)
        {
            var elements = new List<UIElement>();
            foreach (var offer in item.SoldBy.Take(12))
                elements.Add(new DropEntryRowElement(offer, showNpc: true, onNavigate, onPickToTrail, context));
            cards.Add(new CollapsibleSectionCard(WikiUi.T($"NPC 商店购买（{item.SoldBy.Count}）", $"Sold By NPC ({item.SoldBy.Count})"), false, elements, onLayoutChanged));
        }

        if (item.DroppedBy.Count > 0)
        {
            var elements = new List<UIElement>();
            int shown = Math.Min(item.DroppedBy.Count, 16);
            for (int i = 0; i < shown; i++)
                elements.Add(new DropEntryRowElement(item.DroppedBy[i], showNpc: true, onNavigate, onPickToTrail,context));
            if (item.DroppedBy.Count > shown)
                elements.Add(new InlineFlowElement([new TextInline(WikiUi.T($"其余 {item.DroppedBy.Count - shown} 条掉落来源已省略。", $"{item.DroppedBy.Count - shown} more drop sources omitted."), HexColor: "#A4B3D6")], onNavigate, 0.78f));

            cards.Add(new CollapsibleSectionCard(WikiUi.T($"掉落来源（{item.DroppedBy.Count}）", $"Dropped By ({item.DroppedBy.Count})"), false, elements, onLayoutChanged));
        }

        if (item.OpenedFrom.Count > 0)
        {
            var elements = new List<UIElement>();
            int shown = Math.Min(item.OpenedFrom.Count, 16);
            for (int i = 0; i < shown; i++)
                elements.Add(new DropEntryRowElement(item.OpenedFrom[i], showContainer: true, onNavigate, onPickToTrail, context));
            if (item.OpenedFrom.Count > shown)
                elements.Add(new InlineFlowElement([new TextInline(WikiUi.T($"其余 {item.OpenedFrom.Count - shown} 条开箱来源已省略。", $"{item.OpenedFrom.Count - shown} more crate/bag sources omitted."), HexColor: "#A4B3D6")], onNavigate, 0.78f));

            cards.Add(new CollapsibleSectionCard(WikiUi.T($"宝匣 / 礼袋开启来源（{item.OpenedFrom.Count}）", $"From Crates & Grab Bags ({item.OpenedFrom.Count})"), false, elements, onLayoutChanged));
        }

        if (item.ContainsLoot.Count > 0)
        {
            var elements = new List<UIElement>();
            int shown = Math.Min(item.ContainsLoot.Count, 24);
            for (int i = 0; i < shown; i++)
                elements.Add(new DropEntryRowElement(item.ContainsLoot[i], showContainer: false, onNavigate, onPickToTrail, context));
            if (item.ContainsLoot.Count > shown)
                elements.Add(new InlineFlowElement([new TextInline(WikiUi.T($"其余 {item.ContainsLoot.Count - shown} 条可开出物品已省略。", $"{item.ContainsLoot.Count - shown} more loot items omitted."), HexColor: "#A4B3D6")], onNavigate, 0.78f));

            cards.Add(new CollapsibleSectionCard(WikiUi.T($"开启可获得（{item.ContainsLoot.Count}）", $"Contains Loot ({item.ContainsLoot.Count})"), item.ContainsLoot.Count > 16, elements, onLayoutChanged));
        }
    }

    private static void BuildNpcCards(NpcRuntimeInfo npc, List<UIElement> cards, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail, Action onLayoutChanged,SlotContext context)
    {
        var badges = new List<WikiInline>();
        if (npc.Boss) badges.Add(new BadgeInline("Boss", "#FF7B7B"));
        if (npc.TownNpc) badges.Add(new BadgeInline(WikiUi.T("城镇 NPC", "Town NPC"), "#8EE6A8"));
        badges.Add(new BadgeInline(npc.Mod == "Terraria" ? WikiUi.T("原版", "Vanilla") : npc.Mod, "#9FCDF0"));

        var statRows = new List<InfoboxRow>
        {
            new(WikiUi.T("标签", "Tags"), badges),
            new(WikiUi.T("生命值", "Max Life"), [new TextInline(npc.LifeMax.ToString(), Bold: true)]),
            new(WikiUi.T("防御 / 伤害", "Def / Dmg"), [new TextInline(WikiUi.T($"{npc.Defense} 防御  /  {npc.Damage} 伤害", $"{npc.Defense} Def  /  {npc.Damage} Dmg"))]),
            new(WikiUi.T("击退抗性", "KB Resist"), [new TextInline($"{(1f - npc.KnockbackResist) * 100f:0.#}%")])
        };

        cards.Add(new CollapsibleSectionCard(
            WikiUi.T("实时生物属性", "Live NPC Stats"),
            false,
            [new VanillaInfoboxElement(new InfoboxBlock(statRows), onNavigate)],
            onLayoutChanged));

        if (npc.Drops.Count > 0)
        {
            static bool IsMinorOrGlobalDrop(WikiDrop d)
            {
                if (d.Conditions.Any(c => c.Contains(WikiUi.T("全局掉落","Global drops")) || c.Contains(WikiUi.T("万圣节","Halloween")) || c.Contains(WikiUi.T("圣诞","Christmas"))))
                    return true;
                return d.Rate < 0.01f;
            }

            List<WikiDrop> mainDrops = [];
            List<WikiDrop> minorDrops = [];
            foreach (WikiDrop d in npc.Drops)
            {
                if (IsMinorOrGlobalDrop(d))
                    minorDrops.Add(d);
                else
                    mainDrops.Add(d);
            }

            // Fallback: if an enemy only has rare drops, show the highest-rate ones in the main card.
            if (mainDrops.Count == 0 && minorDrops.Count > 0)
            {
                int take = Math.Min(minorDrops.Count, 8);
                mainDrops.AddRange(minorDrops.Take(take));
                minorDrops.RemoveRange(0, take);
            }

            if (mainDrops.Count > 0)
            {
                var elements = new List<UIElement>();
                int shown = Math.Min(mainDrops.Count, 36);
                for (int i = 0; i < shown; i++)
                    elements.Add(new DropEntryRowElement(mainDrops[i], showNpc: false, onNavigate, onPickToTrail, context));
                if (mainDrops.Count > shown)
                    elements.Add(new InlineFlowElement([new TextInline($"其余 {mainDrops.Count - shown} 条掉落已省略。", HexColor: "#A4B3D6")], onNavigate, 0.78f));

                cards.Add(new CollapsibleSectionCard(WikiUi.T($"主要掉落物（{mainDrops.Count}）", $"Main Drops ({mainDrops.Count})"), false, elements, onLayoutChanged));
            }

            if (minorDrops.Count > 0)
            {
                var minorElements = new List<UIElement>();
                int shownMinor = Math.Min(minorDrops.Count, 32);
                for (int i = 0; i < shownMinor; i++)
                    minorElements.Add(new DropEntryRowElement(minorDrops[i], showNpc: false, onNavigate, onPickToTrail, context));
                if (minorDrops.Count > shownMinor)
                    minorElements.Add(new InlineFlowElement([new TextInline(WikiUi.T($"其余 {minorDrops.Count - shownMinor} 条极低概率/全局掉落已省略。", $"{minorDrops.Count - shownMinor} more rare/global drops omitted."), HexColor: "#A4B3D6")], onNavigate, 0.76f));

                cards.Add(new CollapsibleSectionCard(WikiUi.T($"低概率 / 全局与季节掉落（{minorDrops.Count}）", $"Rare / Global & Seasonal Drops ({minorDrops.Count})"), true, minorElements, onLayoutChanged));
            }
        }

        if (npc.Sells.Count > 0)
        {
            var elements = new List<UIElement>();
            int shown = Math.Min(npc.Sells.Count, 32);
            for (int i = 0; i < shown; i++)
                elements.Add(new DropEntryRowElement(npc.Sells[i], showNpc: false, onNavigate, onPickToTrail, context));
            if (npc.Sells.Count > shown)
                elements.Add(new InlineFlowElement([new TextInline(WikiUi.T($"其余 {npc.Sells.Count - shown} 件商品已省略。", $"{npc.Sells.Count - shown} more shop items omitted."), HexColor: "#A4B3D6")], onNavigate, 0.78f));
            cards.Add(new CollapsibleSectionCard(WikiUi.T($"商店出售物品（{npc.Sells.Count}）", $"Shop Inventory ({npc.Sells.Count})"), npc.Sells.Count > 16, elements, onLayoutChanged));
        }

        if (npc.TownHappiness.Count > 0)
        {
            var listItems = new List<List<WikiInline>>();
            foreach (string line in npc.TownHappiness)
                listItems.Add([new TextInline(line)]);
            cards.Add(new CollapsibleSectionCard(
                WikiUi.T("城镇快乐度喜好", "Town NPC Happiness"),
                false,
                [new VanillaListBlockElement(new ListBlock(false, listItems), onNavigate)],
                onLayoutChanged));
        }
    }

    private static void BuildBuffCards(BuffRuntimeInfo buff, List<UIElement> cards, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged)
    {
        var rows = new List<InfoboxRow>
        {
            new(WikiUi.T("类型", "Type"), [new BadgeInline(buff.IsDebuff ? WikiUi.T("减益（Debuff）", "Debuff") : WikiUi.T("增益（Buff）", "Buff"), buff.IsDebuff ? "#FF8C8C" : "#8EE6A8")]),
            new(WikiUi.T("游戏内描述", "Description"), [new TextInline(string.IsNullOrWhiteSpace(buff.Description) ? WikiUi.T("无描述", "No description") : buff.Description)])
        };
        cards.Add(new CollapsibleSectionCard(
            WikiUi.T("实时增益属性", "Live Buff Stats"),
            false,
            [new VanillaInfoboxElement(new InfoboxBlock(rows), onNavigate)],
            onLayoutChanged));
    }

    private static void BuildTileCards(TileRuntimeInfo tile, List<UIElement> cards, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged, Action<WikiLinkTarget> onPickToTrail, SlotContext context)
    {
        if (tile.PlacedBy.Count == 0)
            return;

        var slots = new List<NativeIconSlot>();
        foreach (int itemId in tile.PlacedBy)
        {
            int captured = itemId;
            slots.Add(new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: captured),
                size: 38f,
                fallbackTooltip: VanillaWikiTheme.GetItemDisplayName(captured),
                onActivated: () => (context == SlotContext.Encyclopedia ? onPickToTrail : onNavigate)(new WikiLinkTarget(ItemId: captured)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: captured)) : null));
        }

        cards.Add(new CollapsibleSectionCard(
            WikiUi.T("对应放置物品","Placed by"),
            false,
            [new SimpleSlotWrapGrid(slots)],
            onLayoutChanged));
    }
}

internal sealed class RecipeRowElement : UIElement, IReflowableElement
{
    private long supplyCheck;
    private bool needsPickup;
    private bool stationMissing;
    private bool gameListsRecipe;
    private void CheckSupply(){
        if(Environment.TickCount64<supplyCheck)return;
        supplyCheck=Environment.TickCount64+500;
        gameListsRecipe=Main.playerInventory && Array.IndexOf(Main.availableRecipe,recipe.Index,0,Main.numAvailableRecipes)>=0;
        stationMissing=recipe.Stations.Any(s=>s<0 || s>=Main.LocalPlayer.adjTile.Length || !Main.LocalPlayer.adjTile[s]);
        needsPickup=false;
        if(TerrariaInventory.Counts is not KnownMaterialCounts {Breakdown.Carried:{} bag})return;
        var feed=new Dictionary<int,int>();
        foreach(var g in recipe.Ingredients)
            foreach(int id in g.Alternatives.Prepend(g.ItemId))feed[id]=bag.Available(id)??bag.InventoryOnly(id);
        needsPickup=!RecipeMaterials.Covers(recipe.Ingredients,feed);
    }
    private readonly WikiRecipe recipe;
    private readonly AdventureButton planButton, todoButton;
    private readonly bool selected;
    private readonly AiRecipeStep? checkedStep;
    private readonly ChestCoverage? checkedCoverage;
    private ChestCoverage Coverage()=>checkedCoverage??KnownMaterialCounts.Scope(TerrariaInventory.Counts);
    private readonly NativeIconSlot resultSlot;
    private readonly List<NativeIconSlot> ingredientSlots = [];
    private readonly List<NativeIconSlot> stationSlots = [];
    private readonly InlineFlowElement? conditionFlow;
    private float arrowX;
    private float stationLabelX;
    private bool hasStations;

    public RecipeRowElement(WikiRecipe recipe, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail,SlotContext context, bool selected=false,AiRecipeStep? step=null,string? treeSignature=null,ChestCoverage? scope=null,int goalCount=1)
    {
        this.recipe = recipe;
        checkedStep=step;checkedCoverage=step==null?null:scope;
        this.selected = selected;
        planButton = new AdventureButton(WikiUi.T("按此配方规划","Plan recipe"), () => Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().ChooseRecipe(recipe,false,treeSignature,goalCount));
        todoButton = new AdventureButton(WikiUi.T("按此配方待办","Track recipe"), () => Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().ChooseRecipe(recipe,true,treeSignature,goalCount));
        if(context!=SlotContext.Comparison && (step==null || step.Index==0)){Append(planButton);Append(todoButton);}
        resultSlot = new NativeIconSlot(
            new WikiIconRef(WikiIconKind.Item, VanillaId: recipe.ResultId),
            size: 36f,
            stack: step?.Output??recipe.Stack,
            goldenFrame: true,
            fallbackTooltip: VanillaWikiTheme.GetItemDisplayName(recipe.ResultId),
            onActivated: () => (context == SlotContext.Encyclopedia ? onPickToTrail : onNavigate)(new WikiLinkTarget(ItemId: recipe.ResultId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: recipe.ResultId)) : null);
        Append(resultSlot);

        foreach (Ingredient ing in recipe.Ingredients)
        {
            int slotIndex=ingredientSlots.Count;
            var allocation=step?.Materials.ElementAtOrDefault(slotIndex);
            int capturedId = ing.ItemId;
            IReadOnlyList<int> capturedAlts = ing.Alternatives;
            string tip = VanillaWikiTheme.GetItemDisplayName(capturedId);
            if (ing.Alternatives.Count > 0)
                tip += "\n" + WikiUi.Format("配方组 · {0} 种替代品","Recipe group · {0} alternatives",ing.Alternatives.Count);
            tip += "\n"+RuntimeDataCardBuilder.Hint(context);

            var slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: capturedId),
                size: 34f,
                stack: allocation?.Needed??ing.Stack,
                fallbackTooltip: tip,
                onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: capturedId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ? ()=>onNavigate(new WikiLinkTarget(ItemId: capturedId)):null)
            {
                OwnedCountProvider = () => allocation?.Credited??SlotCredit(slotIndex),
                StockLabel=allocation==null?WikiUi.T("库存分配","Stock allocation"):checkedCoverage==ChestCoverage.OpenOnly && allocation.ObservedChestStock is int qty?$"本轮分配（当前箱实有{qty}）":WikiUi.T("本轮分配","Allocated now"),CoverageProvider=Coverage
            };
            ingredientSlots.Add(slot);
            Append(slot);
        }

        foreach (int tileId in recipe.Stations)
        {
            int capturedTile = tileId;
            var slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Tile, VanillaId: capturedTile),
                size: 30f,
                fallbackTooltip: WikiUi.T("制作站：","Stations: ") + VanillaWikiTheme.GetTileDisplayName(capturedTile) + "\n"+RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(TileId: capturedTile)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ? ()=>onNavigate(new WikiLinkTarget(TileId: capturedTile)):null);
            stationSlots.Add(slot);
            Append(slot);
        }
        hasStations = stationSlots.Count > 0;

        if (recipe.Conditions.Count > 0)
        {
            var inlines = new List<WikiInline> { new TextInline(WikiUi.T("条件：","Conditions: "), HexColor: "#A4B3D6") };
            foreach (string cond in recipe.Conditions)
                inlines.Add(new BadgeInline(cond, "#9FCDF0"));
            conditionFlow = new InlineFlowElement(inlines, onNavigate, 0.75f);
            Append(conditionFlow);
        }
    }

    public float Reflow(float availableWidth)
    {
        float x = 8f;
        float y = selected ? 30f : 8f;
        resultSlot.Left.Set(x, 0f);
        resultSlot.Top.Set(y, 0f);
        x += 42f;
        arrowX = x;
        x += 26f;

        foreach (NativeIconSlot slot in ingredientSlots)
        {
            if (x + 38f > availableWidth - 8f)
            {
                x = 76f;
                y += 40f;
            }
            slot.Left.Set(x, 0f);
            slot.Top.Set(y + 1f, 0f);
            x += 38f;
        }

        if (hasStations)
        {
            if (x + 56f + stationSlots.Count * 34f > availableWidth - 8f)
            {
                x = 8f;
                y += 42f;
            }
            else
            {
                x += 8f;
            }
            stationLabelX = x;
            x += 22f;
            foreach (NativeIconSlot st in stationSlots)
            {
                st.Left.Set(x, 0f);
                st.Top.Set(y + 3f, 0f);
                x += 34f;
            }
        }

        float totalH = y + 42f;
        if (conditionFlow is not null)
        {
            float ch = conditionFlow.Reflow(Math.Max(80f, availableWidth - 16f));
            conditionFlow.Left.Set(8f, 0f);
            conditionFlow.Top.Set(totalH, 0f);
            totalH += ch + 6f;
        }
        float buttonWidth = Math.Min(108f, (availableWidth - 20f) / 2f);
        planButton.Left.Set(8f,0); planButton.Top.Set(totalH,0);
        todoButton.Left.Set(12f + buttonWidth,0); todoButton.Top.Set(totalH,0);
        planButton.Width.Set(buttonWidth,0); planButton.Height.Set(24f,0);
        todoButton.Width.Set(buttonWidth,0); todoButton.Height.Set(24f,0);
        if(planButton.Parent!=null)totalH+=30f;

        Width.Set(availableWidth, 0f);
        Height.Set(totalH, 0f);
        return totalH;
    }

    private IReadOnlyDictionary<int,int>? lastInventory;
    private long[] allocation=[];
    private bool ready;
    private RecipeTree? planningTree;
    private int planningIndex;
    private RecipeTree.State[]? planningStates;
    internal void BindPlanningNode(IWikiRepository repo,PlannerNode node)
    {
        var pos=node.MaterialRequirement?.Position;
        var root=pos==null?repo.ResolveLink(new(ItemId:recipe.ResultId)):repo.GetById(pos.Root);
        var rootRecipe=pos==null?recipe:RecipeRoute.Find(root?.RuntimeData?.Item,pos.Key);
        if(root==null || rootRecipe==null)return;
        var tree=RecipeTree.Restore(repo,root,rootRecipe,pos?.Count??node.Count,pos?.Signature);
        int index=pos?.Index??0;
        if(index<0 || index>=tree.Nodes.Count || pos!=null && tree.Signature!=pos.Signature ||
            tree.Nodes[index].Recipe is not {} selected || RecipeRoute.Key(selected)!=RecipeRoute.Key(recipe))return;
        planningTree=tree;planningIndex=index;
        foreach(int i in Enumerable.Range(1,tree.Nodes.Count-1).Where(i=>tree.Nodes[i].Parent==index))
        {
            var slot=ingredientSlots[tree.Nodes[i].Slot];
            slot.RequiredCountProvider=()=>PlanningStates()[i].Needed;
            slot.OwnedCountProvider=()=>PlanningStates()[i].Owned;
            slot.StockLabel=WikiUi.T("本路线分配","For this route");
        }
        resultSlot.RequiredCountProvider=()=>(int)Math.Min(int.MaxValue,(long)PlanningStates()[index].Crafts*recipe.Stack);
    }
    private RecipeTree.State[] PlanningStates()
    {
        var inventory=TerrariaInventory.Counts;
        if(planningStates==null || !ReferenceEquals(lastInventory,inventory))
        {
            planningStates=planningTree!.Allocate(inventory);lastInventory=inventory;
        }
        return planningStates;
    }
    private int SlotCredit(int index){HasAllIngredients();return (int)allocation[index];}
    private bool HasAllIngredients()
    {
        if(planningTree!=null)return PlanningStates()[planningIndex].DirectReady;
        if(checkedStep!=null)return checkedStep.Materials.All(m=>m.Credited>=m.Needed);
        var inventory=TerrariaInventory.Counts;
        if(!ReferenceEquals(lastInventory,inventory))
        {
            allocation=RecipeMaterials.Allocate(recipe.Ingredients,inventory,1);
            ready=recipe.Ingredients.Select((ing,i)=>allocation[i]>=ing.Stack).All(covered=>covered);
            lastInventory=inventory;
        }
        return ready;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        bool craftable = HasAllIngredients();
        if(craftable)CheckSupply();
        bool caution=!gameListsRecipe && (stationMissing||needsPickup||recipe.Conditions.Count>0);
        Color ok=caution?Color.Khaki:new Color(128,244,162);
        Color border = craftable ? ok * 0.85f : VanillaWikiTheme.WindowBorder;
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, border);
        if (selected)
            VanillaWikiTheme.DrawBorderedText(spriteBatch,WikiUi.T("当前规划所选配方","Selected recipe"),new Vector2(rect.X+8,rect.Y+5),VanillaWikiTheme.AccentGold,0.72f);
        if(!craftable && Coverage() is var scope && scope!=ChestCoverage.Complete)
        {
            string status=KnownMaterialCounts.Label(scope);
            float width=VanillaWikiTheme.MeasureText(status,0.66f).X;
            VanillaWikiTheme.DrawBorderedText(spriteBatch,status,new Vector2(rect.Right-width-8,rect.Y+4),Color.Khaki,0.66f);
        }
        if (craftable)
        {
            spriteBatch.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value,
                new Rectangle(rect.X + 2, rect.Y + 3, 3, Math.Max(1, rect.Height - 6)),
                ok);
            string tag = gameListsRecipe?WikiUi.T("✓ 可制作","✓ Can craft"):
                needsPickup?WikiUi.T("核对供料","Check supply"):stationMissing?WikiUi.T("需制作站","Need station"):
                recipe.Conditions.Count>0?WikiUi.T("核对条件","Conditions"):WikiUi.T("✓ 材料齐", "✓ Inputs ready");
            Vector2 sz = VanillaWikiTheme.MeasureText(tag, 0.66f);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, tag, new Vector2(rect.Right - sz.X - 8, rect.Y + 4), ok, 0.66f);
        }
        VanillaWikiTheme.DrawBorderedText(spriteBatch, "←", new Vector2(rect.X + arrowX + 4, rect.Y + resultSlot.Top.Pixels + 7), VanillaWikiTheme.AccentGold, 0.9f);
        if (hasStations && stationSlots.Count > 0)
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, "@", new Vector2(rect.X + stationLabelX + 3, rect.Y + stationSlots[0].Top.Pixels + 4), VanillaWikiTheme.TextMuted, 0.85f);
        }
    }
}

internal sealed class UsedInGridElement : UIElement, IReflowableElement
{
    private readonly IReadOnlyList<RecipeProduct> products;
    private readonly Dictionary<int, NativeIconSlot> slots = [];
    private readonly Func<RecipeProduct, NativeIconSlot> createSlot;
    private readonly List<NativeIconSlot> visibleSlots = [];
    private readonly Action onLayoutChanged;
    private readonly VanillaSearchInput? filterInput;
    private bool expanded;
    private Rectangle toggleRect;
    private const int CollapsedLimit = 24;

    public UsedInGridElement(
        IReadOnlyList<RecipeProduct> products, int materialId,
        Action<WikiLinkTarget> onNavigate,
        Action<WikiLinkTarget> onPickToTrail,
        Action onLayoutChanged,
        SlotContext context)
    {
        this.onLayoutChanged = onLayoutChanged;
        this.products = products;
        createSlot = product =>
        {
            var r = product.Recipes[0];
            int id = product.ResultId;
            string name = VanillaWikiTheme.GetItemDisplayName(id);
            string ingSummary = string.Join(" + ", r.Ingredients.Take(4).Select(ing =>
                $"{VanillaWikiTheme.GetItemDisplayName(ing.Alternatives.Contains(materialId) ? materialId : ing.ItemId)}{(ing.Stack > 1 ? $"×{ing.Stack}" : "")}"));
            if (r.Ingredients.Count > 4)
                ingSummary += " …";
            string tip = $"{name}\n{WikiUi.T("配方", "Recipe")} 1 / {product.Recipes.Count} · {ingSummary}\n{RuntimeDataCardBuilder.Hint(context)}";
            return new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: id),
                size: 36f,
                stack: r.Stack,
                fallbackTooltip: tip,
                onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: id)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: id)) : null);
        };

        if (products.Count > CollapsedLimit)
        {
            filterInput = new VanillaSearchInput { Placeholder = WikiUi.T("筛选上位成品（名称/拼音）...","Filter products by name...") };
            filterInput.Height.Set(26f, 0f);
            Append(filterInput);
            filterInput.OnTextChanged += _ =>
            {
                SyncVisibleSlots();
                onLayoutChanged();
            };
        }

        SyncVisibleSlots();
    }

    internal (bool Expanded, string Filter) ReadGrid() => (expanded, filterInput?.Text ?? "");
    internal void RestoreGrid(bool all, string filter)
    {
        if (ReadGrid() == (all,filter)) return;
        expanded = all;
        filterInput?.SetText(filter, false);
        SyncVisibleSlots();
    }

    private void SyncVisibleSlots()
    {
        foreach (var slot in visibleSlots)
            slot.Remove();
        visibleSlots.Clear();

        string q = filterInput?.Text?.Trim() ?? "";
        var matches = q.Length == 0 ? null : WikiFacade.Instance?.SearchIndex.MatchItemIds(q, products.Select(p => p.ResultId));
        foreach (var product in products)
        {
            int id = product.ResultId;
            if (q.Length > 0 && !(matches?.Contains(id) ?? VanillaWikiTheme.GetItemDisplayName(id).Contains(q, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!slots.TryGetValue(id, out var slot))
                slots[id] = slot = createSlot(product);
            visibleSlots.Add(slot);
            Append(slot);
            if (q.Length == 0 && !expanded && visibleSlots.Count == CollapsedLimit)
                break;
        }
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if (toggleRect == Rectangle.Empty)
            return;
        Rectangle dims = GetDimensions().ToRectangle();
        Point local = new((int)evt.MousePosition.X - dims.X, (int)evt.MousePosition.Y - dims.Y);
        if (toggleRect.Contains(local))
        {
            expanded = !expanded;
            SyncVisibleSlots();
            SoundEngine.PlaySound(SoundID.MenuTick);
            onLayoutChanged();
        }
    }

    public float Reflow(float availableWidth)
    {
        float y = 2f;
        if (filterInput is not null)
        {
            filterInput.Left.Set(2f, 0f);
            filterInput.Top.Set(y, 0f);
            filterInput.Width.Set(Math.Max(120f, availableWidth - 6f), 0f);
            y += 32f;
        }

        bool filtering = !string.IsNullOrWhiteSpace(filterInput?.Text);
        int count = visibleSlots.Count;
        float x = 2f;
        for (int i = 0; i < count; i++)
        {
            if (x + 40f > availableWidth)
            {
                x = 2f;
                y += 40f;
            }
            visibleSlots[i].Left.Set(x, 0f);
            visibleSlots[i].Top.Set(y, 0f);
            x += 40f;
        }
        float total = count > 0 ? y + 40f : y + 24f;
        if (!filtering && products.Count > CollapsedLimit)
        {
            toggleRect = new Rectangle(2, (int)total + 4, 158, 24);
            total += 32f;
        }
        else
        {
            toggleRect = Rectangle.Empty;
        }
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        if (visibleSlots.Count == 0 && !string.IsNullOrWhiteSpace(filterInput?.Text))
        {
            Rectangle dims = GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("未找到匹配的上位成品。","No matching products."), new Vector2(dims.X + 6, dims.Y + 38), VanillaWikiTheme.TextMuted, 0.74f);
        }
        if (toggleRect != Rectangle.Empty)
        {
            Rectangle dims = GetDimensions().ToRectangle();
            Rectangle btn = new(dims.X + toggleRect.X, dims.Y + toggleRect.Y, toggleRect.Width, toggleRect.Height);
            bool hover = btn.Contains(Main.MouseScreen.ToPoint());
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, btn, hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg, VanillaWikiTheme.WindowBorder);
            string label = expanded ? WikiUi.T("收起产物列表","Hide products") : $"展开全部（共 {products.Count} 种）";
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, label, btn, VanillaWikiTheme.AccentGold, 0.74f);
        }
    }
}

internal sealed class ShimmerPanelElement : UIElement, IReflowableElement
{
    private readonly List<NativeIconSlot> fromSlots = [];
    private readonly NativeIconSlot selfSlot;
    private readonly NativeIconSlot? toSlot;
    private float arrow1X;
    private float arrow2X;

    public ShimmerPanelElement(int selfId, List<int> fromIds, int? toId, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail,SlotContext context)
    {
        foreach (int id in fromIds)
        {
            int captured = id;
            var slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: captured),
                size: 36f,
                fallbackTooltip: WikiUi.T("投入微光：","Shimmer input: ") + VanillaWikiTheme.GetItemDisplayName(captured) + "\n"+RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: captured)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ? ()=>onNavigate(new WikiLinkTarget(ItemId: captured)):null);
            fromSlots.Add(slot);
            Append(slot);
        }

        selfSlot = new NativeIconSlot(
            new WikiIconRef(WikiIconKind.Item, VanillaId: selfId),
            size: 38f,
            goldenFrame: true,
            fallbackTooltip: VanillaWikiTheme.GetItemDisplayName(selfId));
        Append(selfSlot);

        if (toId.HasValue)
        {
            int target = toId.Value;
            toSlot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: target),
                size: 36f,
                fallbackTooltip: WikiUi.T("微光转化为：","Shimmer output: ") + VanillaWikiTheme.GetItemDisplayName(target),
                onActivated: () => (context == SlotContext.Encyclopedia ? onPickToTrail : onNavigate)(new WikiLinkTarget(ItemId: target)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: target)) : null);
            Append(toSlot);
        }
    }

    public float Reflow(float availableWidth)
    {
        float x = 8f;
        float y = 8f;
        arrow1X = -1f;
        arrow2X = -1f;

        if (fromSlots.Count > 0)
        {
            foreach (NativeIconSlot slot in fromSlots)
            {
                slot.Left.Set(x, 0f);
                slot.Top.Set(y, 0f);
                x += 40f;
            }
            arrow1X = x;
            x += 28f;
        }

        selfSlot.Left.Set(x, 0f);
        selfSlot.Top.Set(y - 1f, 0f);
        x += 44f;

        if (toSlot is not null)
        {
            arrow2X = x;
            x += 28f;
            toSlot.Left.Set(x, 0f);
            toSlot.Top.Set(y, 0f);
        }

        float total = 54f;
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder);
        Color shimmerCol = new(210, 152, 255);
        if (arrow1X >= 0f)
            VanillaWikiTheme.DrawBorderedText(spriteBatch, "→", new Vector2(rect.X + arrow1X + 4, rect.Y + 15), shimmerCol, 0.9f);
        if (arrow2X >= 0f)
            VanillaWikiTheme.DrawBorderedText(spriteBatch, "→", new Vector2(rect.X + arrow2X + 4, rect.Y + 15), shimmerCol, 0.9f);
    }
}

internal sealed class DropEntryRowElement : UIElement, IReflowableElement
{
    private readonly NativeIconSlot slot;
    private readonly InlineFlowElement textFlow;

    public DropEntryRowElement(WikiDrop drop, bool showNpc, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail,SlotContext context)
    {
        if (showNpc)
        {
            string name = VanillaWikiTheme.GetNpcDisplayName(drop.NpcId);
            slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Npc, VanillaId: drop.NpcId),
                size: 32f,
                fallbackTooltip: name + "\n"+RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(NpcId: drop.NpcId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ? ()=>onNavigate(new WikiLinkTarget(NpcId: drop.NpcId)):null);

            var inlines = new List<WikiInline>
            {
                new LinkInline(name, new WikiLinkTarget(NpcId: drop.NpcId)),
                new TextInline($"  {FormatCount(drop.Min, drop.Max)} · "),
                new BadgeInline(VanillaWikiTheme.FormatDropRate(drop.Rate), "#FFE745")
            };
            foreach (string cond in drop.Conditions)
                inlines.Add(new BadgeInline(cond, "#9FCDF0"));
            textFlow = new InlineFlowElement(inlines, onNavigate, 0.78f);
        }
        else
        {
            string name = VanillaWikiTheme.GetItemDisplayName(drop.ItemId);
            slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: drop.ItemId),
                size: 32f,
                stack: drop.Min == drop.Max ? drop.Min : 1,
                fallbackTooltip: name + "\n"+RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: drop.ItemId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ? ()=>onNavigate(new WikiLinkTarget(ItemId: drop.ItemId)):null);

            var inlines = new List<WikiInline>
            {
                new LinkInline(name, new WikiLinkTarget(ItemId: drop.ItemId)),
                new TextInline($"  {FormatCount(drop.Min, drop.Max)} · "),
                new BadgeInline(VanillaWikiTheme.FormatDropRate(drop.Rate), "#FFE745")
            };
            foreach (string cond in drop.Conditions)
                inlines.Add(new BadgeInline(cond, "#9FCDF0"));
            textFlow = new InlineFlowElement(inlines, onNavigate, 0.78f);
        }

        Append(slot);
        Append(textFlow);
    }

    public DropEntryRowElement(WikiShopOffer offer, bool showNpc, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail, SlotContext context)
    {
        string priceText = offer.Price > 0 ? VanillaWikiTheme.FormatCoins(offer.Price) : WikiUi.T("特殊售价", "Special Price");
        if (showNpc)
        {
            string name = VanillaWikiTheme.GetNpcDisplayName(offer.NpcId);
            slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Npc, VanillaId: offer.NpcId),
                size: 32f,
                fallbackTooltip: name + "\n" + RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(NpcId: offer.NpcId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(NpcId: offer.NpcId)) : null);
            var inlines = new List<WikiInline>
            {
                new LinkInline(name, new WikiLinkTarget(NpcId: offer.NpcId)),
                new TextInline("  "),
                new BadgeInline(priceText, "#FFE745")
            };
            foreach (string cond in offer.Conditions)
                inlines.Add(new BadgeInline(cond, "#9FCDF0"));
            textFlow = new InlineFlowElement(inlines, onNavigate, 0.78f);
        }
        else
        {
            string name = VanillaWikiTheme.GetItemDisplayName(offer.ItemId);
            slot = new NativeIconSlot(
                new WikiIconRef(WikiIconKind.Item, VanillaId: offer.ItemId),
                size: 32f,
                fallbackTooltip: name + "\n" + RuntimeDataCardBuilder.Hint(context),
                onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: offer.ItemId)),
                onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: offer.ItemId)) : null);
            var inlines = new List<WikiInline>
            {
                new LinkInline(name, new WikiLinkTarget(ItemId: offer.ItemId)),
                new TextInline("  "),
                new BadgeInline(priceText, "#FFE745")
            };
            foreach (string cond in offer.Conditions)
                inlines.Add(new BadgeInline(cond, "#9FCDF0"));
            textFlow = new InlineFlowElement(inlines, onNavigate, 0.78f);
        }
        Append(slot);
        Append(textFlow);
    }

    public DropEntryRowElement(WikiContainerDrop drop, bool showContainer, Action<WikiLinkTarget> onNavigate, Action<WikiLinkTarget> onPickToTrail, SlotContext context)
    {
        int targetItemId = showContainer ? drop.ContainerItemId : drop.ItemId;
        string name = VanillaWikiTheme.GetItemDisplayName(targetItemId);
        slot = new NativeIconSlot(
            new WikiIconRef(WikiIconKind.Item, VanillaId: targetItemId),
            size: 32f,
            stack: !showContainer && drop.Min == drop.Max ? drop.Min : 1,
            fallbackTooltip: name + "\n" + RuntimeDataCardBuilder.Hint(context),
            onActivated: () => onPickToTrail(new WikiLinkTarget(ItemId: targetItemId)),
            onRightActivated: context is SlotContext.Encyclopedia or SlotContext.Comparison ?  () => onNavigate(new WikiLinkTarget(ItemId: targetItemId)) : null);

        var inlines = new List<WikiInline>
        {
            new LinkInline(name, new WikiLinkTarget(ItemId: targetItemId)),
            new TextInline($"  {FormatCount(drop.Min, drop.Max)} · "),
            new BadgeInline(VanillaWikiTheme.FormatDropRate(drop.Rate), "#FFE745")
        };
        foreach (string cond in drop.Conditions)
            inlines.Add(new BadgeInline(cond, "#9FCDF0"));
        textFlow = new InlineFlowElement(inlines, onNavigate, 0.78f);

        Append(slot);
        Append(textFlow);
    }

    private static string FormatCount(int min, int max) => min == max ? $"×{min}" : $"×{min}~{max}";

    public float Reflow(float availableWidth)
    {
        slot.Left.Set(6f, 0f);
        slot.Top.Set(4f, 0f);
        float textH = textFlow.Reflow(Math.Max(80f, availableWidth - 48f));
        textFlow.Left.Set(44f, 0f);
        textFlow.Top.Set(8f, 0f);
        float total = Math.Max(40f, textH + 14f);
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder);
    }
}

internal sealed class SimpleSlotWrapGrid : UIElement, IReflowableElement
{
    private readonly List<NativeIconSlot> slots;

    public SimpleSlotWrapGrid(List<NativeIconSlot> slots)
    {
        this.slots = slots;
        foreach (NativeIconSlot s in slots)
            Append(s);
    }

    public float Reflow(float availableWidth)
    {
        float x = 2f;
        float y = 2f;
        foreach (NativeIconSlot slot in slots)
        {
            if (x + slot.Width.Pixels + 4f > availableWidth)
            {
                x = 2f;
                y += slot.Height.Pixels + 4f;
            }
            slot.Left.Set(x, 0f);
            slot.Top.Set(y, 0f);
            x += slot.Width.Pixels + 4f;
        }
        float total = slots.Count > 0 ? y + 42f : 24f;
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }
}
