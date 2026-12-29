using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

internal sealed class AgentDispatcher(bool onGameThread)
{
    private readonly int thread=Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> queue=new();
    internal Task<T> Run<T>(Func<T> action,CancellationToken token,bool nextFrame=false)
    {
        token.ThrowIfCancellationRequested();
        if(!onGameThread || !nextFrame && Environment.CurrentManagedThreadId==thread)return Task.FromResult(action());
        var source=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        int admitted=0;
        var registration=token.Register(()=>{if(Interlocked.CompareExchange(ref admitted,2,0)==0)source.TrySetCanceled(token);});
        queue.Enqueue(()=>{try{if(Interlocked.CompareExchange(ref admitted,1,0)!=0)return;token.ThrowIfCancellationRequested();source.TrySetResult(action());}
            catch(OperationCanceledException){source.TrySetCanceled(token);}catch(Exception e){source.TrySetException(e);}finally{registration.Dispose();}});
        return source.Task;
    }
    internal void Pump()
    {
        int ready=queue.Count;long start=System.Diagnostics.Stopwatch.GetTimestamp();
        while(ready-->0 && queue.TryDequeue(out var job))
        {
            job();
            if(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds>=2)break;
        }
    }
    internal void DrainCancelled(){while(queue.TryDequeue(out var job))job();}
}

internal sealed class AgentEnvironment
{
    internal readonly string DirectoryPath;
    internal readonly IWikiRepository Repo;
    internal readonly IWikiSearchEngine Search;
    internal readonly PlannerService Planner;
    internal readonly TodoService Todos;
    internal readonly WikiHistoryManager History;
    internal readonly IEntityRelationService Relations;
    internal readonly AgentJournal Journal;
    private readonly Action<string>? warn;
    internal CommunityLibrary? Library {get;set;}
    internal readonly AgentDispatcher Dispatcher;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> recipeTerms=new(StringComparer.Ordinal);
    internal string RecipeSearchTerm(string text)=>recipeTerms.GetOrAdd(text,static s=>Pinyin.Key(s));
    internal Func<int,string> StationName;
    internal Func<string,CancellationToken,Task<WikiEntry?>>? OnlineLookup {get;set;}
    internal Func<CancellationToken,Task<WorkstationStorage>>? GetWorkshopAsync {get;set;}
    internal Func<WorkstationStorage>? GetWorkstationStorage {get;set;}
    internal Func<IReadOnlyList<BackpackSlot>?> GetBackpack {get;set;}=()=>null;
    internal Func<AgentTrail> GetTrail;
    internal Action<AgentTrail> SetTrail;
    internal Func<AgentPage> GetPage;
    internal Action<AgentPage> SetPage;
    internal Func<string,bool> ViewingReceiptFrom=_=>false;
    internal AgentEnvironment(string directory,IWikiRepository repo,IWikiSearchEngine search,PlannerService planner,TodoService todos,
        WikiHistoryManager? history=null,Func<int,string>? station=null,bool gameThread=false,Action<string>? warn=null)
    {
        this.warn=warn;DirectoryPath=directory;Repo=repo;Search=search;Planner=planner;Todos=todos;
        History=history??new WikiHistoryManager(repo,32,Path.Combine(directory,"agent_bookmarks.json"));
        Relations=new EntityRelationService(repo);Journal=new(directory,History.BookmarkPath);Dispatcher=new(gameThread);
        StationName=station??(id=>repo.ResolveLink(new(TileId:id))?.Title??$"制作站 #{id}");
        string epoch=Guid.NewGuid().ToString("N");
        var trail=new AgentTrail(epoch,null,[]);var page=new AgentPage(epoch,"closed",null);
        GetTrail=()=>trail;SetTrail=value=>trail=value;GetPage=()=>page;SetPage=value=>page=value;
    }
    internal JsonElement Capture(string domain)=>domain switch {
        "planner"=>AgentJson.Of(Planner.Snapshot()),"todos"=>AgentJson.Of(Todos.GetTasks()),"bookmarks"=>AgentJson.Of(History.GetBookmarks()),
        "trail"=>AgentJson.Of(GetTrail()),"page"=>AgentJson.Of(GetPage()),_=>throw new ArgumentException("未知领域。")};
    internal static string DisplayLabel(string domain)=>domain switch
    {
        "planner"=>WikiUi.T("规划板","Planner"),"todos"=>WikiUi.T("待办","Todo"),
        "bookmarks"=>WikiUi.T("收藏","Favorites"),"trail"=>WikiUi.T("探索树","Exploration tree"),
        "page"=>WikiUi.T("页面","Page"),_=>WikiUi.T("会话","Conversation")
    };
    internal static string Label(string domain)=>domain switch {"planner"=>"规划板","todos"=>"待办","bookmarks"=>"收藏","trail"=>"探索树","page"=>"页面",_=>"会话"};
    internal void Apply(string domain,JsonElement data)
    {
        switch(domain){
            case "planner":Planner.Adopt(AgentJson.As<PlannerWorkspace>(data));break;
            case "todos":Todos.Adopt(AgentJson.As<List<TodoTask>>(data));break;
            case "bookmarks":History.AdoptBookmarks(AgentJson.As<string[]>(data));break;
            case "trail":SetTrail(AgentJson.As<AgentTrail>(data));break;
            case "page":SetPage(AgentJson.As<AgentPage>(data));break;
        }
    }
    internal void VerifyTurn(string world,Dictionary<string,JsonElement> before,AgentWorkspace work)
    {
        foreach(var (domain,value) in before)
        {
            if(!work.SameVersion(domain) && AgentJson.Hash(Capture(domain))!=AgentJson.Hash(value))
                throw new InvalidOperationException(Label(domain)+"已有其他改动，本轮未覆盖。");
            if(domain=="planner")Planner.EnsureWritable(world);
            if(domain=="todos")Todos.EnsureWritable(world);
        }
    }

