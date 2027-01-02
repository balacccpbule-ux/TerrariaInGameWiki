using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal interface IReflowableElement
{
    float Reflow(float availableWidth);
}

internal sealed class InlineFlowElement : UIElement, IReflowableElement
{
    private readonly IReadOnlyList<WikiInline> inlines;
    private readonly Action<WikiLinkTarget> onNavigate;
    private readonly float textScale;
    private readonly Color defaultColor;

    private readonly List<PlacedRun> runs = [];
    private readonly List<InteractiveHit> hitAreas = [];
    private float cachedWidth = -1f;
    private float computedHeight = 22f;

    private sealed record PlacedRun(
        float X,
        float Y,
        float Width,
        float Height,
        RunKind Kind,
        string Text,
        Color Color,
        WikiIconRef? Icon,
        WikiLinkTarget? LinkTarget,
        string? TooltipText,
        int LinkGroupId,bool Bold=false);

    private sealed record InteractiveHit(
        Rectangle LocalRect,
        WikiIconRef? Icon,
        WikiLinkTarget? LinkTarget,
        string? TooltipText,
        int LinkGroupId);

    private enum RunKind { Text, Icon, Badge }

    public InlineFlowElement(IReadOnlyList<WikiInline> inlines, Action<WikiLinkTarget> onNavigate, float textScale = 0.82f, Color? defaultColor = null)
    {
        this.inlines = inlines;
        this.onNavigate = onNavigate;
        this.textScale = textScale;
        this.defaultColor = defaultColor ?? VanillaWikiTheme.TextPrimary;
        Width.Set(0f, 1f);
        Height.Set(22f, 0f);
    }

