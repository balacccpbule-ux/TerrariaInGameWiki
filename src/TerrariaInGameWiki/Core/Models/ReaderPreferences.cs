using System.Text.Json;

namespace TerrariaInGameWiki;

// Local counters only. No search terms, article IDs or play history.
internal sealed class ReaderPreferences
{
    private sealed record State(bool AutoFold=false,bool Hints=true,bool Finished=false,long Visits=0,
        Dictionary<string,long>? Recent=null,HashSet<string>? Seen=null);
    private readonly string path;
    private State state=new();
    private readonly HashSet<string> tried=[];
    internal bool OfferTour=>!state.Finished;
    internal bool Shortcuts=>state.Hints;
    internal bool AutoFold=>state.AutoFold;
    internal bool SaveFailed{get;private set;}
    internal ReaderPreferences(string folder)
    {
        path=Path.Combine(folder,"reading.json");
        try{
            if(File.Exists(path))state=JsonSerializer.Deserialize<State>(File.ReadAllText(path))??new();
        }catch(Exception e) when(e is JsonException or IOException or UnauthorizedAccessException){}
    }
    private void Save()
    {
        try{UiTranslation.Write(path,JsonSerializer.Serialize(state));SaveFailed=false;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){SaveFailed=true;}
    }
    internal void FinishTour(){state=state with {Finished=true};Save();}
    internal void ToggleFold(){state=state with {AutoFold=!AutoFold,Visits=0,Recent=null};Save();}
    internal void ToggleHints(){state=state with {Hints=!Shortcuts};tried.Clear();Save();}
    internal void Reset(){state=new(AutoFold,Shortcuts);tried.Clear();Save();}
    internal void Visit()
    {
        if(!AutoFold)return;
        state=state with {Visits=state.Visits+1};
        if(state.Visits%5==0)Save();
    }
    internal void Use(string name)
    {
        if(!AutoFold)return;
        var recent=state.Recent??new();
        recent[name]=state.Visits;
        state=state with {Recent=recent};
        Save();
    }
    internal bool Folded(string name)=>AutoFold && state.Visits-(state.Recent?.GetValueOrDefault(name)??0)>=20;
    internal bool Hint(string key)
    {
        if(!Shortcuts || state.Seen?.Contains(key)==true || tried.Add(key))return false;
        var seen=state.Seen??new();
        seen.Add(key);
        state=state with {Seen=seen};
        Save();
        return true;
    }
}
