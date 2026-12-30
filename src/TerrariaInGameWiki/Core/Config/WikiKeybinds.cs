using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using System.Text.Json;

namespace TerrariaInGameWiki;

public sealed class WikiKeybinds : ModSystem
{
    private HashSet<string>? initializedProfiles;
    public static ModKeybind? ToggleWiki { get; private set; }
    public static ModKeybind? InspectUnderCursor { get; private set; }
    public static ModKeybind? QuickSearch { get; private set; }
    internal static string Label(string name)
    {
        var mode=PlayerInput.UsingGamepad?InputMode.XBoxGamepad:InputMode.Keyboard;
        if(PlayerInput.CurrentProfile is {} profile && profile.InputModes.TryGetValue(mode,out var device) &&
            device.KeyStatus.TryGetValue("TerrariaInGameWiki/"+name,out var keys))return keys.Count==0?WikiL10n.T("未绑定","Unbound"):WikiInteraction.KeyLabel(keys);
        return WikiL10n.T("未绑定","Unbound");
    }
    public override void Load()
    {
        if(Main.dedServ) return;
        ToggleWiki=KeybindLoader.RegisterKeybind(Mod,"ToggleWiki",WikiKeyboardDefaults.Toggle);
        InspectUnderCursor=KeybindLoader.RegisterKeybind(Mod,"InspectUnderCursor",WikiKeyboardDefaults.Inspect);
        QuickSearch=KeybindLoader.RegisterKeybind(Mod,"QuickSearch",WikiKeyboardDefaults.QuickSearch);
    }
    public override void PostUpdateInput()
    {
        if (Main.dedServ || Main.gameMenu || PlayerInput.CurrentlyRebinding || PlayerInput.CurrentProfile is not { } profile)
            return;
        InitializeKeyboard(profile);
    }

    internal void InitializeKeyboard(PlayerInputProfile profile)
    {
        if (initializedProfiles?.Contains(profile.Name) == true)
            return;
        var keyboard = profile.InputModes[InputMode.Keyboard].KeyStatus;
        var toggle = Mod.Name + "/ToggleWiki";
        var inspect = Mod.Name + "/InspectUnderCursor";
        var quick=Mod.Name+"/QuickSearch";
        if (!keyboard.ContainsKey(toggle) || !keyboard.ContainsKey(inspect) || !keyboard.ContainsKey(quick))
            return;

        // tML registers new actions with empty assignments. Initialize each profile once
        // so later changes, including deliberately clearing an assignment, are respected.
        var directory=Path.Combine(Main.SavePath,"TerrariaInGameWiki");
        var path=Path.Combine(directory,"keyboard-profiles-v2.json");
        var legacyPath=Path.Combine(directory,"keyboard-profiles-v1.json");
        try
        {
            initializedProfiles ??= ReadProfiles(path);
            if (!initializedProfiles.Add(profile.Name)) return;
            var legacy=ReadProfiles(legacyPath);
            bool changed = WikiKeyboardDefaults.ApplyForProfile(keyboard,toggle,inspect,quick,legacy.Contains(profile.Name));
            if (changed && !PlayerInput.Save())
            {
                Mod.Logger.Warn("Could not persist the Wiki keyboard assignments for " + profile.Name);
                return;
            }
            if(legacy.Add(profile.Name)) WikiFiles.WriteJson(legacyPath,legacy);
            WikiFiles.WriteJson(path, initializedProfiles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            (initializedProfiles ??= []).Add(profile.Name);
            Mod.Logger.Warn("Could not initialize the Wiki keyboard profile: " + ex.Message);
        }
    }
    private static HashSet<string> ReadProfiles(string path)=>File.Exists(path)
        ? JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(path)) ?? [] : [];
    public override void Unload() { ToggleWiki=null; InspectUnderCursor=null; QuickSearch=null; }
}
public sealed class WikiInputPlayer : ModPlayer
{
    public override void ProcessTriggers(TriggersSet triggersSet) => ProcessWikiKeys();

    public override void UpdateAutopause()
    {
        if (ModContent.GetInstance<UI.WikiUISystem>().IsWikiOpen)
            ProcessWikiKeys();
    }

    private static void ProcessWikiKeys()
    {
        var facade=WikiFacade.Instance;
        if(facade is null || PlayerInput.CurrentlyRebinding || Main.inFancyUI || Main.ingameOptionsWindow || Main.drawingPlayerChat || Main.editSign ||
            Main.editChest || UI.WikiTextField.Active!=null || Main.CurrentInputTextTakerOverride is not null) return;
        bool toggle=WikiKeybinds.ToggleWiki?.JustPressed==true;
        bool quick=WikiKeybinds.QuickSearch?.JustPressed==true;
        bool inspect=WikiKeybinds.InspectUnderCursor?.JustPressed==true;
        if(!toggle && !quick && !inspect)return;
        var ui=ModContent.GetInstance<UI.WikiUISystem>();
        if(inspect && ui.BlocksWorldInspect)
        {
            if(!toggle && !quick)return;
            inspect=false;
        }
        if(inspect && WikiFieldNote.IsNote(CursorResolver.UiItem(out _)))
        {
            ui.ReadFieldNote();
            return;
        }
        ui.CloseFieldNote();
        if(toggle)facade.RequestToggle();
        if(quick)facade.RequestQuickSearch();
        if(inspect)facade.RequestInspect();
    }
}
