using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace TerrariaInGameWiki;

public sealed class WikiClientConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;
    [DefaultValue(true)] public bool AutoPauseInSingleplayer { get; set; } = true;
    [DefaultValue(true)] public bool EnableOnlineFallback { get; set; } = true;
    [DefaultValue(false)] public bool CombineWorldWorkstations { get; set; }
    [DefaultValue(true)] public bool ShowModContent { get; set; } = true;
    [Range(1,500), DefaultValue(50)] public int MaxHistoryEntries { get; set; } = 50;
    [Range(0.5f,2f), DefaultValue(1f)] public float DefaultPanelScale { get; set; } = 1f;
    [DefaultValue(false)] public bool ShowTodoHud { get; set; } = false;
    [Range(0.6f,1.6f), DefaultValue(1f)] public float TodoHudScale { get; set; } = 1f;
}
