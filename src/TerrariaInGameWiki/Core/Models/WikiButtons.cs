using System.Text.Json;

namespace TerrariaInGameWiki;

// Button names are persisted per layout. New buttons default to visible in the full layout.
// These choices only affect navigation. They are not permissions, key bindings or AI settings.
[Flags]
internal enum WikiButton
{
    None=0, Progression=1<<0, Todo=1<<1, Planner=1<<2, Ai=1<<3, QuickAi=1<<4,
    AddTask=1<<5, TrackRecipe=1<<6, BuildTree=1<<7,
    CraftCheck=1<<8, Locate=1<<9, Sources=1<<10, FieldGuide=1<<11, Compare=1<<12, Notes=1<<13,
    ModHome=1<<14, TermsMode=1<<15, EditTerms=1<<16, AskGuide=1<<17, Insight=1<<18,
    UsesTree=1<<19, TeamTasks=1<<20, StockDetails=1<<21
}

internal sealed class ButtonProfiles(string folder)
{
    private const WikiButton Minimal=WikiButton.Planner|WikiButton.BuildTree|WikiButton.EditTerms;
    private static readonly WikiButton All=Enum.GetValues<WikiButton>().Aggregate((a,b)=>a|b);
    private readonly string file=Path.Combine(folder,"buttons.json");
    private Version? notified;
    private sealed record Changes(string[]? Full=null,string[]? Light=null,bool HeaderTerms=false);
    private WikiButton fullChanges,lightChanges;
    internal WikiButton Visible(bool light)=>light ? Minimal^lightChanges : All^fullChanges;
    internal bool Customized(bool light)=>(light?lightChanges:fullChanges)!=WikiButton.None;

    internal void Load()
    {
        if(!File.Exists(file))return;
        var changes=JsonSerializer.Deserialize<Changes>(File.ReadAllText(file));
        static WikiButton Parse(string[]? names){
            var result=WikiButton.None;
            foreach(string name in names??[])
                if(Enum.TryParse<WikiButton>(name,out var option) && Enum.IsDefined(option))result|=option;
            return result;
        }
        fullChanges=Parse(changes?.Full);
        lightChanges=Parse(changes?.Light);
        // Old light profiles stored an explicit opt-in. Keep that visible under the new default.
        if(changes?.HeaderTerms!=true)lightChanges&=~WikiButton.EditTerms;
    }
    // Publish only after an atomic write succeeds. None resets only the selected layout.
    internal void Change(bool light,WikiButton option)
    {
        static WikiButton Next(WikiButton current,WikiButton option)=>option==WikiButton.None?0:current^option;
        var full=light?fullChanges:Next(fullChanges,option);
        var lite=light?Next(lightChanges,option):lightChanges;
        static string[] Names(WikiButton options)=>Enum.GetValues<WikiButton>().Where(x=>(options&x)!=0).Select(x=>x.ToString()).ToArray();
        UiTranslation.Write(file,JsonSerializer.Serialize(new Changes(Names(full),Names(lite),HeaderTerms:true)));
        fullChanges=full;lightChanges=lite;
    }
    internal void NotifyOnce(Version version,Action show)
    {
        if(notified==version)return;
        var tipFile=Path.Combine(folder,$"tips-{version}.seen");
        notified=version;
        if(File.Exists(tipFile))return;
        show();
        UiTranslation.Write(tipFile,version.ToString());
    }
}
