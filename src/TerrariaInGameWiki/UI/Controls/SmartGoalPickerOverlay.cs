using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed record SmartGoalSelection(
    string Title,
    WikiEntry? Entry,
    int? ItemId,
    int? NpcId,
    int Count);

/// <summary>
/// Universal smart goal/entity picker used across Todo (tasks, subtasks, sub-subtasks) and Planner (related nodes):
/// - Contextual recommendations based on parent entity (materials, stations, upgrades, drops, stage picks)
/// - Live Chinese / English / Pinyin autocomplete with native icons
/// - Smart quantity stepper shown automatically for stackable non-weapon/non-equipment items
/// </summary>
internal sealed class SmartGoalPickerOverlay : UIElement
{
    private sealed record Candidate(
        string Title,
        string SubLabel,
        string Tag,
        WikiEntry Entry,
        int? ItemId,
        int? NpcId,
        int DefaultCount);

    private readonly WikiFacade facade;
    private readonly string headerTitle;
    private readonly Action<SmartGoalSelection> onConfirm;
    private readonly Action onClose;

    private readonly VanillaSearchInput searchInput;
    private readonly List<Candidate> recommended = [];
    private readonly List<Candidate> results = [];
    private readonly List<(Rectangle Rect, Action OnClick, WikiIconRef? Icon, string? Tip)> clickZones = [];

    private Candidate? selectedCandidate;
    private int quantity = 1;
    private int highlightIndex;
    private int firstVisible;
    private const int RowsTop = 96, RowHeight = 34, FooterHeight = 44;
    private bool prevUp, prevDown, prevTab;

    public bool IsInputFocused => searchInput.Focused;

    public SmartGoalPickerOverlay(
        WikiFacade facade,
        string headerTitle,
        WikiEntry? parentContext,
        Action<SmartGoalSelection> onConfirm,
        Action onClose, string? selectedRecipe=null)
    {
        this.facade = facade;
        this.headerTitle = headerTitle;
        this.onConfirm = onConfirm;
        this.onClose = onClose;

        searchInput = new VanillaSearchInput
        {
            Placeholder = WikiUi.T("搜索物品/Boss（支持拼音首字母如 tlr）或输入自定义名称...","Find an item or boss, or enter a custom name...")
        };
        searchInput.Left.Set(12f, 0f);
        searchInput.Top.Set(38f, 0f);
        searchInput.Height.Set(32f, 0f);
        searchInput.OnTextChanged += _ => RefreshResults();
        searchInput.OnSubmitted += _ => ConfirmCurrent();
        Append(searchInput);

        BuildRecommendations(parentContext,selectedRecipe);
        RefreshResults();
    }

    public void FocusInput() => searchInput.Focus();
    public void BlurInput() => searchInput.Blur();

    public static bool SupportsQuantityAdjustment(WikiEntry? entry, int? itemId)
    {
        if (entry?.RuntimeData?.Item is { } item)
        {
            if (item.Category is WikiItemCategory.Weapon or WikiItemCategory.Equipment)
                return false;
            if (item.ItemId > 0 && ContentSamples.ItemsByType.TryGetValue(item.ItemId, out Item? sample))
                return sample.maxStack > 1 && sample.damage <= 0 && sample.defense <= 0 && !sample.accessory;
            return true;
        }
        if (itemId is int id && id > 0 && ContentSamples.ItemsByType.TryGetValue(id, out Item? s))
            return s.maxStack > 1 && s.damage <= 0 && s.defense <= 0 && !s.accessory;
        return false;
    }

