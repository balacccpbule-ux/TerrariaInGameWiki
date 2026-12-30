using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem
{
    // SilkyUI reads Main.mouse* once before its own hit tests, outside Terraria's
    // UserInterface and LegacyGameInterfaceLayer. Let it update and send MouseLeave.
    public override void PostSetupContent()
    {
        if(Main.dedServ)return;
        // ModSystem ordering is not a z-order. Filter *after* all mods have submitted
        // their layers, including non-Legacy layers and HUDs added after the cursor.
        var compose=typeof(SystemLoader).GetMethod(nameof(SystemLoader.ModifyInterfaceLayers),new[]{typeof(List<GameInterfaceLayer>)});
        if(compose!=null)MonoModHooks.Add(compose,(Action<Action<List<GameInterfaceLayer>>,List<GameInterfaceLayer>>)ComposeLayers);
        if(!ModLoader.TryGetMod("SilkyUIFramework",out var silky))return;
        var manager=silky.Code.GetType("SilkyUIFramework.SilkyUIManager");
        var update=manager?.GetMethod("Update",new[]{typeof(GameTime)});
        if(update==null || update.IsStatic || update.ReturnType!=typeof(void))
        {
            Mod.Logger.Warn("SilkyUI pointer guard unavailable for this version.");
            return;
        }
        try
        {
            MonoModHooks.Add(update,(Action<Action<object,GameTime>,object,GameTime>)GuardSilkyUI);
        }
        catch(Exception ex)
        {
            Mod.Logger.Warn($"SilkyUI pointer guard unavailable ({ex.GetType().Name}).");
        }
    }

    private bool FullscreenWiki=>isOpen && mainState?.IsMaximized==true && !Main.gameMenu && !Main.inFancyUI &&
        !Main.ingameOptionsWindow && !Main.mapFullscreen && !Main.LocalPlayer.dead;

    private void ComposeLayers(Action<List<GameInterfaceLayer>> original,List<GameInterfaceLayer> layers)
    {
        original(layers);
        if(!FullscreenWiki || !layers.Any(layer=>layer.Name=="TerrariaInGameWiki: Main Panel" && layer.Active))return;
        // tML reactivates the layers at the beginning of the next frame. Keep the
        // inventory, chests, mod windows and all their contents exactly as they were.
        foreach(var layer in layers)
            if(!WikiPointerShield.VisibleInFullscreen(layer.Name))layer.Active=false;
    }

    private void GuardSilkyUI(Action<object,GameTime> original,object manager,GameTime time)
    {
        if(Main.gameMenu || !(pointerShield.Active || HitsWindow(Main.MouseScreen.ToPoint())))
        {
            original(manager,time);return;
        }
        using var mask=new HiddenPointer();
        original(manager,time);
    }

    // Scope all changes to a single foreign callback, including exceptions and nested callbacks.
    private readonly ref struct HiddenPointer
    {
        private readonly int x=Main.mouseX,y=Main.mouseY,px=PlayerInput.MouseX,py=PlayerInput.MouseY;
        private readonly bool left=Main.mouseLeft,right=Main.mouseRight,middle=Main.mouseMiddle,x1=Main.mouseXButton1,x2=Main.mouseXButton2;
        private readonly bool leftRelease=Main.mouseLeftRelease,rightRelease=Main.mouseRightRelease;
        private readonly int wheel=PlayerInput.ScrollWheelDelta,uiWheel=PlayerInput.ScrollWheelDeltaForUI;
        public HiddenPointer()
        {
            Main.mouseX=Main.mouseY=PlayerInput.MouseX=PlayerInput.MouseY=-10000;
            Main.mouseLeft=Main.mouseRight=Main.mouseMiddle=Main.mouseXButton1=Main.mouseXButton2=false;
            Main.mouseLeftRelease=Main.mouseRightRelease=false;
            PlayerInput.ScrollWheelDelta=PlayerInput.ScrollWheelDeltaForUI=0;
        }
        public void Dispose()
        {
            Main.mouseX=x;Main.mouseY=y;PlayerInput.MouseX=px;PlayerInput.MouseY=py;
            Main.mouseLeft=left;Main.mouseRight=right;Main.mouseMiddle=middle;Main.mouseXButton1=x1;Main.mouseXButton2=x2;
            Main.mouseLeftRelease=leftRelease;Main.mouseRightRelease=rightRelease;
            PlayerInput.ScrollWheelDelta=wheel;PlayerInput.ScrollWheelDeltaForUI=uiWheel;
        }
    }
}
