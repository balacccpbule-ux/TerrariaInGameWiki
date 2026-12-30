using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public sealed partial class WikiFacade
{
    internal NewModTranslations NewMods {get;}
    private readonly string[] loadedMods;
    private string[]? trackedMods;
    private Task<Action?>? autoJob;
    private Action? autoPreview;
    private CancellationTokenSource? autoStop;
    private AiPlannerSettings? autoProfile;
    private string? autoLanguage;
    private int autoRevision;
    private bool autoError;
    internal bool AutoRunning=>autoJob!=null;
    internal bool AutoFailed=>autoError || NewMods.Progress.Failed;

    internal void PauseNewMods()
    {
        autoProfile=null;
        autoStop?.Cancel();
    }

    internal void PollNewMods(AiPlannerSettings profile)
    {
        string language=WikiTranslationService.CurrentTargetLang;
        if(ReferenceEquals(autoProfile,profile) && language==autoLanguage && autoJob==null && autoRevision==TermRevision)return;
        bool stale=autoProfile==null || autoRevision!=TermRevision || language!=autoLanguage ||
            (profile!=autoProfile && (profile.AiEnabled!=autoProfile.AiEnabled || profile.AutoTranslateWiki!=autoProfile.AutoTranslateWiki ||
            profile.AutoTranslateNewMods!=autoProfile.AutoTranslateNewMods || profile.Model!=autoProfile.Model ||
            profile.EndpointUrl!=autoProfile.EndpointUrl || profile.ApiKey!=autoProfile.ApiKey));
        if(autoJob!=null)
        {
            if(stale || TranslatingMod || Translator.BatchRunning)PauseNewMods();
            bool finished=autoJob.IsCompleted;
            try
            {
                if(!finished)
                {
                    var preview=Interlocked.Exchange(ref autoPreview,null);
                    if(!autoStop!.IsCancellationRequested && !stale)preview?.Invoke();
                    return;
                }
                var publish=autoJob.GetAwaiter().GetResult();
                if(!autoStop!.IsCancellationRequested && !stale)publish?.Invoke();
            }
            catch(OperationCanceledException)when(autoStop!.IsCancellationRequested){}
            catch(Exception ex){autoError=true;TerrariaInGameWikiLog(ex);}
            finally
            {
                if(finished)
                {
                    autoJob=null;
                    autoPreview=null;
                    autoStop!.Dispose();
                    autoStop=null;
                }
            }
            return;
        }
        if(!stale){autoProfile=profile;return;}
        if(TranslatingMod || Translator.BatchRunning)return;
        autoProfile=profile;autoRevision=TermRevision;autoLanguage=language;autoError=false;
        try
        {
            trackedMods??=NewMods.Observe(loadedMods,profile.AutoTranslateWiki && profile.AutoTranslateNewMods);
        }
        catch(Exception ex){autoError=true;TerrariaInGameWikiLog(ex);return;}
        if(trackedMods.Length==0)return;
        autoStop=new CancellationTokenSource();
        var token=autoStop.Token;
        var snapshot=Terms.Snapshot(AutoModFields.Empty);
        var repo=(WikiRepository)Repository;
        var old=Terms.Automatic;
        Action? Prepare(AutoModFields next)
        {
            token.ThrowIfCancellationRequested();
            if(old.Entries.Count==0 && next.Entries.Count==0)return null;
            var display=snapshot.Snapshot(next);
            var entries=display.Raw.Values.Select(display.Apply).ToArray();
            token.ThrowIfCancellationRequested();
            var updateRepo=repo.PrepareTerms(entries);
            var updateSearch=SearchIndex.PrepareTerms(entries);
            token.ThrowIfCancellationRequested();
            // The UI thread commits matching indexes together only if its profile,
            // language and user edits still belong to the original snapshot.
            return ()=>{
                Terms.Automatic=next;
                updateRepo();updateSearch();
                autoRevision=++TermRevision;
            };
        }
        autoJob=Task.Run<Action?>(async ()=>{
            var next=await NewMods.Run(trackedMods,snapshot,profile,language,token,
                fields=>Interlocked.Exchange(ref autoPreview,Prepare(fields))).ConfigureAwait(false);
            return Prepare(next);
        },token);
    }
}