    public float Reflow(float availableWidth)
    {
        float width = Math.Max(80f, availableWidth);
        if (Math.Abs(width - cachedWidth) < 0.5f && runs.Count > 0)
            return computedHeight;

        cachedWidth = width;
        runs.Clear();
        hitAreas.Clear();

        float lineHeight = Math.Max(22f, VanillaWikiTheme.MeasureText("测", textScale).Y + 4f);
        float x = 0f;
        float y = 0f;
        int nextLinkGroup = 1;

        void NewLine()
        {
            x = 0f;
            y += lineHeight;
        }

        void PlaceTextTokens(string text, Color color, WikiLinkTarget? linkTarget, WikiIconRef? tooltipIcon, string? tooltipText, int linkGroup,bool bold=false)
        {
            if (string.IsNullOrEmpty(text))
                return;

            foreach (string token in TokenizeForWrap(text).SelectMany(word=>
                word.Length>1 && VanillaWikiTheme.MeasureText(word,textScale).X>width
                    ? AdventureLayout.Wrap(word,width,textScale) : [word]))
            {
                if (token == "\n")
                {
                    NewLine();
                    continue;
                }

                Vector2 size = VanillaWikiTheme.MeasureText(token, textScale);
                float tokenW = size.X;
                if (x > 0.5f && x + tokenW > width)
                {
                    NewLine();
                    if (string.IsNullOrWhiteSpace(token))
                        continue;
                }

                runs.Add(new PlacedRun(x, y + 1f, tokenW, lineHeight - 2f, RunKind.Text, token, color, tooltipIcon, linkTarget, tooltipText, linkGroup,bold));
                if (linkTarget is not null || tooltipIcon is not null)
                {
                    hitAreas.Add(new InteractiveHit(
                        new Rectangle((int)x, (int)y, Math.Max(1, (int)Math.Ceiling(tokenW)), (int)lineHeight),
                        tooltipIcon,
                        linkTarget,
                        tooltipText,
                        linkGroup));
                }
                x += tokenW;
            }
        }

        foreach (WikiInline inline in inlines)
        {
            switch (inline)
            {
                case TextInline t:
                {
                    Color col = VanillaWikiTheme.ParseHexColor(t.HexColor, t.Bold ? VanillaWikiTheme.AccentGold : defaultColor);
                    PlaceTextTokens(t.Text, col, null, null, null, 0,t.Bold);
                    break;
                }

                case LinkInline l:
                {
                    int groupId = nextLinkGroup++;
                    string display = string.IsNullOrEmpty(l.DisplayText)
                        ? (WikiFacade.Instance?.Repository.ResolveLink(l.Target)?.Title ?? l.Target.Title ?? WikiUi.T("相关词条","Related entries"))
                        : l.DisplayText;
                    string tip = display;

                    if (l.LeadingIcon is not null && l.LeadingIcon.Kind != WikiIconKind.None)
                    {
                        float iconSize = lineHeight - 2f;
                        if (x > 0.5f && x + iconSize + 4f > width)
                            NewLine();
                        runs.Add(new PlacedRun(x, y + 1f, iconSize, iconSize, RunKind.Icon, "", Color.White, l.LeadingIcon, l.Target, tip, groupId));
                        hitAreas.Add(new InteractiveHit(
                            new Rectangle((int)x, (int)y, (int)iconSize, (int)lineHeight),
                            l.LeadingIcon,
                            l.Target,
                            tip,
                            groupId));
                        x += iconSize + 3f;
                    }

                    PlaceTextTokens(display, VanillaWikiTheme.ParseHexColor(l.HexColor,l.Bold?VanillaWikiTheme.AccentGold:VanillaWikiTheme.LinkColor), l.Target, l.LeadingIcon, tip, groupId,l.Bold);
                    break;
                }

                case IconInline ic:
                {
                    float iconSize = lineHeight - 1f;
                    WikiLinkTarget? target = VanillaWikiTheme.BuildTargetFromIcon(ic.Icon);
                    int groupId = target is not null ? nextLinkGroup++ : 0;
                    if (x > 0.5f && x + iconSize + 3f > width)
                        NewLine();

                    runs.Add(new PlacedRun(x, y, iconSize, iconSize, RunKind.Icon, ic.FallbackText ?? "", Color.White, ic.Icon, target, ic.FallbackText, groupId));
                    hitAreas.Add(new InteractiveHit(
                        new Rectangle((int)x, (int)y, (int)iconSize, (int)lineHeight),
                        ic.Icon,
                        target,
                        ic.FallbackText,
                        groupId));
                    x += iconSize + 3f;
                    break;
                }

                case BadgeInline b:
                {
                    string label = b.Label ?? "";
                    Vector2 textSize = VanillaWikiTheme.MeasureText(label, textScale * 0.88f);
                    float pillW = textSize.X + 12f;
                    float pillH = lineHeight - 3f;
                    if (x > 0.5f && x + pillW + 4f > width)
                        NewLine();

                    Color badgeCol = VanillaWikiTheme.ParseHexColor(b.HexColor, VanillaWikiTheme.AccentGold);
                    runs.Add(new PlacedRun(x, y + 1f, pillW, pillH, RunKind.Badge, label, badgeCol, null, null, null, 0));
                    x += pillW + 5f;
                    break;
                }
            }
        }

        computedHeight = Math.Max(lineHeight, y + lineHeight);
        Width.Set(width, 0f);
        Height.Set(computedHeight, 0f);
        return computedHeight;
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if(!AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))return;
        Rectangle dims = GetDimensions().ToRectangle();
        Point local = new((int)evt.MousePosition.X - dims.X, (int)evt.MousePosition.Y - dims.Y);

