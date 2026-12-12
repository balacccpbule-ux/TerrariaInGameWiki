using Newtonsoft.Json;
using Terraria.ModLoader.Config;

namespace TerrariaInGameWiki;

// Bindings belong to the active tModLoader input profile. This page edits that profile
// directly so ModConfig reloads never overwrite changes made under Controls.
public sealed class WikiHotkeyConfig : ModConfig
{
    public override ConfigScope Mode=>ConfigScope.ClientSide;

    [JsonIgnore,ShowDespiteJsonIgnore,CustomModConfigItem(typeof(UI.WikiHotkeyConfigElement))]
    public string Shortcuts=>string.Empty;
}
