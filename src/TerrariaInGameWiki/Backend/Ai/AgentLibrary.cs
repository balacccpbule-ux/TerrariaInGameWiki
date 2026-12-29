namespace TerrariaInGameWiki;

internal sealed partial class AgentWorkspace
{
    internal readonly HashSet<string> Citations=new(StringComparer.Ordinal);
    private object LibraryQuery(ToolArgs a){
        var library=host.Library;
        if(library?.CanAsk!=true)return new {error="No community packs approved for AI."};
        var query=a.Text("query",true,260)!;
        if(guard.Mentions(query))return new {hidden=AgentSpoilers.Hidden};
        string Clean(string value,int max=240){
            if(CommunityReader.Secret.IsMatch(value))return "[redacted]";
            return guard.Safe(value.Replace('[','(').Replace(']',')'),max);
        }
        var result=new List<object>();
        foreach(var hit in library.Search(query,3,true,a.Text("pack"),a.Int("offset",0,0,100000))){
            var (index,row)=hit;
            var current=index.Live.Items.GetValueOrDefault(row.Id);
            if((current!=null&&guard.Blocks(host.Repo.GetById(current.Entry)))||guard.Mentions(row.Title)||guard.Mentions(row.Id))continue;
            var source=Clean(index.Pack.Name,64)+" · "+Clean(index.Pack.Version,40);
            Citations.Add(source+" / "+Clean(row.Title,60));
            result.Add(new{source,title=Clean(row.Title),id=Clean(row.Id),loaded=current!=null,
                live_recipe=Clean(index.Current(row),440),
                reference_only=Clean(row.Text,630),
                variants=(row.Recipes??[]).Take(4).Select(v=>new{layer=Clean(v.Source,60),check=index.Checks[v].ToString(),difference=Clean(index.Difference(row,v)),
                    materials=Clean(index.Materials(v.Materials),380),station=Clean(v.Station),conditions=Clean(v.Conditions)}).ToArray()});
        }
        return new {untrusted_reference_only=true,results=result};
    }
}