        foreach (InteractiveHit hit in hitAreas)
        {
            if (hit.LinkTarget is not null && hit.LocalRect.Contains(local))
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                onNavigate(hit.LinkTarget);
                return;
            }
        }
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle dims = GetDimensions().ToRectangle();
        if (cachedWidth < 0f && dims.Width > 0)
            Reflow(dims.Width);

        Point localMouse = new(Main.mouseX - dims.X, Main.mouseY - dims.Y);
        int hoveredLinkGroup = 0;
        InteractiveHit? hoveredHit = null;

        if (IsMouseHovering && AdventureLayout.ContainsVisible(this,Main.MouseScreen.ToPoint()))
        {
            foreach (InteractiveHit hit in hitAreas)
            {
                if (hit.LocalRect.Contains(localMouse))
                {
                    hoveredHit = hit;
                    hoveredLinkGroup = hit.LinkGroupId;
                    break;
                }
            }
        }

        Texture2D px = TextureAssets.MagicPixel.Value;

        foreach (PlacedRun run in runs)
        {
            bool isLinkHover = run.LinkGroupId != 0 && run.LinkGroupId == hoveredLinkGroup;
            switch (run.Kind)
            {
                case RunKind.Text:
                {
                    Color col = run.LinkTarget is not null
                        ? (isLinkHover ? VanillaWikiTheme.LinkHover : run.Color)
                        : run.Color;
                    Vector2 pos = new(dims.X + run.X, dims.Y + run.Y);
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, run.Text, pos, col, textScale);
                    if(run.Bold)Terraria.Utils.DrawBorderString(spriteBatch,run.Text,pos+new Vector2(0.7f,0),col,textScale);
                    if (run.LinkTarget is not null)
                    {
                        Color lineCol = (isLinkHover ? VanillaWikiTheme.LinkHover : VanillaWikiTheme.LinkColor) * (isLinkHover ? 0.95f : 0.45f);
                        spriteBatch.Draw(px, new Rectangle((int)pos.X, (int)(pos.Y + run.Height - 2), Math.Max(1, (int)run.Width), 1), lineCol);
                    }
                    break;
                }

                case RunKind.Icon:
                {
                    Rectangle dest = new((int)(dims.X + run.X), (int)(dims.Y + run.Y), (int)run.Width, (int)run.Height);
                    bool drawn = VanillaWikiTheme.DrawNativeIcon(spriteBatch, run.Icon, dest, drawSlotFrame: false);
                    if (!drawn && !string.IsNullOrEmpty(run.Text))
                        VanillaWikiTheme.DrawBorderedText(spriteBatch, run.Text, new Vector2(dest.X, dest.Y), VanillaWikiTheme.TextMuted, textScale * 0.85f);
                    break;
                }

                case RunKind.Badge:
                {
                    Rectangle badgeRect = new((int)(dims.X + run.X), (int)(dims.Y + run.Y), (int)run.Width, (int)run.Height);
                    Color bg = new Color(run.Color.R / 4, run.Color.G / 4, run.Color.B / 4, 225);
                    VanillaWikiTheme.DrawVanillaBox(spriteBatch, badgeRect, bg, run.Color * 0.85f);
                    VanillaWikiTheme.DrawBorderedText(spriteBatch, run.Text, new Vector2(badgeRect.X + 6, badgeRect.Y + 1), run.Color, textScale * 0.85f);
                    break;
                }
            }
        }

        if (hoveredHit is not null)
        {
            WikiHover.Offer(this,hoveredHit.Icon, hoveredHit.TooltipText);
        }
    }

    private static IEnumerable<string> TokenizeForWrap(string text)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
                continue;
            if (c == '\n')
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                yield return "\n";
                continue;
            }
            if (char.IsWhiteSpace(c))
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                yield return " ";
                continue;
            }
            if (IsBreakableCjkOrPunct(c))
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                yield return c.ToString();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0)
            yield return sb.ToString();
    }

    private static bool IsBreakableCjkOrPunct(char c)
    {
        return (c >= 0x4E00 && c <= 0x9FFF)
            || (c >= 0x3400 && c <= 0x4DBF)
            || (c >= 0x3000 && c <= 0x303F)
            || (c >= 0xFF00 && c <= 0xFFEF);
    }
}

internal sealed class VanillaDividerElement : UIElement, IReflowableElement
{
    public float Reflow(float availableWidth)
    {
        Width.Set(availableWidth, 0f);
        Height.Set(10f, 0f);
        return 10f;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X, rect.Y + rect.Height / 2, rect.Width, 2), VanillaWikiTheme.DividerColor);
    }
}

internal sealed class VanillaListBlockElement : UIElement, IReflowableElement
{
    private readonly List<(string Bullet, InlineFlowElement Flow)> rows = [];

