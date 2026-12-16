using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class VanillaSearchInput : WikiTextField
{
    public string Text { get; private set; } = "";
    public bool ReadOnly {get;set;}
    protected override bool HideCandidates=>MaskText;
    private bool submitNextUpdate;
    public bool MaskText { get; set; }
    public bool HintWhileFocused { get; set; }
    public bool ShowSearchIcon { get; set; }
    private int TextInset => ShowSearchIcon ? 32 : 10;
    public string Placeholder { get; set; } = "搜索 中文 / 英文 / 拼音(tlr)...";

    public event Action<string>? OnTextChanged;
    public event Action<string>? OnSubmitted;
    public event Action<int>? OnPageRequested;

    private int blinkTimer;
    private float focusGlow;
    private int caret;
    private int viewStart;
    private Keys heldNavKey;
    private float navRepeatTimer;

    public VanillaSearchInput()
    {
        Height.Set(34f, 0f);
        Width.Set(0f, 1f);
    }

    public void SetText(string value, bool notify = true)
    {
        value ??= "";
        if (Text == value)
        {
            caret = Math.Clamp(caret, 0, Text.Length);
            return;
        }
        Text = value;
        caret = Text.Length;
        viewStart = 0;
        if (notify)
            OnTextChanged?.Invoke(Text);
    }

    public void Focus()
    {
        if (ReadOnly || Focused) return;
        BeginInput();blinkTimer=0;caret=Math.Clamp(caret,0,Text.Length);
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    public override void Blur()
    {
        base.Blur();submitNextUpdate=false;heldNavKey=Keys.None;
    }

    private Rectangle GetClearButtonRect(Rectangle box)
    {
        return new Rectangle(box.Right - 28, box.Y + 4, 24, box.Height - 8);
    }

    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if (ReadOnly) return;
        Rectangle rect = GetDimensions().ToRectangle();
        if (!string.IsNullOrEmpty(Text) && GetClearButtonRect(rect).Contains(evt.MousePosition.ToPoint()))
        {
            SetText("");
            SoundEngine.PlaySound(SoundID.MenuTick);
            Focus();
            return;
        }
        Focus();
        // Position caret at clicked character offset
        if (!MaskText && Text.Length > 0)
        {
            float scale = rect.Height <= 28 ? 0.76f : 0.82f;
            float relX = evt.MousePosition.X - (rect.X + TextInset);
            int start = Math.Clamp(viewStart, 0, Text.Length);
            int best = start;
            float bestDist = Math.Abs(relX);
            for (int i = start + 1; i <= Text.Length; i++)
            {
                float w = VanillaWikiTheme.MeasureText(Text[start..i], scale).X;
                float d = Math.Abs(relX - w);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            caret = best;
            blinkTimer = 0;
        }
    }

    internal override void DeliverSubmit()
    {
        if (!submitNextUpdate || !Focused) return;
        submitNextUpdate = false;
        OnSubmitted?.Invoke(Text);
    }

    private void ApplyNavKey(Keys key)
    {
        blinkTimer = 0;
        switch (key)
        {
            case Keys.PageUp:
            case Keys.PageDown:
                OnPageRequested?.Invoke(key == Keys.PageUp ? -1 : 1);
                break;
            case Keys.Left:
                if (caret > 0) caret--;
                break;
            case Keys.Right:
                if (caret < Text.Length) caret++;
                break;
            case Keys.Home:
            case Keys.Up:
                caret = 0;
                break;
            case Keys.End:
            case Keys.Down:
                caret = Text.Length;
                break;
            case Keys.Delete:
                if (caret < Text.Length)
                {
                    string next = Text.Remove(caret, 1);
                    Text = next;
                    OnTextChanged?.Invoke(Text);
                }
                break;
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        blinkTimer++;
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        focusGlow = VanillaWikiTheme.SmoothApproach(focusGlow, Focused ? 1f : (IsMouseHovering ? 0.35f : 0f), 16f, dt);
        if (!Focused) return;
        if (Main.mouseLeft && !IsMouseHovering) { Blur(); return; }
        ClaimTextInput();

        // Caret navigation keys (disabled while Chinese IME candidate list is open)
        if (!ImeOwnsKeys)
        {
            KeyboardState kb = Keyboard.GetState();
            Keys pressed = Keys.None;
            if (kb.IsKeyDown(Keys.Left)) pressed = Keys.Left;
            else if (kb.IsKeyDown(Keys.Right)) pressed = Keys.Right;
            else if (kb.IsKeyDown(Keys.Home)) pressed = Keys.Home;
            else if (kb.IsKeyDown(Keys.End)) pressed = Keys.End;
            else if (kb.IsKeyDown(Keys.Delete)) pressed = Keys.Delete;
            else if (OnPageRequested != null && kb.IsKeyDown(Keys.PageUp)) pressed = Keys.PageUp;
            else if (OnPageRequested != null && kb.IsKeyDown(Keys.PageDown)) pressed = Keys.PageDown;

            if (pressed != Keys.None)
            {
                if (pressed != heldNavKey)
                {
                    heldNavKey = pressed;
                    navRepeatTimer = 0.36f;
                    ApplyNavKey(pressed);
                }
                else
                {
                    navRepeatTimer -= dt;
                    if (navRepeatTimer <= 0f)
                    {
                        navRepeatTimer = pressed is Keys.PageUp or Keys.PageDown ? 0.16f : 0.045f;
                        ApplyNavKey(pressed);
                    }
                }
            }
            else
            {
                heldNavKey = Keys.None;
            }
        }
        else
        {
            heldNavKey = Keys.None;
        }
    }

    protected override void DrawSelf(SpriteBatch spriteBatch)
    {
        Rectangle rect = GetDimensions().ToRectangle();
        Color border = Color.Lerp(VanillaWikiTheme.WindowBorder,
            Focused ? VanillaWikiTheme.InputFocusBorder : VanillaWikiTheme.LinkColor * 0.85f,
            focusGlow);

        if (focusGlow > 0.05f && Focused)
        {
            Rectangle glow = new(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2);
            VanillaWikiTheme.DrawVanillaBox(spriteBatch, glow, Color.Transparent, VanillaWikiTheme.InputFocusBorder * (0.28f * focusGlow));
        }

        VanillaWikiTheme.DrawVanillaBox(spriteBatch, rect, VanillaWikiTheme.InputBg, border, VanillaWikiTheme.WindowInnerBorder);

        caret = Math.Clamp(caret, 0, Text.Length);

        if (Focused)
        {
            ClaimTextInput();
            bool editing = Editing;
            string prefix = Text[..caret];
            string suffix = Text[caret..];
            string nextPrefix = Main.GetInputText(prefix);
            bool committedIme = Main.inputTextEnter && ImeTextEntryState.CommittedNonAscii(prefix, nextPrefix);
            bool changed = nextPrefix != prefix;
            if (changed && !(ImeOwnsKeys && nextPrefix.Length < prefix.Length && Keyboard.GetState().IsKeyDown(Keys.Back)))
            {
                Text = nextPrefix + suffix;
                caret = nextPrefix.Length;
                blinkTimer = 0;
                OnTextChanged?.Invoke(Text);
            }
            if (imeState.Consume(editing || Editing, Main.inputTextEnter, Keyboard.GetState().IsKeyDown(Keys.Enter), committedIme))
                submitNextUpdate = true;
        }

        float scale = rect.Height <= 28 ? 0.76f : 0.82f;
        int maxTextWidth = Math.Max(20, rect.Width - TextInset - (string.IsNullOrEmpty(Text) ? 8 : 32));

        string preedit = Focused ? Ime.CompositionString ?? "" : "";
        bool showPlaceholder = string.IsNullOrEmpty(Text) && string.IsNullOrEmpty(preedit) && (!Focused || HintWhileFocused);
        Color textColor = showPlaceholder ? VanillaWikiTheme.TextMuted : VanillaWikiTheme.TextPrimary;

        float lineH = VanillaWikiTheme.MeasureText("测A", scale).Y;
        float textY = rect.Y + (rect.Height - lineH) * 0.5f + 1.8f * scale;
        if (ShowSearchIcon)
            WikiChrome.Lens(spriteBatch,rect.X+9,rect.Center.Y-7,Focused?WikiChrome.Gold:VanillaWikiTheme.LinkColor);
        Vector2 textPos = new(rect.X + TextInset, textY + (ShowSearchIcon ? 3f : 0f));

        if (showPlaceholder)
        {
            string ph = TrimToWidth(Placeholder, maxTextWidth, scale);
            VanillaWikiTheme.DrawBorderedText(spriteBatch, ph, textPos + new Vector2(Focused ? 4 : 0, 0), textColor, scale);
            if (Focused && (blinkTimer / 26) % 2 == 0)
                spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)textPos.X,rect.Y+5,2,rect.Height-10),VanillaWikiTheme.AccentGold);
        }
        else if (MaskText)
        {
            string masked = new('*', Math.Min(28, Text.Length + preedit.Length));
            if (Focused && (blinkTimer / 28) % 2 == 0) masked += "|";
            VanillaWikiTheme.DrawBorderedText(spriteBatch, masked, textPos, textColor, scale);
        }
        else
        {
            string full = Text[..caret] + preedit + Text[caret..];
            int caretWithPreedit = caret + preedit.Length;

            // Keep caret inside visible horizontal slice [viewStart .. viewEnd]
            viewStart = Math.Clamp(viewStart, 0, caretWithPreedit);
            while (viewStart < caretWithPreedit && VanillaWikiTheme.MeasureText(full[viewStart..caretWithPreedit], scale).X > maxTextWidth - 6)
                viewStart++;

            int viewEnd = full.Length;
            while (viewEnd > viewStart && VanillaWikiTheme.MeasureText(full[viewStart..viewEnd], scale).X > maxTextWidth)
                viewEnd--;

            string visible = full[viewStart..viewEnd];
            VanillaWikiTheme.DrawBorderedText(spriteBatch, visible, textPos, textColor, scale);

            if (Focused && (blinkTimer / 26) % 2 == 0)
            {
                int caretInVis = Math.Clamp(caretWithPreedit - viewStart, 0, visible.Length);
                float cx = textPos.X + VanillaWikiTheme.MeasureText(visible[..caretInVis], scale).X;
                int cy = rect.Y + 5;
                int ch = Math.Max(12, rect.Height - 10);
                spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)Math.Round(cx), cy, 2, ch), VanillaWikiTheme.AccentGold);
            }
        }

        if (!ReadOnly && !string.IsNullOrEmpty(Text))
        {
            Rectangle clearRect = GetClearButtonRect(rect);
            bool hoverClear = clearRect.Contains(Main.MouseScreen.ToPoint());
            if (hoverClear)
                VanillaWikiTheme.DrawVanillaBox(spriteBatch, clearRect, VanillaWikiTheme.CardHover * 0.65f, VanillaWikiTheme.WindowBorder);
            Color clearColor = hoverClear ? VanillaWikiTheme.AccentGold : VanillaWikiTheme.TextMuted;
            VanillaWikiTheme.DrawCenteredButtonText(spriteBatch, "×", clearRect, clearColor, 0.86f);
        }
    }

    private static string TrimToWidth(string text, float maxWidth, float scale)
    {
        if (string.IsNullOrEmpty(text) || VanillaWikiTheme.MeasureText(text, scale).X <= maxWidth)
            return text;
        for (int len = text.Length - 1; len > 1; len--)
        {
            string sub = text[..len] + "…";
            if (VanillaWikiTheme.MeasureText(sub, scale).X <= maxWidth)
                return sub;
        }
        return text[..1];
    }
}
