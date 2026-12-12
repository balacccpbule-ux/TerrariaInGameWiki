using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace TerrariaInGameWiki;

internal sealed class AiVisitPlayer:ModPlayer
{
    internal AiVisitLimit Visits {get;private set;}=new();
    public override void Initialize()=>Visits=new();
    internal static AiVisitLimit? Current=>!Main.dedServ && !Main.gameMenu && Main.LocalPlayer is {active:true} player?
        player.GetModPlayer<AiVisitPlayer>().Visits:null;
    internal static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public override void SaveData(TagCompound tag)
    {
        var v=Visits;
        if(v.Openings==0 && v.Choice==VisitChoice.Undecided && v.Period==30 && v.Allowance==2 && v.Window==5)return;
        tag["choice"]=(int)v.Choice;tag["opens"]=v.Openings;tag["period"]=v.Period;
        tag["allowance"]=v.Allowance;tag["window"]=v.Window;tag["starts"]=v.Starts.ToList();
        if(v.WindowStart is long start)tag["start"]=start;
    }
    public override void LoadData(TagCompound tag)
    {
        int Get(string key,int fallback)=>tag.TryGet<int>(key,out var n)?n:fallback;
        Visits.Restore((VisitChoice)Get("choice",0),Get("opens",0),Get("period",30),Get("allowance",2),Get("window",5),
            tag.GetList<long>("starts"),tag.TryGet<long>("start",out var s)?s:null);
    }
}