    private void BuildRecommendations(WikiEntry? parent,string? selectedRecipe)
    {
        recommended.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddEntry(WikiEntry? entry, string tag, int defaultCount = 1)
        {
            if (entry is null || !seen.Add(entry.Id))
                return;
            int? itemId = entry.RuntimeData?.Item?.ItemId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Item ? entry.PrimaryIcon.ResolvedId : null);
            int? npcId = entry.RuntimeData?.Npc?.NpcId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Npc ? entry.PrimaryIcon.ResolvedId : null);
            string sub = VanillaWikiTheme.GetKindLabel(entry.Kind);
            recommended.Add(new Candidate(entry.Title, sub, tag, entry, itemId, npcId, Math.Max(1, defaultCount)));
        }

        if (parent is not null)
        {
            seen.Add(parent.Id);
            if (parent.RuntimeData?.Item is { } item)
            {
                // 1. Direct crafting ingredients (with exact recipe count!)
                var recipe = selectedRecipe == null ? item.CraftedFrom.FirstOrDefault() : RecipeRoute.Find(item,selectedRecipe);
                if (recipe != null)
                {
                    foreach (Ingredient ing in recipe.Ingredients.Take(6))
                        TryAddEntry(facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: ing.ItemId)), WikiUi.T("材料","Material"), ing.Stack);
                    foreach (int tileId in recipe.Stations.Take(2))
                        TryAddEntry(facade.Repository.ResolveLink(new WikiLinkTarget(TileId: tileId)), WikiUi.T("制作站","Station"), 1);
                }
                // 2. Top upgrade products (UsedIn)
                int beforeProducts = recommended.Count;
                foreach (var product in RecipeProduct.Group(item.UsedIn))
                {
                    TryAddEntry(facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: product.ResultId)), WikiUi.T("上位","Used in"), 1);
                    if (recommended.Count - beforeProducts == 3)
                        break;
                }
                // 3. Top drop sources
                foreach (WikiDrop drop in item.DroppedBy.Take(2))
                    TryAddEntry(facade.Repository.ResolveLink(new WikiLinkTarget(NpcId: drop.NpcId)), WikiUi.T("掉落源","Dropped by"), 1);
            }
            else if (parent.RuntimeData?.Npc is { } npc)
            {
                // 1. Primary drops of this Boss/NPC
                foreach (WikiDrop drop in npc.Drops.Where(d => d.Rate >= 0.01f && !d.Conditions.Contains(WikiUi.T("全局掉落","Global drops"))).Take(5))
                    TryAddEntry(facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: drop.ItemId)), WikiUi.T("掉落","Drops"), Math.Max(1, drop.Min));
                // 2. Current stage recommended weapons/items to prepare for this Boss
                foreach (SearchHit h in facade.GetCurrentStageRecommendations(6))
                {
                    if (recommended.Count >= 9) break;
                    if (h.Kind == WikiEntryKind.Item)
                        TryAddEntry(facade.Repository.GetById(h.EntryId), WikiUi.T("备战","Prepare"), 1);
                }
            }
        }

        // Fill remaining slots with current stage recommendations if few contextual picks
        if (recommended.Count < 4)
        {
            foreach (SearchHit h in facade.GetCurrentStageRecommendations(8))
            {
                if (recommended.Count >= 8) break;
                TryAddEntry(facade.Repository.GetById(h.EntryId), WikiUi.T("时期推荐","Tier Guide"), 1);
            }
        }
    }

    private void RefreshResults()
    {
        results.Clear();
        highlightIndex = 0;
        firstVisible = 0;
        string q = searchInput.Text.Trim();
        if (selectedCandidate is not null && !string.Equals(selectedCandidate.Title, q, StringComparison.OrdinalIgnoreCase))
            selectedCandidate = null;
        if (string.IsNullOrEmpty(q))
        {
            results.AddRange(recommended);
            return;
        }

        IReadOnlyList<SearchHit> hits = facade.Search(q, limit: 12);
        foreach (SearchHit h in hits)
        {
            if (facade.Repository.GetById(h.EntryId) is not { } entry)
                continue;
            int? itemId = entry.RuntimeData?.Item?.ItemId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Item ? entry.PrimaryIcon.ResolvedId : null);
            int? npcId = entry.RuntimeData?.Npc?.NpcId ?? (entry.PrimaryIcon?.Kind == WikiIconKind.Npc ? entry.PrimaryIcon.ResolvedId : null);
            results.Add(new Candidate(entry.Title, VanillaWikiTheme.GetKindLabel(entry.Kind), h.MatchedReason, entry, itemId, npcId, 1));
        }
    }

    private static int RowsThatFit(Rectangle rect) => Math.Max(1, (rect.Height - FooterHeight - 8 - RowsTop) / RowHeight);

    public override void ScrollWheel(UIScrollWheelEvent evt)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        int capacity = RowsThatFit(rect);
        var point = evt.MousePosition.ToPoint();
        if (!rect.Contains(point) || point.Y < rect.Y + RowsTop || point.Y >= rect.Bottom - FooterHeight || results.Count <= capacity)
        {
            base.ScrollWheel(evt);
            return;
        }
        firstVisible = Math.Clamp(firstVisible - Math.Sign(evt.ScrollWheelValue), 0, results.Count - capacity);
        highlightIndex = Math.Clamp(highlightIndex, firstVisible, firstVisible + capacity - 1);
    }

    private void SelectCandidate(Candidate cand, bool fillSearchBox)
    {
        selectedCandidate = cand;
        quantity = SupportsQuantityAdjustment(cand.Entry, cand.ItemId) ? Math.Max(1, cand.DefaultCount) : 1;
        if (fillSearchBox)
            searchInput.SetText(cand.Title, notify: false);
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void ConfirmCurrent()
    {
        if (selectedCandidate is { } sel)
        {
            int count = SupportsQuantityAdjustment(sel.Entry, sel.ItemId) ? Math.Clamp(quantity, 1, 9999) : 1;
            onConfirm(new SmartGoalSelection(sel.Title, sel.Entry, sel.ItemId, sel.NpcId, count));
            return;
        }

        string text = searchInput.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (results.Count > 0)
            {
                Candidate first = results[Math.Clamp(highlightIndex, 0, results.Count - 1)];
                int count = SupportsQuantityAdjustment(first.Entry, first.ItemId) ? Math.Clamp(first.DefaultCount, 1, 9999) : 1;
                onConfirm(new SmartGoalSelection(first.Title, first.Entry, first.ItemId, first.NpcId, count));
            }
            return;
        }

        // If text exactly matches the highlighted or first autocomplete candidate, bind that entity automatically!
        Candidate? exact = results.FirstOrDefault(r => string.Equals(r.Title, text, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            int count = SupportsQuantityAdjustment(exact.Entry, exact.ItemId) ? Math.Clamp(quantity, 1, 9999) : 1;
            onConfirm(new SmartGoalSelection(exact.Title, exact.Entry, exact.ItemId, exact.NpcId, count));
            return;
        }

        // Otherwise allow free custom text task/subtask
        onConfirm(new SmartGoalSelection(text, null, null, null, 1));
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        Rectangle rect = GetDimensions().ToRectangle();
        searchInput.Width.Set(Math.Max(120f, rect.Width - 24f), 0f);

        if (searchInput.Focused && results.Count > 0 && WikiTextField.Active?.ImeOwnsKeys != true)
        {
            KeyboardState kb = Keyboard.GetState();
            bool up = kb.IsKeyDown(Keys.Up);
            bool down = kb.IsKeyDown(Keys.Down);
            bool tab = kb.IsKeyDown(Keys.Tab);

            if (up && !prevUp)
                highlightIndex = (highlightIndex - 1 + results.Count) % results.Count;
            if (down && !prevDown)
                highlightIndex = (highlightIndex + 1) % results.Count;
            if (tab && !prevTab)
            {
                Candidate pick = results[Math.Clamp(highlightIndex, 0, results.Count - 1)];
                SelectCandidate(pick, fillSearchBox: true);
            }

            prevUp = up;
            prevDown = down;
            prevTab = tab;
        }
        else
        {
            prevUp = prevDown = prevTab = false;
        }
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        Point pt = evt.MousePosition.ToPoint();
        for (int i = clickZones.Count - 1; i >= 0; i--)
        {
            if (clickZones[i].Rect.Contains(pt))
            {
                clickZones[i].OnClick();
                return;
            }
        }
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        clickZones.Clear();
        Rectangle rect = GetDimensions().ToRectangle();
        Point mouse = Main.MouseScreen.ToPoint();

        VanillaWikiTheme.DrawShadow(spriteBatch, rect, spread: 6, alpha: 0.42f);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.WindowSurface, VanillaWikiTheme.AccentGold, VanillaWikiTheme.WindowInnerBorder);

        Rectangle header = new(rect.X + 2, rect.Y + 2, rect.Width - 4, 30);
        VanillaWikiTheme.DrawVerticalGradient(spriteBatch, header, new Color(42, 56, 112) * 0.98f, new Color(25, 34, 70) * 0.98f, bands: 6);
        VanillaWikiTheme.DrawBorderedText(spriteBatch, headerTitle, new Vector2(rect.X + 12, rect.Y + 7), VanillaWikiTheme.AccentGold, 0.80f);

        Rectangle closeRect = new(rect.Right - 28, rect.Y + 5, 22, 22);
        DrawBtn(spriteBatch, closeRect, "×", closeRect.Contains(mouse), false);
        clickZones.Add((closeRect, onClose, null, WikiUi.T("关闭 (Esc)","Close (Esc)")));

        // Section label
        int listTop = rect.Y + 76;
        int maxRows = RowsThatFit(rect);
        int maxStart = Math.Max(0, results.Count - maxRows);
        firstVisible = Math.Clamp(firstVisible, Math.Max(0, highlightIndex - maxRows + 1), Math.Min(highlightIndex, maxStart));
        string sectionLabel = string.IsNullOrWhiteSpace(searchInput.Text) ? WikiUi.T("关联推荐","Related") : WikiUi.T("搜索联想","Suggestions");
        if (results.Count > maxRows)
            sectionLabel += $"  {firstVisible + 1}–{firstVisible + maxRows} / {results.Count} · 滚轮翻看";
        sectionLabel += WikiUi.T("  · Tab 补全 · 回车确认","  · Tab completes · Enter confirms");
        VanillaWikiTheme.DrawBorderedText(spriteBatch, sectionLabel, new Vector2(rect.X + 14, listTop), VanillaWikiTheme.TextMuted, 0.68f);

        // Candidate list
        int rowY = rect.Y + RowsTop;

        for (int i = firstVisible; i < Math.Min(results.Count, firstVisible + maxRows); i++)
        {
            Candidate cand = results[i];
            Rectangle rowRect = new(rect.X + 12, rowY, rect.Width - 24, 30);
            bool isSel = selectedCandidate is not null && selectedCandidate.Entry.Id == cand.Entry.Id;
            bool isHi = i == highlightIndex;
            bool hover = rowRect.Contains(mouse);

            Color fill = isSel ? VanillaWikiTheme.CardSelected : (hover || isHi ? VanillaWikiTheme.CardHover : VanillaWikiTheme.CardAltBg);
            Color border = isSel ? VanillaWikiTheme.AccentGold : (isHi ? VanillaWikiTheme.LinkColor * 0.8f : VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, rowRect, fill, border);

            int tx = rowRect.X + 8;
            if (cand.Entry.PrimaryIcon is { Kind: not WikiIconKind.None } icon)
            {
                VanillaWikiTheme.DrawNativeIcon(spriteBatch, icon, new Rectangle(tx, rowRect.Y + 4, 22, 22), drawSlotFrame: false);
                tx += 28;
            }

            Color nameCol = isSel ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, cand.Title, new Vector2(tx, rowRect.Y + 6), nameCol, 0.76f);

            string rightTag = cand.DefaultCount > 1 ? $"{cand.Tag} ×{cand.DefaultCount}" : $"{cand.Tag} · {cand.SubLabel}";
            float tagW = VanillaWikiTheme.MeasureText(rightTag, 0.66f).X;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, rightTag, new Vector2(rowRect.Right - tagW - 10, rowRect.Y + 8), VanillaWikiTheme.LinkColor, 0.66f);

            Candidate captured = cand;
            int capturedIdx = i;
            clickZones.Add((rowRect, () =>
            {
                highlightIndex = capturedIdx;
                if (selectedCandidate is not null && selectedCandidate.Entry.Id == captured.Entry.Id)
                    ConfirmCurrent();
                else
                    SelectCandidate(captured, fillSearchBox: true);
            }, cand.Entry.PrimaryIcon, isSel ? WikiUi.T("再次点击立即添加","Click again to add") : $"点击选中「{cand.Title}」（并自动补全名称）"));

            rowY += RowHeight;
        }

        if (results.Count == 0 && !string.IsNullOrWhiteSpace(searchInput.Text))
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"未匹配到词条，按回车将直接添加自定义项：「{searchInput.Text.Trim()}」", new Vector2(rect.X + 14, rowY + 6), VanillaWikiTheme.TextSecondary, 0.74f);
        }

        // Bottom action bar: Smart quantity stepper (only for stackable non-equipment items!) + Confirm button
        int barY = rect.Bottom - FooterHeight;
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X + 2, barY, rect.Width - 4, 1), VanillaWikiTheme.DividerColor);

        bool showQty = selectedCandidate is not null && SupportsQuantityAdjustment(selectedCandidate.Entry, selectedCandidate.ItemId);
        if (showQty)
        {
            int qx = rect.X + 12;
            int qy = barY + 9;
            VanillaWikiTheme.DrawBorderedText(spriteBatch, WikiUi.T("数量:","Amount"), new Vector2(qx, qy + 4), VanillaWikiTheme.TextSecondary, 0.74f);
            qx += 42;

            Rectangle m10 = new(qx, qy, 32, 26); qx += 35;
            Rectangle m1 = new(qx, qy, 26, 26); qx += 29;
            Rectangle qtyBox = new(qx, qy, 46, 26); qx += 49;
            Rectangle p1 = new(qx, qy, 26, 26); qx += 29;
            Rectangle p10 = new(qx, qy, 32, 26);

            DrawBtn(spriteBatch, m10, "-10", m10.Contains(mouse), false);
            DrawBtn(spriteBatch, m1, "-", m1.Contains(mouse), false);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, qtyBox, VanillaWikiTheme.InputBg, VanillaWikiTheme.WindowBorder);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, quantity.ToString(), qtyBox, VanillaWikiTheme.AccentGold, 0.78f);
            DrawBtn(spriteBatch, p1, "+", p1.Contains(mouse), false);
            DrawBtn(spriteBatch, p10, "+10", p10.Contains(mouse), false);

            clickZones.Add((m10, () => { quantity = Math.Max(1, quantity - 10); SoundEngine.PlaySound(SoundID.MenuTick); }, null, WikiUi.T("减少 10 个","Remove 10")));
            clickZones.Add((m1, () => { quantity = Math.Max(1, quantity - 1); SoundEngine.PlaySound(SoundID.MenuTick); }, null, WikiUi.T("减少 1 个","Remove 1")));
            clickZones.Add((p1, () => { quantity = Math.Min(9999, quantity + 1); SoundEngine.PlaySound(SoundID.MenuTick); }, null, WikiUi.T("增加 1 个","Add 1")));
            clickZones.Add((p10, () => { quantity = Math.Min(9999, quantity + 10); SoundEngine.PlaySound(SoundID.MenuTick); }, null, WikiUi.T("增加 10 个","Add 10")));
        }
        else if (selectedCandidate is not null)
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, $"已选：{selectedCandidate.Title}", new Vector2(rect.X + 14, barY + 13), VanillaWikiTheme.AccentGold, 0.74f);
        }

        Rectangle confirmRect = new(rect.Right - 106, barY + 9, 94, 26);
        DrawBtn(spriteBatch, confirmRect, WikiUi.T("✓ 确认添加","✓ Add"), confirmRect.Contains(mouse), true);
        clickZones.Add((confirmRect, ConfirmCurrent, null, WikiUi.T("确认添加 (Enter)","Add (Enter)")));

        // Offer hover tooltip
        for (int i = clickZones.Count - 1; i >= 0; i--)
        {
            if (clickZones[i].Rect.Contains(mouse) && (clickZones[i].Icon is not null || !string.IsNullOrEmpty(clickZones[i].Tip)))
            {
                WikiHover.Offer(this, clickZones[i].Icon, clickZones[i].Tip);
                break;
            }
        }
    }

    private static void DrawBtn(SpriteBatch sb, Rectangle rect, string label, bool hover, bool gold)
    {
        Color fill = gold ? (hover ? VanillaWikiTheme.CardSelected : VanillaWikiTheme.ButtonHover) : (hover ? VanillaWikiTheme.ButtonHover : VanillaWikiTheme.ButtonBg);
        Color border = gold || hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.WindowBorder;
        VanillaWikiTheme.DrawVanillaBox(sb, rect, fill, border);
        VanillaWikiTheme.DrawCenteredButtonText(sb, label, rect, gold || hover ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextPrimary, 0.72f);
    }
}
