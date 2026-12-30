using System.Text.Json;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal static class WikiButtonsUI
{
    private static ButtonProfiles layouts=null!;
    internal static bool Light=>ModContent.GetInstance<WikiClientConfig>()?.LightweightMode==true;
    internal static WikiButton Visible=>layouts.Visible(Light);
    internal static bool Has(WikiButton option)=>(Visible&option)!=0;
    internal static bool Customized=>layouts.Customized(Light);
    internal static void Change(WikiButton option)=>layouts.Change(Light,option);
    internal static void Load()
    {
        layouts=new(Path.Combine(Main.SavePath,"TerrariaInGameWiki","Interface"));
        try{layouts.Load();}
        catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException){
            ModContent.GetInstance<WikiUISystem>().Mod.Logger.Warn("Could not read Wiki button preferences. "+ex.Message);
        }
    }
    internal static void NotifyOnce(Version version,Action show)
    {
        try{
            layouts.NotifyOnce(version,show);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            ModContent.GetInstance<WikiUISystem>().Mod.Logger.Warn("Could not save Wiki Tips status. "+ex.Message);
        }
    }
}
