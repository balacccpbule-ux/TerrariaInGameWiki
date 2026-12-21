using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.ModLoader.Config.UI;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

public sealed class WikiHotkeyConfigElement : ConfigElement
{
    public override void OnBind()
    {
        base.OnBind();
        DrawLabel=false;
        Height.Set(WikiKeyboardEditor.PanelHeight+8,0);
        var editor=new WikiKeyboardEditor();
        editor.Left.Set(6,0);
        editor.Top.Set(4,0);
        editor.Width.Set(-12,1);
        Append(editor);
    }
}

internal sealed class WikiKeyboardEditor : UIElement
{
    internal const int PanelHeight=172;
    private sealed record Binding(string Name,string Default,string Chinese,string English)
    {
        internal string Action=>"TerrariaInGameWiki/"+Name;
        internal string Title=>WikiUi.T(Chinese,English);
    }

    private static readonly Binding[] Bindings=[
        new(nameof(WikiKeybinds.ToggleWiki),WikiKeyboardDefaults.Toggle,"开关百科","Toggle wiki"),
        new(nameof(WikiKeybinds.QuickSearch),WikiKeyboardDefaults.QuickSearch,"便携速查","Quick search"),
        new(nameof(WikiKeybinds.InspectUnderCursor),WikiKeyboardDefaults.Inspect,"光标查词","Inspect cursor")
    ];
    private readonly List<AdventureButton> keyButtons=[];
    private Binding? listening;
    private PlayerInputProfile? profile;
    private KeyboardState previous;
    private long expires;
    private string message="";
    private bool error;
    internal bool Capturing=>listening!=null;

    internal WikiKeyboardEditor()
    {
        Width.Set(0,1);Height.Set(PanelHeight,0);
        for(int i=0;i<Bindings.Length;i++)
        {
            var binding=Bindings[i];
            int y=30+35*i;
            var change=AdventureLayout.Place(this,new AdventureButton("",()=>Begin(binding)),118,y,0,30);
            change.Width.Set(-257,1);
            keyButtons.Add(change);
            var clear=AdventureLayout.Place(this,new AdventureButton(WikiUi.T("清除","Clear"),()=>Assign(binding,null)),0,y,58,30);
            clear.Left.Set(-134,1);
            var reset=AdventureLayout.Place(this,new AdventureButton(WikiUi.T("默认 ","Reset ")+binding.Default,
                ()=>Assign(binding,binding.Default)),0,y,71,30);
            reset.Left.Set(-71,1);
        }
        Refresh();
    }

    private void Begin(Binding binding)
    {
        if(listening==binding){Cancel();return;}
        if(!Editable())return;
        WikiTextField.Active?.Blur();
        listening=binding;
        previous=Main.keyState;
        expires=Environment.TickCount64+15000;
        Show(WikiUi.T("按下新键，Esc 取消。","Press a new key. Esc cancels."),false);
        Refresh();
    }

    internal void Cancel()
    {
        listening=null;message="";Refresh();
    }
    public override void OnDeactivate(){Cancel();base.OnDeactivate();}

    private bool Editable()
    {
        if(PlayerInput.CurrentProfile is not {AllowEditting:true} current ||
            !current.InputModes.ContainsKey(InputMode.Keyboard) || PlayerInput.CurrentlyRebinding)
        {
            Show(WikiUi.T("请先在控制设置中切换至自定义方案。","Select the Custom profile under Controls first."),true);
            return false;
        }
        return true;
    }
    private void Show(string text,bool failed){message=text;error=failed;}

    private void Assign(Binding binding,string? key)
    {
        listening=null;
        if(!Editable()){Refresh();return;}
        var current=PlayerInput.CurrentProfile;
        ModContent.GetInstance<WikiKeybinds>().InitializeKeyboard(current);
        var keys=current.InputModes[InputMode.Keyboard].KeyStatus;
        try
        {
            if(WikiKeyboardDefaults.TrySave(keys,binding.Action,key,PlayerInput.Save,out var conflict))
                Show(WikiUi.T("按键已保存到当前键盘方案。","Saved to the current keyboard profile."),false);
            else if(conflict!=null)
            {
                string owner=Bindings.FirstOrDefault(b=>b.Action==conflict)?.Title??conflict switch{
                    "QuickHeal"=>WikiUi.T("快速治疗","Quick Heal"),
                    "Inventory"=>WikiUi.T("物品栏","Inventory"),
                    _=>conflict};
                Show(WikiUi.T($"{key} 已被「{owner}」占用，请换一个键。",$"{key} is used by {owner}. Choose another key."),true);
            }
            else SaveFailed();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            SaveFailed();
        }
        Refresh();
    }
    private void SaveFailed()=>Show(WikiUi.T("保存失败，已保留原按键。","Could not save. Original binding kept."),true);

    private void Refresh()
    {
        profile=PlayerInput.CurrentProfile;
        if(profile==null || !profile.InputModes.TryGetValue(InputMode.Keyboard,out var mode))return;
        for(int i=0;i<Bindings.Length;i++)
        {
            var binding=Bindings[i];
            var keys=mode.KeyStatus.GetValueOrDefault(binding.Action);
            keyButtons[i].Label=listening==binding?WikiUi.T("请按键…","Press a key…"):
                keys is {Count:>0}?WikiInteraction.KeyLabel(keys):WikiUi.T("未绑定","Unbound");
        }
    }

    public override void Update(GameTime time)
    {
        base.Update(time);
        if(profile!=PlayerInput.CurrentProfile){Cancel();return;}
        if(listening==null)return;
        if((Main.mouseLeft || Main.mouseRight) && !ContainsPoint(Main.MouseScreen)){Cancel();return;}
        if(Environment.TickCount64>=expires || !Main.hasFocus || PlayerInput.CurrentlyRebinding){Cancel();return;}
        KeyboardState keyboard=Main.keyState;
        foreach(Keys key in keyboard.GetPressedKeys())
        {
            if(previous.IsKeyDown(key) || key==Keys.None)continue;
            if(key==Keys.Escape){Cancel();return;}
            Assign(listening,key.ToString());
            break;
        }
        previous=keyboard;
    }

    protected override void DrawSelf(SpriteBatch sb)
    {
        var rect=GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(sb,rect,VanillaWikiTheme.WindowBg,VanillaWikiTheme.WindowBorder);
        var title=WikiUi.T("键盘方案 · ","Keyboard · ")+(profile?.Name??"—");
        VanillaWikiTheme.DrawBorderedText(sb,title,new Vector2(rect.X+8,rect.Y+5),VanillaWikiTheme.AccentGold,0.75f);
        for(int i=0;i<Bindings.Length;i++)
            VanillaWikiTheme.DrawBorderedText(sb,Bindings[i].Title,new Vector2(rect.X+8,rect.Y+36+i*35),VanillaWikiTheme.TextPrimary,0.72f);
        var tip=message.Length>0?message:WikiUi.T("单击键位后按新键，自动保存。","Click a binding and press a key to save.");
        VanillaWikiTheme.DrawBorderedText(sb,tip,new Vector2(rect.X+8,rect.Y+139),error?Color.Salmon:VanillaWikiTheme.TextSecondary,0.68f);
    }
}