    internal Action PreparePublication(Dictionary<string,JsonElement> data)
    {
        var actions=new List<Action>();
        foreach(var domain in new[]{"planner","todos","bookmarks","page","trail"})
        {
            if(!data.TryGetValue(domain,out var value))continue;
            switch(domain)
            {
                case "planner":var plan=AgentJson.As<PlannerWorkspace>(value);actions.Add(()=>Planner.Adopt(plan));break;
                case "todos":var tasks=AgentJson.As<List<TodoTask>>(value);actions.Add(()=>Todos.Adopt(tasks));break;
                case "bookmarks":var marks=AgentJson.As<string[]>(value);actions.Add(()=>History.AdoptBookmarks(marks));break;
                case "page":var page=AgentJson.As<AgentPage>(value);actions.Add(()=>SetPage(page));break;
                case "trail":var trail=AgentJson.As<AgentTrail>(value);actions.Add(()=>SetTrail(trail));break;
            }
        }
        return ()=>{foreach(var action in actions)action();};
    }

    internal void Transact(string world,Dictionary<string,JsonElement> before,Dictionary<string,JsonElement> after,JsonElement? session,JsonElement? sessionBefore,CancellationToken token=default)
    {
        foreach(var (domain,snapshot) in before)
        {
            if(AgentJson.Hash(Capture(domain))!=AgentJson.Hash(snapshot))throw new InvalidOperationException(Label(domain)+"已有其他改动，本轮未覆盖。");
            if(domain=="planner")Planner.EnsureWritable(world);
            if(domain=="todos")Todos.EnsureWritable(world);
        }
        var files=after.Where(p=>p.Key is "planner" or "todos" or "bookmarks").ToDictionary(p=>p.Key,p=>p.Value);
        if(session is {} doc)files["session"]=doc;
        void Publish(Dictionary<string,JsonElement> values)
        {
            foreach(var domain in new[]{"planner","todos","bookmarks","page","trail"})
                if(values.TryGetValue(domain,out var v))Apply(domain,v);
        }
        Journal.Commit(world,files,()=>{token.ThrowIfCancellationRequested();Publish(after);},()=>Publish(before),
            ()=>{Journal.CheckOriginals(world,before,sessionBefore);token.ThrowIfCancellationRequested();});
    }
    internal void Notify(IEnumerable<string> domains)
    {
        // Persistence is complete. A view failing to refresh must not turn success into a retry.
        foreach(string domain in domains)
        {
            try{
                if(domain=="planner")Planner.NotifyWorldChanged();
                if(domain=="todos")Todos.NotifyWorldChanged();
            }
            catch(Exception ex){warn?.Invoke($"Wiki Agent 已提交{Label(domain)}，界面刷新出错：{ex.GetType().Name}");}
        }
    }
}