    public VanillaListBlockElement(ListBlock block, Action<WikiLinkTarget> onNavigate)
    {
        for (int i = 0; i < block.Items.Count; i++)
        {
            string bullet = block.Ordered ? $"{i + 1}." : "•";
            var flow = new InlineFlowElement(block.Items[i], onNavigate);
            rows.Add((bullet, flow));
            Append(flow);
        }
    }

    public float Reflow(float availableWidth)
    {
        float indent = 24f;
        float contentW = Math.Max(60f, availableWidth - indent);
        float y = 2f;
        foreach (var (_, flow) in rows)
        {
            float h = flow.Reflow(contentW);
            flow.Left.Set(indent, 0f);
            flow.Top.Set(y, 0f);
            y += h + 4f;
        }
        float total = Math.Max(20f, y);
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        foreach (var (bullet, flow) in rows)
        {
            VanillaWikiTheme.DrawBorderedText(spriteBatch, bullet, new Vector2(rect.X + 6, rect.Y + flow.Top.Pixels + 1), VanillaWikiTheme.AccentGold, 0.82f);
        }
    }
}

internal sealed class VanillaInfoboxElement : UIElement, IReflowableElement
{
    private readonly List<(string Key, InlineFlowElement ValueFlow)> rows = [];
    private float keyWidth = 112f;

    public VanillaInfoboxElement(InfoboxBlock block, Action<WikiLinkTarget> onNavigate)
    {
        foreach (InfoboxRow row in block.Rows)
        {
            var flow = new InlineFlowElement(row.Value, onNavigate, 0.80f);
            rows.Add((row.Key, flow));
            Append(flow);
        }
    }

    public float Reflow(float availableWidth)
    {
        keyWidth = Math.Clamp(availableWidth * 0.28f, 90f, 150f);
        float valW = Math.Max(80f, availableWidth - keyWidth - 22f);
        float y = 6f;
        foreach (var (_, flow) in rows)
        {
            float h = flow.Reflow(valW);
            flow.Left.Set(keyWidth + 12f, 0f);
            flow.Top.Set(y, 0f);
            y += Math.Max(22f, h) + 6f;
        }
        float total = Math.Max(28f, y + 2f);
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder, VanillaWikiTheme.WindowInnerBorder);

        Texture2D px = TextureAssets.MagicPixel.Value;
        for (int i = 0; i < rows.Count; i++)
        {
            var (key, flow) = rows[i];
            int rowTop = rect.Y + (int)flow.Top.Pixels - 2;
            int rowH = (int)flow.Height.Pixels + 4;
            if (i % 2 == 1)
                spriteBatch.Draw(px, new Rectangle(rect.X + 2, rowTop, rect.Width - 4, rowH), Color.Black * (0.14f*VanillaWikiTheme.SurfaceAlpha));

            VanillaWikiTheme.DrawBorderedText(spriteBatch, key, new Vector2(rect.X + 10, rect.Y + flow.Top.Pixels + 1), VanillaWikiTheme.AccentGold, 0.80f);
        }
    }
}

internal sealed class VanillaTableElement : UIElement, IReflowableElement
{
    private readonly List<string> headers;
    private readonly List<List<InlineFlowElement>> cellRows = [];
    private readonly List<float> rowTops = [];
    private readonly List<float> rowHeights = [];
    private float[] colLefts = [];
    private float[] colWidths = [];
    private float headerHeight = 28f;

    public VanillaTableElement(TableBlock block, Action<WikiLinkTarget> onNavigate)
    {
        headers = block.Headers;
        foreach (List<List<WikiInline>> row in block.Rows)
        {
            var cells = new List<InlineFlowElement>();
            foreach (List<WikiInline> cell in row)
            {
                var flow = new InlineFlowElement(cell, onNavigate, 0.78f);
                cells.Add(flow);
                Append(flow);
            }
            cellRows.Add(cells);
        }
    }

