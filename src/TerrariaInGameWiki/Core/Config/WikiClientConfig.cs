using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace TerrariaInGameWiki;

public sealed class WikiClientConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;
    [DefaultValue(false)] public bool LightweightMode {get;set;}
    [DefaultValue(true)] public bool ShowComparisonHint { get; set; } = true;
    [DefaultValue(true)] public bool AutoPauseInSingleplayer { get; set; } = true;
    [DefaultValue(true)] public bool EnableOnlineFallback { get; set; } = true;
    [DefaultValue(true)] public bool ShowConversionQuotes { get; set; } = true;
    [DefaultValue(false)] public bool CombineWorldWorkstations { get; set; }
    [DefaultValue(true)] public bool ShowModContent { get; set; } = true;
    [Range(1,500), DefaultValue(50)] public int MaxHistoryEntries { get; set; } = 50;
    [Range(0.5f,2f), DefaultValue(1f)] public float DefaultPanelScale { get; set; } = 1f;
    private const int DefaultOpacity=50;
    [Range(0,100),DefaultValue(DefaultOpacity)] public int WikiBackgroundOpacity {get;set;}=DefaultOpacity;
    [Range(0,100),DefaultValue(DefaultOpacity)] public int PlannerBackgroundOpacity {get;set;}=DefaultOpacity;

    // Saved together with the two values. Do not expose a migration switch in Mod Config.
    [Newtonsoft.Json.JsonProperty] private bool OpacityDefaults130 {get;set;}
    internal bool ApplyOpacityDefaults()
    {
        if(OpacityDefaults130)return true;
        var next=(WikiClientConfig)ConfigManager.GeneratePopulatedClone(this);
        next.WikiBackgroundOpacity=next.PlannerBackgroundOpacity=DefaultOpacity;
        next.OpacityDefaults130=true;
        return this.SaveChanges(next)==ConfigSaveResult.Success;
    }
#if WIKI_LOCAL_COMPANION
    [DefaultValue(false)] public bool CompanionEnabled { get; set; }
#endif
    [DefaultValue(false)] public bool ShowTodoHud { get; set; } = false;
    [Range(0.6f,1.6f), DefaultValue(1f)] public float TodoHudScale { get; set; } = 1f;
}
