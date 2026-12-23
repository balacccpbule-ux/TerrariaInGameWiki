namespace TerrariaInGameWiki;

internal enum VisitChoice { Undecided, Enabled, Declined }
internal enum VisitScreen { Chat, Invitation, Waiting, CanReopen }

// Times are UTC Unix seconds. Only successful new visits enter the rolling quota.
internal sealed class AiVisitLimit
{
    internal const int MaxMinutes=1440,MaxVisits=100;
    internal const int DefaultPeriod=30,DefaultAllowance=2,DefaultWindow=5;
    internal int Period {get;private set;}=DefaultPeriod;
    internal int Allowance {get;private set;}=DefaultAllowance;
    internal int Window {get;private set;}=DefaultWindow;
    internal void ResetDefaults()=>Restore(VisitChoice.Undecided,0,DefaultPeriod,DefaultAllowance,DefaultWindow,[],null);
    internal VisitChoice Choice {get;private set;}
    internal int Openings {get;private set;}
    private readonly List<long> starts=[];
    internal IReadOnlyList<long> Starts=>starts;
    internal long? WindowStart {get;private set;}
    private bool admitted,visible;
    internal bool CanUse=>Choice!=VisitChoice.Enabled || admitted;
    internal bool Inviting=>Choice==VisitChoice.Undecided && Openings>=2;

    internal void Configure(int period,int allowance,int window)
    {
        Period=Math.Clamp(period,1,MaxMinutes);
        Allowance=Math.Clamp(allowance,1,MaxVisits);
        Window=Math.Clamp(window,0,MaxMinutes);
    }

    internal void Restore(VisitChoice choice,int openings,int period,int allowance,int window,IEnumerable<long> history,long? windowStart)
    {
        Configure(period,allowance,window);
        Choice=Enum.IsDefined(choice)?choice:VisitChoice.Undecided;
        Openings=Math.Clamp(openings,0,2);
        starts.Clear();starts.AddRange(history.Where(t=>t>=0 && t<=253402300799L).Order().TakeLast(MaxVisits));
        WindowStart=windowStart is >=0 and <=253402300799L?windowStart:null;
        admitted=false;visible=false;
    }

    internal void Choose(bool enable,long now)
    {
        var next=enable?VisitChoice.Enabled:VisitChoice.Declined;
        if(Choice==next)return;
        Choice=next;starts.Clear();WindowStart=null;admitted=false;
        if(enable && visible)TryEnter(now);
    }

    internal void Observe(bool wikiOpen,bool assistantVisible,long now)
    {
        if(!wikiOpen){admitted=false;visible=false;return;}
        if(assistantVisible && !visible)
        {
            if(Choice==VisitChoice.Undecided)Openings=Math.Min(2,Openings+1);
            if(Choice==VisitChoice.Enabled && !admitted)TryEnter(now);
        }
        visible=assistantVisible;
    }

    private bool WithinWindow(long now)=>WindowStart is long start && now>=start && now-start<60L*Window;
    internal long WaitSeconds(long now)=>Choice!=VisitChoice.Enabled || admitted || WithinWindow(now)?0:NextOpening(now)-now;
    internal static string Countdown(long seconds)=>$"{seconds/60:00}:{seconds%60:00}";

    internal long NextOpening(long now)
    {
        if(starts.Count<Allowance)return now;
        return Math.Max(now,starts[^Allowance]+60L*Period);
    }

    internal bool TryEnter(long now)
    {
        if(Choice!=VisitChoice.Enabled || admitted)return true;
        if(WithinWindow(now)){admitted=true;return true;}
        if(NextOpening(now)>now)return false;
        starts.RemoveAll(t=>t<=now-60L*MaxMinutes);
        if(starts.Count>=MaxVisits)starts.RemoveAt(0);
        starts.Add(now);WindowStart=now;admitted=true;return true;
    }

    internal VisitScreen Screen(long now)=>Inviting?VisitScreen.Invitation:CanUse?VisitScreen.Chat:
        NextOpening(now)>now?VisitScreen.Waiting:VisitScreen.CanReopen;
}