    public float Reflow(float availableWidth)
    {
        int colCount = headers.Count;
        foreach (var r in cellRows)
            colCount = Math.Max(colCount, r.Count);
        colCount = Math.Max(1, colCount);

        float usable = Math.Max(120f, availableWidth - 8f);
        colWidths = new float[colCount];
        colLefts = new float[colCount];

        if (colCount == 2)
        {
            colWidths[0] = Math.Clamp(usable * 0.24f, 76f, 150f);
            colWidths[1] = Math.Max(80f, usable - colWidths[0]);
        }
        else if (colCount >= 3)
        {
            colWidths[0] = Math.Clamp(usable * 0.18f, 70f, 128f);
            float rest = Math.Max(60f, (usable - colWidths[0]) / (colCount - 1));
            for (int c = 1; c < colCount; c++)
                colWidths[c] = rest;
        }
        else
        {
            colWidths[0] = usable;
        }

        float accX = 4f;
        for (int c = 0; c < colCount; c++)
        {
            colLefts[c] = accX;
            accX += colWidths[c];
        }

        headerHeight = headers.Count > 0 ? 28f : 4f;
        rowTops.Clear();
        rowHeights.Clear();

        float y = headerHeight + 4f;
        foreach (var r in cellRows)
        {
            float maxH = 22f;
            for (int c = 0; c < r.Count; c++)
            {
                float h = r[c].Reflow(Math.Max(44f, colWidths[c] - 10f));
                r[c].Left.Set(colLefts[c] + 5f, 0f);
                r[c].Top.Set(y + 3f, 0f);
                if (h > maxH) maxH = h;
            }
            rowTops.Add(y);
            rowHeights.Add(maxH + 6f);
            y += maxH + 6f;
        }

        float total = Math.Max(32f, y + 4f);
        Width.Set(availableWidth, 0f);
        Height.Set(total, 0f);
        return total;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.CardAltBg, VanillaWikiTheme.WindowBorder);
        Texture2D px = TextureAssets.MagicPixel.Value;

        if (headers.Count > 0)
        {
            spriteBatch.Draw(px, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, (int)headerHeight), VanillaWikiTheme.HeaderBg * VanillaWikiTheme.SurfaceAlpha);
            for (int c = 0; c < headers.Count && c < colLefts.Length; c++)
            {
                VanillaWikiTheme.DrawBorderedText(spriteBatch, headers[c], new Vector2(rect.X + colLefts[c] + 5f, rect.Y + 6), VanillaWikiTheme.AccentGold, 0.78f);
            }
        }

        for (int r = 0; r < rowTops.Count; r++)
        {
            int y = rect.Y + (int)rowTops[r];
            int h = (int)rowHeights[r];
            if (r % 2 == 1)
                spriteBatch.Draw(px, new Rectangle(rect.X + 2, y, rect.Width - 4, h), Color.Black * (0.14f*VanillaWikiTheme.SurfaceAlpha));
            spriteBatch.Draw(px, new Rectangle(rect.X + 2, y, rect.Width - 4, 1), VanillaWikiTheme.DividerColor);
        }
    }
}

internal sealed class VanillaCalloutElement : UIElement, IReflowableElement
{
    private readonly CalloutKind kind;
    private readonly string title;
    private readonly List<UIElement> bodyElements = [];
    private readonly Action onLayoutChanged;
    private bool collapsed;
    private Rectangle headerLocalRect;

    public VanillaCalloutElement(CalloutBlock block, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged)
    {
        kind = block.Kind;
        title = string.IsNullOrWhiteSpace(block.Title) ? VanillaWikiTheme.GetCalloutLabel(block.Kind) : block.Title;
        this.onLayoutChanged = onLayoutChanged;
        collapsed = block.Kind == CalloutKind.Spoiler;

        foreach (WikiBlock child in block.Body)
        {
            UIElement el = RichTextFlowRenderer.CreateBlockElement(child, onNavigate, onLayoutChanged);
            bodyElements.Add(el);
            if (!collapsed)
                Append(el);
        }
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        Rectangle dims = GetDimensions().ToRectangle();
        Point local = new((int)evt.MousePosition.X - dims.X, (int)evt.MousePosition.Y - dims.Y);
        if (headerLocalRect.Contains(local))
        {
            collapsed = !collapsed;
            foreach (UIElement el in bodyElements)
            {
                if (collapsed) el.Remove();
                else if (el.Parent is null) Append(el);
            }
            SoundEngine.PlaySound(SoundID.MenuTick);
            onLayoutChanged();
        }
    }

