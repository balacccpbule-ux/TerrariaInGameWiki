using Microsoft.Xna.Framework;
using Terraria;

namespace TerrariaInGameWiki.UI;

// Alternative palettes affect only the wiki surfaces. Item rarity, health, recipe
// state and user-chosen drawing colours retain their game semantics.
internal sealed class WikiPalette(string id,string zh,string en,Color dark,Color panel,Color bright,Color line,Color accent,Color link,Color? selected=null)
{
    internal readonly string Id=id;
    internal string Name=>WikiUi.T(zh,en);
    internal readonly Color Dark=dark,Panel=panel,Bright=bright,Line=line,Accent=accent,Link=link;
    internal readonly Color Border=Color.Lerp(dark,Color.Black,.29f);
    internal readonly Color Card=Color.Lerp(panel,bright,.17f);
    internal readonly Color CardAlt=Color.Lerp(panel,bright,.08f);
    internal readonly Color Header=Color.Lerp(panel,dark,.56f);
    internal readonly Color Sidebar=Color.Lerp(panel,dark,.27f);
    internal readonly Color Hover=Color.Lerp(panel,bright,.64f);
    internal readonly Color Button=Color.Lerp(panel,bright,.34f);
    internal readonly Color Active=selected??Color.Lerp(panel,bright,.76f);
    internal readonly bool Contrast=selected.HasValue;
    internal readonly Color Muted=Color.Lerp(line,Color.White,.51f);
    internal static readonly WikiPalette[] All=[
        new("classic","原版","Classic",new(24,33,66),new(42,54,100),new(92,120,214),new(64,88,148),new(255,231,69),new(132,220,255)),
        new("reef","深海","Reef",new(10,27,43),new(21,53,74),new(45,115,151),new(60,119,148),new(136,244,224),new(146,220,255)),
        new("pine","松林","Pine",new(16,32,33),new(30,60,56),new(61,121,101),new(72,125,107),new(232,231,151),new(143,237,212)),
        new("dusk","暮紫","Dusk",new(33,25,50),new(58,44,81),new(114,86,157),new(120,99,154),new(255,201,169),new(204,193,255)),
        new("ember","暖棕","Ember",new(38,27,27),new(69,49,43),new(142,93,68),new(147,104,84),new(255,211,133),new(163,226,231)),
        new("slate","石墨","Slate",new(22,25,32),new(44,50,62),new(88,103,125),new(99,114,136),new(182,222,255),new(168,230,237)),
        new("indigo","靛蓝 × 杏橙","Indigo & apricot",new(16,21,48),new(35,43,88),new(76,98,168),new(85,119,190),new(255,202,126),new(132,221,255),new(115,53,31)),
        new("lagoon","青碧 × 珊瑚","Teal & coral",new(8,29,38),new(18,59,68),new(36,116,126),new(56,137,147),new(255,174,156),new(121,239,230),new(106,41,57)),
        new("plum","梅紫 × 青柠","Plum & lime",new(34,18,45),new(64,36,77),new(122,72,142),new(135,95,156),new(212,247,117),new(255,178,219),new(56,79,39))
    ];
    internal static WikiPalette Current {get;private set;}=All[0];
    internal static bool Classic=>Current==All[0];
    private static string FileName=>Path.Combine(Main.SavePath,"TerrariaInGameWiki","Interface","palette.json");
    internal static void Load()
    {
        Current=All[0];
        try
        {
            if(!File.Exists(FileName))return;
            string? saved=System.Text.Json.JsonSerializer.Deserialize<string>(File.ReadAllText(FileName));
            Current=All.FirstOrDefault(p=>p.Id==saved)??All[0];
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){}
    }
    internal bool Select()
    {
        try{WikiFiles.WriteJson(FileName,Id);Current=this;return true;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
}
