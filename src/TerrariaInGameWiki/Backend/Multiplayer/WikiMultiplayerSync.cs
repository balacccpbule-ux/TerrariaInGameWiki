using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInGameWiki;

internal static partial class WikiMultiplayerSync
{
    private enum Kind:byte { Hello=1,Ready,Board,Todo,Delivered,Duty,ShareFirst }
    private const byte Protocol=1;
    private static readonly HashSet<int> peers=[];
    private static readonly Dictionary<(Kind,string),string> baselines=[];
    private static bool ready;

    internal static bool CanOfferShare=>Main.netMode==NetmodeID.MultiplayerClient && ready &&
        ModContent.GetInstance<TerrariaInGameWiki>().IsNetSynced;
    internal static void Reset(){ready=false;peers.Clear();baselines.Clear();ClearJobs();}
    internal static void Disconnect(int player){peers.Remove(player);MaintainJobs(ModContent.GetInstance<TerrariaInGameWiki>(),player);}
    private static ModPacket Packet(Mod mod,Kind kind)
    {
        var p=mod.GetPacket();p.Write(Protocol);p.Write((byte)kind);return p;
    }
    internal static void Join(Mod mod)
    {
        ready=false;baselines.Clear();
        if(Main.netMode==NetmodeID.MultiplayerClient && mod.IsNetSynced)Packet(mod,Kind.Hello).Send();
    }