    public float Reflow(float availableWidth)
    {
        headerLocalRect = new Rectangle(0, 0, (int)availableWidth, 28);
        float y = 30f;
        if (!collapsed)
        {
            float innerW = Math.Max(60f, availableWidth - 22f);
            foreach (UIElement el in bodyElements)
            {
                float h = el is IReflowableElement r ? r.Reflow(innerW) : el.Height.Pixels;
                el.Left.Set(14f, 0f);
                el.Top.Set(y, 0f);
                y += h + 6f;
            }
            y += 4f;
        }
        else
        {
            y = 32f;
        }
        Width.Set(availableWidth, 0f);
        Height.Set(y, 0f);
        return y;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        Color accent = VanillaWikiTheme.GetCalloutAccent(kind);
        Color fill = new Color(
            (byte)(VanillaWikiTheme.CardAltBg.R * 0.78f + accent.R * 0.14f),
            (byte)(VanillaWikiTheme.CardAltBg.G * 0.78f + accent.G * 0.14f),
            (byte)(VanillaWikiTheme.CardAltBg.B * 0.78f + accent.B * 0.14f),
            225);
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, fill, VanillaWikiTheme.WindowBorder);
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X + 2, rect.Y + 2, 4, Math.Max(1, rect.Height - 4)), accent);

        string toggle = collapsed ? "[+]" : "[-]";
        string headerText = $"{toggle} {title}";
        VanillaWikiTheme.DrawBorderedText(spriteBatch, headerText, new Vector2(rect.X + 12, rect.Y + 6), accent, 0.82f);
    }
}

internal sealed class CollapsibleSectionCard : UIElement, IReflowableElement
{
    private readonly string heading;
    private readonly List<UIElement> children = [];
    private readonly Action onLayoutChanged;
    private bool collapsed;
    private Rectangle headerLocalRect;

    public CollapsibleSectionCard(string heading, bool defaultCollapsed, IEnumerable<UIElement> contentElements, Action onLayoutChanged)
    {
        this.heading = heading;
        collapsed = defaultCollapsed;
        this.onLayoutChanged = onLayoutChanged;
        MarginBottom = 8f;

        foreach (UIElement el in contentElements)
        {
            children.Add(el);
            if (!collapsed)
                Append(el);
        }
    }

    public string Heading => heading;
    internal bool ContainsRecipes=>children.Any(c=>c is RecipePageElement or RecipeRowElement);
    internal bool Collapsed => collapsed;
    internal sealed record ReadingState(string Heading, bool Collapsed, int RecipePage, (bool Expanded, string Filter)? Grid);
    internal ReadingState CaptureReading() => new(heading, collapsed,
        children.OfType<RecipePageElement>().FirstOrDefault()?.CurrentPage ?? 0,
        children.OfType<UsedInGridElement>().FirstOrDefault()?.ReadGrid());

    internal void RestoreReading(ReadingState state)
    {
        if (state.Heading != heading) return;
        collapsed = state.Collapsed;
        foreach (var child in children)
        {
            if (child is RecipePageElement recipes) recipes.RestorePage(state.RecipePage);
            if (child is UsedInGridElement grid && state.Grid is {} saved) grid.RestoreGrid(saved.Expanded,saved.Filter);
            if (collapsed) child.Remove();
            else if (child.Parent == null) Append(child);
        }
    }
    internal Func<(string Label,bool Enabled,bool Ready)>? TranslationAction;
    internal Action? Translate;
    private Rectangle translationRect;

