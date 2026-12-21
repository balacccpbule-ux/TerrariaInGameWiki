using System.Threading;
using System.Threading.Tasks;
using Terraria;
using Terraria.Localization;

namespace TerrariaInGameWiki.UI;

// State is published on the UI thread. The worker only touches the cache and a progress counter.
internal static class UiLanguageSession
{
    private static string Folder=>Path.Combine(Main.SavePath,"TerrariaInGameWiki","Interface");
    internal static string Preference {get;private set;}="auto";
    internal static int Revision {get;private set;}
    private static UiTranslation? active;
    private static CancellationTokenSource? stop;
    private static Task<int>? job;
    private static int count;
    internal static bool Busy=>job!=null;
    internal static int Count=>Volatile.Read(ref count);
    internal static int Total=>active?.Sources.Length??0;
    internal static bool Interrupted {get;private set;}
    internal static string Name=>WikiUi.Native.Concat(WikiUi.Additional).First(x=>x.Code==WikiUi.Language).Name;
    internal static void Start()
    {
        Preference=UiTranslation.Preference(Folder);
        Activate();
    }
    internal static void FollowGame()
    {
        if(Preference=="auto" && !Busy && WikiUi.Normalize(Language.ActiveCulture.Name)!=WikiUi.Language)
            Activate();
    }
    private static void Activate()
    {
        string code=Preference=="auto"?WikiUi.Normalize(Language.ActiveCulture.Name):Preference;
        active=new(Folder,code);
        var labels=active.Load();
        WikiUi.Apply(code,labels);
        count=labels.Count;
        Revision++;
    }
    internal static bool Select(string code)
    {
        if(Busy || code!="auto" && !WikiUi.Known(code))return false;
        try { UiTranslation.Write(Path.Combine(Folder,"language.txt"),code); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
        Preference=code;
        Interrupted=false;
        Activate();
        return true;
    }
    internal static void Begin(AiPlannerService planner,AiPlannerSettings settings)
    {
        if(Busy || active is not {} work || !settings.AiEnabled || !AiPlannerService.IsConfigured(settings) || Count>=Total)return;
        Interrupted=false;
        stop=new CancellationTokenSource();
        var token=stop.Token;
        job=Task.Run(()=>work.FillAsync(async(system,user,ct)=>
            (await planner.CompleteRawAsync(settings,system,user,ct,3000).ConfigureAwait(false)).Content,
            n=>Volatile.Write(ref count,n),token),token);
    }
    internal static void Poll()
    {
        if(job is not {IsCompleted:true} done)return;
        _=done.Exception; // never log raw provider responses
        Interrupted=!done.IsCompletedSuccessfully || done.Result<Total;
        stop?.Dispose();stop=null;job=null;
        Activate();
    }
    internal static void Cancel()=>stop?.Cancel();
    internal static void Stop()
    {
        Cancel();
        stop?.Dispose();stop=null;
        job=null;active=null;
        WikiUi.Apply("");
    }
}
