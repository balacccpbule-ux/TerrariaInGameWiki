namespace TerrariaInGameWiki;

internal enum TeamAction:byte { Take=1, Release, Finish, Reopen }
internal readonly record struct Duty(int Player,bool Done);
internal sealed class TeamJobs
{
    private readonly Dictionary<(int Team,string Board),HashSet<string>> shared=[];
    private readonly Dictionary<(int Team,string Board,string Node),Duty> jobs=[];
    internal void Register(int team,string board,IEnumerable<string> nodes){
        if(team<=0)return;
        if(!shared.ContainsKey((team,board)) && shared.Keys.Count(k=>k.Team==team)>=12){
            var oldest=shared.Keys.First(k=>k.Team==team);
            shared.Remove(oldest);
            foreach(var k in jobs.Keys.Where(k=>k.Team==team&&k.Board==oldest.Board).ToList())jobs.Remove(k);
        }
        var ids=shared[(team,board)]=nodes.ToHashSet(StringComparer.Ordinal);
        foreach(var k in jobs.Keys.Where(k=>k.Team==team&&k.Board==board&&!ids.Contains(k.Node)).ToList())jobs.Remove(k);
    }
    internal bool Shared(int team,string board,string node)=>shared.TryGetValue((team,board),out var s)&&s.Contains(node);
    internal Duty? Read(int team,string board,string node)=>jobs.TryGetValue((team,board,node),out var d)?d:null;
    internal bool Change(int team,string board,string node,int sender,TeamAction action){
        if(!Shared(team,board,node))return false;
        var key=(team,board,node);
        if(action==TeamAction.Take)
            return jobs.Count<2048 && jobs.TryAdd(key,new(sender,false));
        if(!jobs.TryGetValue(key,out var duty)||duty.Player!=sender)return false;
        if(action==TeamAction.Release)return jobs.Remove(key);
        if(action is not (TeamAction.Finish or TeamAction.Reopen))return false;
        jobs[key]=new(sender,action==TeamAction.Finish);
        return true;
    }
    internal IEnumerable<(int Team,string Board,string Node,Duty Job)> Snapshot() =>
        jobs.Select(pair=>(pair.Key.Team,pair.Key.Board,pair.Key.Node,pair.Value)).ToArray();
    internal void Remove(int team,string board,string node)=>jobs.Remove((team,board,node));
    internal void Clear(){shared.Clear();jobs.Clear();}
}
