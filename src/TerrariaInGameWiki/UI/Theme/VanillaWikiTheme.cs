using System;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal static class VanillaWikiTheme
{
    public static Color WindowSurface => WikiPalette.Classic ? new Color(42,54,100) : WikiPalette.Current.Panel;
    public static Color WindowBg => WikiPalette.Classic ? new Color(44, 57, 105) * 0.94f : WikiPalette.Current.Panel*.94f;
    public static Color WindowBorder => WikiPalette.Classic ? new Color(18, 25, 53) : WikiPalette.Current.Border;
    public static Color WindowInnerBorder => WikiPalette.Classic ? new Color(112, 138, 214) * 0.45f : WikiPalette.Current.Line*.61f;
    public static Color HeaderBg => WikiPalette.Classic ? new Color(31, 41, 82) * 0.96f : WikiPalette.Current.Header*.96f;
    public static Color SidebarBg => WikiPalette.Classic ? new Color(36, 48, 92) * 0.88f : WikiPalette.Current.Sidebar*.88f;
    public static Color CardBg => WikiPalette.Classic ? new Color(58, 76, 140) * 0.82f : WikiPalette.Current.Card*.82f;
    public static Color CardAltBg => WikiPalette.Classic ? new Color(49, 64, 120) * 0.82f : WikiPalette.Current.CardAlt*.82f;
    public static Color CardHover => WikiPalette.Classic ? new Color(75, 97, 176) * 0.94f : WikiPalette.Current.Hover*.94f;
    public static Color CardSelected => WikiPalette.Classic ? new Color(92, 120, 214) * 0.96f : WikiPalette.Current.Bright*.96f;
    public static Color ButtonBg => WikiPalette.Classic ? new Color(63, 82, 151) * 0.92f : WikiPalette.Current.Button*.92f;
    public static Color ButtonHover => WikiPalette.Classic ? new Color(84, 109, 196) * 0.96f : WikiPalette.Current.Active*.96f;
    public static Color ButtonDisabled => WikiPalette.Classic ? new Color(45, 54, 88) * 0.72f : WikiPalette.Current.Panel*.72f;
    public static Color InputBg => WikiPalette.Classic ? new Color(24, 33, 66) * 0.95f : WikiPalette.Current.Dark*.95f;
    public static Color InputFocusBorder => WikiPalette.Classic ? new Color(255, 231, 69) : WikiPalette.Current.Accent;

    public static Color AccentGold => WikiPalette.Classic ? new Color(255, 231, 69) : WikiPalette.Current.Accent;
    public static Color LinkColor => WikiPalette.Classic ? new Color(132, 220, 255) : WikiPalette.Current.Link;
    public static Color LinkHover => WikiPalette.Classic ? new Color(255, 238, 128) : WikiPalette.Current.Accent;
    public static readonly Color TextPrimary = new(244, 247, 255);
    public static readonly Color TextSecondary = new(206, 217, 242);
    public static Color TextMuted => WikiPalette.Classic ? new Color(164, 179, 214) : WikiPalette.Current.Muted;
    public static Color DividerColor => WikiPalette.Classic ? new Color(128, 152, 224) * 0.42f : WikiPalette.Current.Line*.6f;

    public static Color ParseHexColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        string s = hex.Trim().TrimStart('#');
        if (s.Length == 6 &&
            byte.TryParse(s.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(s.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(s.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return new Color(r, g, b);
        }
        if (s.Length == 8 &&
            byte.TryParse(s.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r2) &&
            byte.TryParse(s.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g2) &&
            byte.TryParse(s.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b2) &&
            byte.TryParse(s.AsSpan(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte a2))
        {
            return new Color(r2, g2, b2, a2);
        }
        return fallback;
    }

    public static Color GetCalloutAccent(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => new Color(108, 226, 146),
        CalloutKind.Note => new Color(118, 206, 255),
        CalloutKind.Warning => new Color(255, 166, 77),
        CalloutKind.Spoiler => new Color(204, 142, 255),
        _ => AccentGold
    };

    public static string GetCalloutLabel(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => WikiUi.T("小贴士","Tip"),
        CalloutKind.Note => WikiUi.T("说明","Info"),
        CalloutKind.Warning => WikiUi.T("注意","Warning"),
        CalloutKind.Spoiler => WikiUi.T("剧透/折叠","Spoiler"),
        _ => WikiUi.T("提示","Hint")
    };

    public static string GetKindLabel(WikiEntryKind kind) => kind switch
    {
        WikiEntryKind.Item => WikiUi.T("物品","Item"),
        WikiEntryKind.Npc => "NPC",
        WikiEntryKind.Boss => "Boss",
        WikiEntryKind.Buff => WikiUi.T("增益","Buff"),
        WikiEntryKind.Tile => WikiUi.T("物块","Tile"),
        WikiEntryKind.Biome => WikiUi.T("群落","Biome"),
        WikiEntryKind.Event => WikiUi.T("事件","Event"),
        WikiEntryKind.Guide => WikiUi.T("指南","Guide"),
        WikiEntryKind.Mechanic => WikiUi.T("机制","Mechanic"),
        WikiEntryKind.ModContent => WikiUi.T("模组","Mod"),
        _ => WikiUi.T("其他","Other")
    };

    public static string GetOriginLabel(WikiOrigin origin) => origin switch
    {
        WikiOrigin.Offline => WikiUi.T("离线中文库","Offline (ZH)"),
        WikiOrigin.RuntimeOnly => WikiUi.T("实时游戏数据","Live data"),
        WikiOrigin.OnlineCache => WikiUi.T("联网缓存","Web cache"),
        _ => WikiUi.T("未知来源","Unknown")
    };

    public static Color GetOriginColor(WikiOrigin origin) => origin switch
    {
        WikiOrigin.Offline => new Color(122, 224, 152),
        WikiOrigin.RuntimeOnly => new Color(138, 208, 255),
        WikiOrigin.OnlineCache => new Color(255, 208, 112),
        _ => TextMuted
    };

    public static Color GetItemRarityColor(int rarity)
    {
        if (rarity == ItemRarityID.Master)
            return new Color(255, (byte)(Main.masterColor * 200f), 0);
        if (rarity == ItemRarityID.Expert)
            return Main.DiscoColor;
        if (rarity >= ItemRarityID.Count)
        {
            ModRarity? modRarity = RarityLoader.GetRarity(rarity);
            if (modRarity is not null)
                return modRarity.RarityColor;
        }
        return ItemRarity.GetColor(rarity);
    }

    public static string FormatCoins(int copperValue)
    {
        if (copperValue <= 0)
            return WikiUi.T("无价值","No value");
        int platinum = copperValue / 1_000_000;
        int gold = (copperValue % 1_000_000) / 10_000;
        int silver = (copperValue % 10_000) / 100;
        int copper = copperValue % 100;
        string result = "";
        if (platinum > 0) result += WikiUi.Chinese ? $"{platinum}铂 " : $"{platinum}p ";
        if (gold > 0) result += WikiUi.Chinese ? $"{gold}金 " : $"{gold}g ";
        if (silver > 0) result += WikiUi.Chinese ? $"{silver}银 " : $"{silver}s ";
        if (copper > 0 || result.Length == 0) result += WikiUi.Chinese ? $"{copper}铜" : $"{copper}c";
        return result.Trim();
    }

    public static string FormatDropRate(float rate)
    {
        float pct = rate * 100f;
        if (pct >= 99.995f) return "100%";
        if (pct >= 10f) return $"{pct:0.#}%";
        if (pct >= 1f) return $"{pct:0.##}%";
        return $"{pct:0.###}%";
    }

    public static float SmoothApproach(float current, float target, float speed, float dt)
    {
        if (Math.Abs(target - current) < 0.0005f)
            return target;
        float t = 1f - MathF.Exp(-speed * Math.Clamp(dt, 0.001f, 0.1f));
        return current + (target - current) * t;
    }

    public static Vector2 SmoothApproach(Vector2 current, Vector2 target, float speed, float dt)
    {
        if (Vector2.DistanceSquared(current, target) < 0.01f)
            return target;
        float t = 1f - MathF.Exp(-speed * Math.Clamp(dt, 0.001f, 0.1f));
        return Vector2.Lerp(current, target, t);
    }

    public static void DrawShadow(SpriteBatch sb, Rectangle rect, int spread = 6, float alpha = 0.28f)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || spread <= 0)
            return;
        Texture2D px = TextureAssets.MagicPixel.Value;
        int steps = Math.Min(spread, 4);
        for (int i = steps; i >= 1; i--)
        {
            float layerAlpha = alpha * (1f - (i - 1f) / steps) * 0.45f;
            int pad = i * 2;
            Rectangle r = new(rect.X - pad + 2, rect.Y - pad + 4, rect.Width + pad * 2, rect.Height + pad * 2);
            sb.Draw(px, r, Color.Black * (layerAlpha*SurfaceAlpha));
        }
    }

    public static void DrawVerticalGradient(SpriteBatch sb, Rectangle rect, Color topColor, Color bottomColor, int bands = 8)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        Texture2D px = TextureAssets.MagicPixel.Value;
        int steps = Math.Clamp(bands, 2, Math.Max(2, rect.Height));
        for (int i = 0; i < steps; i++)
        {
            int y0 = rect.Y + rect.Height * i / steps;
            int y1 = rect.Y + rect.Height * (i + 1) / steps;
            if (y1 <= y0) continue;
            float t = steps == 1 ? 0f : (float)i / (steps - 1);
            sb.Draw(px, new Rectangle(rect.X, y0, rect.Width, y1 - y0), Color.Lerp(topColor, bottomColor, t)*SurfaceAlpha);
        }
    }

    public static void DrawProgressBar(SpriteBatch sb, Rectangle rect, float progress, Color fillColor, Color? bgColor = null, Color? borderColor = null)
    {
        if (rect.Width <= 2 || rect.Height <= 2)
            return;
        Texture2D px = TextureAssets.MagicPixel.Value;
        Color bg = bgColor ?? new Color(18, 24, 48) * 0.85f;
        Color bd = borderColor ?? WindowBorder;
        sb.Draw(px, rect, bg*SurfaceAlpha);
        float p = Math.Clamp(progress, 0f, 1f);
        int fillW = (int)Math.Round((rect.Width - 2) * p);
        if (fillW > 0)
        {
            Rectangle fillRect = new(rect.X + 1, rect.Y + 1, fillW, Math.Max(1, rect.Height - 2));
            sb.Draw(px, fillRect, fillColor);
            if (fillRect.Height >= 4)
                sb.Draw(px, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, 1), Color.White * 0.28f);
        }
        sb.Draw(px, new Rectangle(rect.X, rect.Y, rect.Width, 1), bd);
        sb.Draw(px, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), bd);
        sb.Draw(px, new Rectangle(rect.X, rect.Y, 1, rect.Height), bd);
        sb.Draw(px, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), bd);
    }

    public static void DrawActiveUnderline(SpriteBatch sb, Rectangle rect, Color accent, int thickness = 2)
    {
        if (rect.Width <= 8 || thickness <= 0)
            return;
        Texture2D px = TextureAssets.MagicPixel.Value;
        sb.Draw(px, new Rectangle(rect.X + 4, rect.Bottom - thickness - 1, rect.Width - 8, thickness), accent);
        sb.Draw(px, new Rectangle(rect.X + 6, rect.Bottom - thickness - 2, rect.Width - 12, 1), accent * 0.35f);
    }

    // Scoped to drawing the open wiki surfaces. HUD, field note and item tooltips keep their own colors.
    internal static float SurfaceAlpha {get;set;}=1;
    public static void DrawVanillaBox(SpriteBatch sb, Rectangle rect, Color fill, Color border, Color? innerHighlight = null,float? opacity=null)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        Texture2D px = TextureAssets.MagicPixel.Value;

        float alpha=opacity??SurfaceAlpha;
        fill*=alpha;
        // Pixel-chamfered Terraria-style rounded corners for panels >= 12x12
        if (rect.Width >= 12 && rect.Height >= 12)
        {
            // Fill interior clipped at 2px corners
            // A single fill gives translucent panels the requested alpha.
            sb.Draw(px, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width - 2, rect.Height - 4), fill);

            // Subtle top sheen for visual depth on larger cards/panels
            if (rect.Height >= 26)
                sb.Draw(px, new Rectangle(rect.X + 3, rect.Y + 2, rect.Width - 6, Math.Min(10, rect.Height / 4)), Color.White * (0.045f*alpha));

            // Outer chamfered border (2px edges + 1px corner bevel pixels)
            sb.Draw(px, new Rectangle(rect.X + 2, rect.Y, rect.Width - 4, 2), border);
            sb.Draw(px, new Rectangle(rect.X + 2, rect.Bottom - 2, rect.Width - 4, 2), border);
            sb.Draw(px, new Rectangle(rect.X, rect.Y + 2, 2, rect.Height - 4), border);
            sb.Draw(px, new Rectangle(rect.Right - 2, rect.Y + 2, 2, rect.Height - 4), border);
            // Corner diagonal pixels
            sb.Draw(px, new Rectangle(rect.X + 1, rect.Y + 1, 2, 2), border);
            sb.Draw(px, new Rectangle(rect.Right - 3, rect.Y + 1, 2, 2), border);
            sb.Draw(px, new Rectangle(rect.X + 1, rect.Bottom - 3, 2, 2), border);
            sb.Draw(px, new Rectangle(rect.Right - 3, rect.Bottom - 3, 2, 2), border);

            if (innerHighlight.HasValue && rect.Width > 8 && rect.Height > 8)
            {
                Color hi = innerHighlight.Value;
                sb.Draw(px, new Rectangle(rect.X + 3, rect.Y + 2, rect.Width - 6, 1), hi);
                sb.Draw(px, new Rectangle(rect.X + 2, rect.Y + 3, 1, rect.Height - 6), hi * 0.85f);
                // Subtle bottom-right inner shadow for Terraria embossed bevel
                Color lo = Color.Black * 0.18f;
                sb.Draw(px, new Rectangle(rect.X + 3, rect.Bottom - 3, rect.Width - 6, 1), lo);
                sb.Draw(px, new Rectangle(rect.Right - 3, rect.Y + 3, 1, rect.Height - 6), lo);
            }
            return;
        }

        sb.Draw(px, rect, fill);
        sb.Draw(px, new Rectangle(rect.X, rect.Y, rect.Width, 2), border);
        sb.Draw(px, new Rectangle(rect.X, rect.Bottom - 2, rect.Width, 2), border);
        sb.Draw(px, new Rectangle(rect.X, rect.Y, 2, rect.Height), border);
        sb.Draw(px, new Rectangle(rect.Right - 2, rect.Y, 2, rect.Height), border);

        if (innerHighlight.HasValue && rect.Width > 6 && rect.Height > 6)
        {
            Color hi = innerHighlight.Value;
            sb.Draw(px, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, 1), hi);
            sb.Draw(px, new Rectangle(rect.X + 2, rect.Y + 2, 1, rect.Height - 4), hi);
        }
    }

    public static void DrawBorderedText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale = 0.85f, bool large = false)
    {
        if (string.IsNullOrEmpty(text))
            return;
        DynamicSpriteFont font = large ? FontAssets.DeathText.Value : FontAssets.MouseText.Value;
        Utils.DrawBorderStringFourWay(sb, font, text, pos.X, pos.Y, color, Color.Black, Vector2.Zero, scale);
    }

    public static bool ContainsCjk(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        foreach (char c in text)
        {
            if (c >= 0x2E80 && c <= 0x9FFF)
                return true;
        }
        return false;
    }

    internal static string FitSearchText(string s, float maxW, float scale)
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

    public static void DrawCenteredButtonText(SpriteBatch sb, string text, Rectangle rect, Color color, float scale = 0.74f)
    {
        if (string.IsNullOrEmpty(text))
            return;
        Vector2 sz = MeasureText(text, scale);
        if(sz.X>rect.Width-6 && sz.X>0)
        {
            scale*=Math.Max(1,rect.Width-6)/sz.X;
            sz=MeasureText(text,scale);
        }
        // Terraria's CJK MouseText glyphs sit ~3px higher than Latin metrics inside MeasureString.
        float yOffset = ContainsCjk(text) ? 2.5f * scale : 1.0f * scale;
        Vector2 pos = new(
            rect.X + (rect.Width - sz.X) * 0.5f,
            rect.Y + (rect.Height - sz.Y) * 0.5f + yOffset);
        DrawBorderedText(sb, text, pos, color, scale);
    }

    public static Vector2 MeasureText(string text, float scale = 0.85f, bool large = false)
    {
        if (string.IsNullOrEmpty(text))
            return Vector2.Zero;
        DynamicSpriteFont font = large ? FontAssets.DeathText.Value : FontAssets.MouseText.Value;
        return font.MeasureString(text) * scale;
    }

    public static WikiIconRef? ResolveIconSafe(WikiIconRef? icon)
    {
        if (icon is null || icon.Kind == WikiIconKind.None)
            return null;
        return WikiFacade.Instance?.ResolveIcon(icon) ?? icon;
    }

    public static bool DrawNativeIcon(SpriteBatch sb, WikiIconRef? icon, Rectangle dest, bool drawSlotFrame = false, bool goldenSlot = false)
    {
        if (drawSlotFrame)
        {
            Texture2D slotTex = goldenSlot
                ? TextureAssets.InventoryBack10.Value
                : TextureAssets.InventoryBack9.Value;
            sb.Draw(slotTex, dest, Color.White * 0.95f);
        }

        WikiIconRef? resolved = ResolveIconSafe(icon);
        if (resolved is null)
            return false;

        int pad = drawSlotFrame ? Math.Max(4, dest.Width / 7) : 1;
        Rectangle inner = new(
            dest.X + pad,
            dest.Y + pad,
            Math.Max(1, dest.Width - pad * 2),
            Math.Max(1, dest.Height - pad * 2));

        try
        {
            switch (resolved.Kind)
            {
                case WikiIconKind.Item:
                    if (resolved.ResolvedId is int itemId && itemId > 0 && itemId < ItemLoader.ItemCount)
                    {
                        Main.instance.LoadItem(itemId);
                        Texture2D tex = TextureAssets.Item[itemId].Value;
                        Rectangle frame = Main.itemAnimations[itemId] is not null
                            ? Main.itemAnimations[itemId].GetFrame(tex)
                            : tex.Frame();
                        DrawCenteredAspect(sb, tex, frame, inner, Color.White);
                        return true;
                    }
                    break;

                case WikiIconKind.Npc:
                    if (resolved.ResolvedId is int npcId && npcId > 0 && npcId < NPCLoader.NPCCount)
                    {
                        Main.instance.LoadNPC(npcId);
                        Texture2D tex = TextureAssets.Npc[npcId].Value;
                        int frameCount = Math.Max(1, Main.npcFrameCount[npcId]);
                        Rectangle frame = new(0, 0, tex.Width, Math.Max(1, tex.Height / frameCount));
                        DrawCenteredAspect(sb, tex, frame, inner, Color.White);
                        return true;
                    }
                    break;

                case WikiIconKind.Buff:
                    if (resolved.ResolvedId is int buffId && buffId > 0 && buffId < BuffLoader.BuffCount)
                    {
                        Texture2D tex = TextureAssets.Buff[buffId].Value;
                        DrawCenteredAspect(sb, tex, tex.Frame(), inner, Color.White);
                        return true;
                    }
                    break;

                case WikiIconKind.Tile:
                    if (resolved.ResolvedId is int tileId && tileId >= 0 && tileId < TileLoader.TileCount)
                    {
                        Main.instance.LoadTiles(tileId);
                        Texture2D tex = TextureAssets.Tile[tileId].Value;
                        Rectangle frame = new(0, 0, Math.Min(16, tex.Width), Math.Min(16, tex.Height));
                        DrawCenteredAspect(sb, tex, frame, inner, Color.White);
                        return true;
                    }
                    break;

                case WikiIconKind.Coin:
                    Main.instance.LoadItem(ItemID.GoldCoin);
                    Texture2D coinTex = TextureAssets.Item[ItemID.GoldCoin].Value;
                    DrawCenteredAspect(sb, coinTex, coinTex.Frame(), inner, Color.White);
                    return true;

                case WikiIconKind.Heart:
                    Texture2D heartTex = TextureAssets.Heart.Value;
                    DrawCenteredAspect(sb, heartTex, heartTex.Frame(), inner, Color.White);
                    return true;

                case WikiIconKind.Mana:
                    Texture2D manaTex = TextureAssets.Mana.Value;
                    DrawCenteredAspect(sb, manaTex, manaTex.Frame(), inner, Color.White);
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static void DrawCenteredAspect(SpriteBatch sb, Texture2D tex, Rectangle src, Rectangle dest, Color color)
    {
        if (src.Width <= 0 || src.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
            return;
        float scale = Math.Min((float)dest.Width / src.Width, (float)dest.Height / src.Height);
        if (scale > 2.0f)
            scale = 2.0f;
        int drawW = Math.Max(1, (int)Math.Round(src.Width * scale));
        int drawH = Math.Max(1, (int)Math.Round(src.Height * scale));
        Rectangle target = new(
            dest.X + (dest.Width - drawW) / 2,
            dest.Y + (dest.Height - drawH) / 2,
            drawW,
            drawH);
        sb.Draw(tex, target, src, color);
    }

    internal static void DrawHoverTooltip(WikiIconRef? icon, string? fallbackText = null)
    {
        WikiIconRef? resolved = ResolveIconSafe(icon);
        if (resolved is not null)
        {
            switch (resolved.Kind)
            {
                case WikiIconKind.Item when resolved.ResolvedId is int itemId && itemId > 0 && itemId < ItemLoader.ItemCount:
                    if (ContentSamples.ItemsByType.TryGetValue(itemId, out Item? sample) && sample is not null)
                    {
                        Item clone = sample.Clone();
                        string? canonical = WikiFacade.Instance?.Repository.ResolveLink(new(ItemId: itemId))?.Title;
                        if (!string.IsNullOrWhiteSpace(canonical) && !string.Equals(canonical, clone.Name, StringComparison.Ordinal))
                            clone.SetNameOverride(canonical);
                        var previous=Main.HoverItem;
                        string previousName=Main.hoverItemName;
                        try
                        {
                            Main.HoverItem=clone;
                            Main.hoverItemName=clone.Name;
                            Main.instance.MouseText(clone.Name,clone.rare);
                        }
                        finally {Main.HoverItem=previous;Main.hoverItemName=previousName;}
                        return;
                    }
                    break;

                case WikiIconKind.Buff when resolved.ResolvedId is int buffId && buffId > 0 && buffId < BuffLoader.BuffCount:
                    string buffName = WikiFacade.Instance?.Repository.ResolveLink(new(BuffId:buffId))?.Title ?? $"增益 #{buffId}";
                    string buffDesc = Lang.GetBuffDescription(buffId);
                    string tip = string.IsNullOrWhiteSpace(buffDesc) ? buffName : $"{buffName}\n{buffDesc}";
                    Main.instance.MouseText(tip);
                    return;

                case WikiIconKind.Npc when resolved.ResolvedId is int npcId && npcId > 0 && npcId < NPCLoader.NPCCount:
                    string npcName = GetNpcDisplayName(npcId);
                    Main.instance.MouseText(string.IsNullOrWhiteSpace(npcName) ? (fallbackText ?? $"NPC #{npcId}") : npcName);
                    return;
            }
        }

        if (!string.IsNullOrWhiteSpace(fallbackText))
            Main.instance.MouseText(fallbackText);
    }

    public static WikiLinkTarget? BuildTargetFromIcon(WikiIconRef? icon)
    {
        WikiIconRef? resolved = ResolveIconSafe(icon);
        if (resolved is null)
            return null;
        return resolved.Kind switch
        {
            WikiIconKind.Item when resolved.ResolvedId is int id => new WikiLinkTarget(ItemId: id, ModFullName: resolved.ModFullName),
            WikiIconKind.Npc when resolved.ResolvedId is int id => new WikiLinkTarget(NpcId: id, ModFullName: resolved.ModFullName),
            WikiIconKind.Buff when resolved.ResolvedId is int id => new WikiLinkTarget(BuffId: id, ModFullName: resolved.ModFullName),
            WikiIconKind.Tile when resolved.ResolvedId is int id => new WikiLinkTarget(TileId: id, ModFullName: resolved.ModFullName),
            _ => resolved.ModFullName is not null ? new WikiLinkTarget(ModFullName: resolved.ModFullName) : null
        };
    }

    public static string GetItemDisplayName(int itemId)
    {
        if (itemId > 0 && itemId < ItemLoader.ItemCount)
        {
            string name = WikiFacade.Instance?.Repository.ResolveLink(new(ItemId:itemId))?.Title ?? Lang.GetItemNameValue(itemId);
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }
        return $"物品 #{itemId}";
    }

    public static string GetNpcDisplayName(int npcId)
    {
        if (npcId > 0 && npcId < NPCLoader.NPCCount)
        {
            string name = WikiFacade.Instance?.Repository.ResolveLink(new(NpcId:npcId))?.Title ?? Lang.GetNPCNameValue(npcId);
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }
        return $"NPC #{npcId}";
    }

    public static string GetTileDisplayName(int tileId)=>WikiFacade.Instance?.TileDisplayName(tileId)??$"物块 #{tileId}";

}