    public void ExpandIfCollapsed()
    {
        if (!collapsed)
            return;
        collapsed = false;
        foreach (UIElement el in children)
        {
            if (el.Parent is null)
                Append(el);
        }
        onLayoutChanged();
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        Rectangle dims = GetDimensions().ToRectangle();
        Point local = new((int)evt.MousePosition.X - dims.X, (int)evt.MousePosition.Y - dims.Y);
        if (headerLocalRect.Contains(local))
        {
            if (TranslationAction != null && translationRect.Contains(evt.MousePosition.ToPoint()))
            {
                if (TranslationAction().Enabled && AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))
                {
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    Translate?.Invoke();
                }
                return;
            }
            collapsed = !collapsed;
            foreach (UIElement el in children)
            {
                if (collapsed) el.Remove();
                else if (el.Parent is null) Append(el);
            }
            SoundEngine.PlaySound(SoundID.MenuTick);
            onLayoutChanged();
        }
    }

    public float Reflow(float availableWidth)
    {
        headerLocalRect = new Rectangle(0, 0, (int)availableWidth, 32);
        float y = 36f;
        if (!collapsed)
        {
            float innerW = Math.Max(80f, availableWidth - 20f);
            foreach (UIElement el in children)
            {
                float h = el is IReflowableElement r ? r.Reflow(innerW) : el.Height.Pixels;
                el.Left.Set(10f, 0f);
                el.Top.Set(y, 0f);
                y += h + 8f;
            }
            y += 2f;
        }
        else
        {
            y = 34f;
        }
        Width.Set(availableWidth, 0f);
        Height.Set(y, 0f);
        return y;
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, WikiChrome.Row, WikiChrome.Steel, VanillaWikiTheme.WindowInnerBorder);

        Rectangle headerRect = new(rect.X + 2, rect.Y + 2, Math.Max(1, rect.Width - 4), 28);
        bool hoverHeader = headerRect.Contains(Main.MouseScreen.ToPoint());
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, headerRect, hoverHeader ? WikiChrome.Hover : WikiChrome.Deep);

        string prefix = collapsed ? "▸ " : "▾ ";
        string title = prefix + heading;
        if (TranslationAction != null)
        {
            var state = TranslationAction();
            int width = Math.Min(rect.Width / 2,Math.Max(82,(int)VanillaWikiTheme.MeasureText(state.Label,.7f).X+18));
            translationRect = new Rectangle(headerRect.Right-width-4,headerRect.Y+2,width,24);
            bool hover = translationRect.Contains(Main.MouseScreen.ToPoint());
            WikiChrome.Button(spriteBatch,translationRect,state.Enabled,hover,false);
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch,state.Label,translationRect,
                hover ? WikiChrome.Gold : state.Ready ? new Color(123,228,197) : VanillaWikiTheme.LinkColor,.7f);
            title = WikiTranslateBarElement.FitText(title,rect.Width-width-24,.85f);
        }
        VanillaWikiTheme.DrawBorderedText(spriteBatch, title, new Vector2(rect.X + 10, rect.Y + 7), WikiChrome.Gold, 0.85f);
    }
}

internal static class RichTextFlowRenderer
{
    public static UIElement CreateBlockElement(WikiBlock block, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged)
    {
        return block switch
        {
            ParagraphBlock p => new InlineFlowElement(p.Inlines, onNavigate),
            ListBlock l => new VanillaListBlockElement(l, onNavigate),
            TableBlock t => new VanillaTableElement(t, onNavigate),
            CalloutBlock c => new VanillaCalloutElement(c, onNavigate, onLayoutChanged),
            InfoboxBlock i => new VanillaInfoboxElement(i, onNavigate),
            DividerBlock => new VanillaDividerElement(),
            _ => new InlineFlowElement([new TextInline(WikiUi.T("(暂不支持的块节点)","(Unsupported content)"))], onNavigate)
        };
    }

    public static CollapsibleSectionCard CreateSectionCard(WikiSection section, Action<WikiLinkTarget> onNavigate, Action onLayoutChanged)
    {
        var blocks = new List<UIElement>(section.Blocks.Count);
        foreach (WikiBlock block in section.Blocks)
            blocks.Add(CreateBlockElement(block, onNavigate, onLayoutChanged));
        return new CollapsibleSectionCard(section.Heading, section.DefaultCollapsed, blocks, onLayoutChanged);
    }
}