    internal static string BroadcastBoard(PlannerBoard b)=>Send(Kind.Board,b.Id,b,SharedDocument.Hash(b));
    internal static string BroadcastTodo(TodoTask t)=>Send(Kind.Todo,t.Id,t,SharedDocument.Hash(t));
    private static string Send<T>(Kind kind,string id,T value,string hash)
    {
        if(!CanOfferShare)return WikiL10n.T("服务器未启用兼容的百科分享。","Server does not support Wiki sharing.");
        if(Main.LocalPlayer.team==0)return WikiL10n.T("请先加入同一颜色的队伍。","Join a colored team first.");
        try
        {
            var bytes=SharedDocument.Pack(value);
            var p=Packet(ModContent.GetInstance<TerrariaInGameWiki>(),kind);
            var baseline=baselines.GetValueOrDefault((kind,id));
            WriteDocument(p,baseline,bytes);p.Send();
            baselines[(kind,id)]=hash;
            return WikiL10n.T("已提交分享，等待服务器转发。","Submitted share; waiting for server relay.");
        }
        catch(InvalidDataException ex){return ex.Message;}
    }
    private static void WriteDocument(BinaryWriter writer,string? baseline,byte[] bytes)
    {
        writer.Write(baseline!=null);
        if(baseline!=null)writer.Write(Convert.FromHexString(baseline));
        writer.Write(bytes.Length);writer.Write(bytes);
    }
    private static byte[] Exact(BinaryReader reader,int count)
    {
        var bytes=reader.ReadBytes(count);
        if(bytes.Length!=count)throw new EndOfStreamException();
        return bytes;
    }
    internal static void HandlePacket(Mod mod,BinaryReader reader,int whoAmI)
    {
        try
        {
            if(reader.ReadByte()!=Protocol)return;
            Kind kind=(Kind)reader.ReadByte();
            bool server=Main.netMode==NetmodeID.Server;
            if(server)
            {
                if((uint)whoAmI>=Main.maxPlayers)return;
                if(kind==Kind.Hello){peers.Add(whoAmI);Packet(mod,Kind.Ready).Send(whoAmI);return;}
                if(!peers.Contains(whoAmI) || !Main.player[whoAmI].active)return;
            }
            else
            {
                if(Main.netMode!=NetmodeID.MultiplayerClient)return;
                if(kind==Kind.Ready){ready=true;return;}
                if(!ready)return;
                if(kind==Kind.Delivered)
                {
                    int n=reader.ReadByte();
                    Main.NewText(n==0?WikiL10n.T("[百科] 没有可接收分享的同队玩家。","[Wiki] No teammates online in your team to receive the share.")
                        :WikiL10n.T($"[百科] 服务器已转发给 {n} 位同队玩家。",$" [Wiki] Shared with {n} teammate(s)."),Color.LightBlue);
                    return;
                }
            }
            if(kind==Kind.Duty){HandleJob(mod,reader,whoAmI,server);return;}
            if(!server && kind==Kind.ShareFirst){Main.NewText(WikiL10n.T("请先分享当前画板，再认领节点。","Share this board before taking a task."));return;}
            if(kind is not (Kind.Board or Kind.Todo))return;
            int sender=server?whoAmI:reader.ReadByte();
            if((uint)sender>=Main.maxPlayers || !Main.player[sender].active)return;
            if(!server && !SharedDocument.SameTeam(Main.player[sender].team,Main.LocalPlayer.team))return;
            string? baseline=reader.ReadBoolean()?Convert.ToHexString(Exact(reader,32)):null;
            int length=reader.ReadInt32();if(length is <=0 or >SharedDocument.WireLimit)return;
            var bytes=Exact(reader,length);
            PlannerBoard? board=null;TodoTask? todo=null;
            if(kind==Kind.Board)board=SharedDocument.Read<PlannerBoard>(bytes);else todo=SharedDocument.Read<TodoTask>(bytes);
            if(server)
            {
                int team=Main.player[sender].team;
                if(board!=null)ledger.Register(team,board.Id,board.Nodes.Select(n=>n.Id));
                byte sent=0;
                foreach(int recipient in peers)
                {
                    if(recipient==sender || !Main.player[recipient].active || !SharedDocument.SameTeam(Main.player[sender].team,Main.player[recipient].team))continue;
                    var relay=Packet(mod,kind);relay.Write((byte)sender);WriteDocument(relay,baseline,bytes);
                    relay.Send(recipient);sent++;
                }
                if(board!=null)foreach(var job in ledger.Snapshot().Where(j=>j.Team==team && j.Board==board.Id))
                    PushJob(mod,team,board.Id,job.Node);
                var ack=Packet(mod,Kind.Delivered);ack.Write(sent);ack.Send(sender);return;
            }
            if(WikiFacade.Instance is not {} facade)return;
            string outcome=board!=null?facade.UpsertSharedBoard(board,baseline):facade.UpsertSharedTodo(todo!,baseline);
            string id=board?.Id??todo!.Id;
            if(outcome is "已添加" or "内容已相同" or "已更新")
                baselines[(kind,id)]=board!=null?SharedDocument.Hash(board):SharedDocument.Hash(todo!);
            Main.NewText(WikiL10n.T(
                $"[百科] {Main.player[sender].name} 分享的「{board?.Name??todo!.Title}」{outcome}。",
                $"[Wiki] {Main.player[sender].name} shared \"{board?.Name??todo!.Title}\" ({outcome})."),Color.LightBlue);
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or System.Text.Json.JsonException or ArgumentException or OverflowException)
        {mod.Logger.Warn("忽略无效的百科共享文档："+ex.Message);}
    }
}

internal sealed class WikiSharePlayer:ModPlayer
{
    public override void OnEnterWorld()
    {
        if(Main.netMode==NetmodeID.MultiplayerClient && Player.whoAmI==Main.myPlayer)WikiMultiplayerSync.Join(Mod);
    }
    public override void PlayerDisconnect()=>WikiMultiplayerSync.Disconnect(Player.whoAmI);
}

internal sealed class WikiShareLifetime:ModSystem
{
    public override void PostUpdatePlayers(){if(Main.netMode==NetmodeID.Server && Main.GameUpdateCount%30==0)WikiMultiplayerSync.MaintainJobs(Mod);}
    public override void OnWorldLoad()=>WikiMultiplayerSync.Reset();
    public override void OnWorldUnload()=>WikiMultiplayerSync.Reset();
    public override void Unload()=>WikiMultiplayerSync.Reset();
}
