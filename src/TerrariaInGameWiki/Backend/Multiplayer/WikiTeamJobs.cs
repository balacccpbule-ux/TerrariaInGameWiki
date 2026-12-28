using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static partial class WikiMultiplayerSync
{
    private static readonly TeamJobs ledger=new();
    private static readonly Dictionary<(int,string,string),Duty> clientJobs=[];
    private static readonly Dictionary<int,ulong> lastChange=[];
    private static void ClearJobs(){ledger.Clear();clientJobs.Clear();lastChange.Clear();}
    internal static Duty? Assignment(string board,string node){
        if(!CanOfferShare)return null;
        int team=Main.LocalPlayer.team;
        if(team==0||!clientJobs.TryGetValue((team,board,node),out var d))return null;
        var owner=Main.player[d.Player];
        return owner.active&&owner.team==team?d:null;
    }
    internal static void RequestJob(string board,string node,TeamAction action)
    {
        if(!CanOfferShare||Main.LocalPlayer.team<=0)return;
        var packet=Packet(ModContent.GetInstance<TerrariaInGameWiki>(),Kind.Duty);
        packet.Write(board);packet.Write(node);packet.Write((byte)action);packet.Send();
    }
    private static void PushJob(Mod mod,int team,string board,string node,int only=-1)
    {
        var d=ledger.Read(team,board,node);
        foreach(int id in peers){
            if((only>=0&&id!=only)||!Main.player[id].active||!SharedDocument.SameTeam(team,Main.player[id].team))continue;
            var packet=Packet(mod,Kind.Duty);
            packet.Write(board);packet.Write(node);packet.Write((byte)team);packet.Write((short)(d?.Player??-1));
            packet.Write(d?.Done??false);packet.Send(id);
        }
    }
    private static void HandleJob(Mod mod,BinaryReader r,int who,bool server)
    {
        string board=r.ReadString(),node=r.ReadString();
        if(board.Length is <1 or >200||node.Length is <1 or >200)return;
        if(server){
            int team=Main.player[who].team;
            if(team<=0)return;
            if(lastChange.TryGetValue(who,out var last)&&Main.GameUpdateCount-last<6)return;
            lastChange[who]=Main.GameUpdateCount;
            if(!ledger.Shared(team,board,node)){
                Packet(mod,Kind.ShareFirst).Send(who);return;
            }
            bool accepted=ledger.Change(team,board,node,who,(TeamAction)r.ReadByte());
            PushJob(mod,team,board,node,accepted?-1:who);
        }else{
            int team=r.ReadByte(),owner=r.ReadInt16();bool done=r.ReadBoolean();
            if(!SharedDocument.SameTeam(team,Main.LocalPlayer.team))return;
            var key=(team,board,node);
            if(owner<0)clientJobs.Remove(key);
            else if(owner<Main.maxPlayers && (clientJobs.Count<2048||clientJobs.ContainsKey(key)))
                clientJobs[key]=new(owner,done);
        }
    }
    internal static void MaintainJobs(Mod mod,int kicked=-1)
    {
        if(Main.netMode==NetmodeID.MultiplayerClient){
            if(kicked>=0){
                foreach(var k in clientJobs.Where(p=>p.Value.Player==kicked).Select(p=>p.Key).ToArray())clientJobs.Remove(k);
            }
            return;
        }
        if(Main.netMode!=NetmodeID.Server)return;
        if(kicked>=0)lastChange.Remove(kicked);
        foreach(var (team,board,node,job) in ledger.Snapshot()){
            var p=Main.player[job.Player];
            if(job.Player!=kicked&&p.active&&p.team==team)continue;
            ledger.Remove(team,board,node);PushJob(mod,team,board,node);
        }
    }
}
