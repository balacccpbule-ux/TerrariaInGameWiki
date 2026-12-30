using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace TerrariaInGameWiki;

internal enum RecipeStep { Scan,Cards,Layout,Stock,Write,Ready }
internal sealed record RecipeProgress(RecipeStep Step,int Count,int Total);
internal sealed record PreparedRecipe(PlannerWorkspace Workspace,IReadOnlyList<PlannerNode> Added,PreparedFile? File);

// A private memory fork owns the entire build. Only the UI thread can publish
// the prepared file, and only against the exact world/board it started from.
internal sealed class RecipeBuild : IDisposable
{
    private readonly CancellationTokenSource stop=new();
    internal CancellationToken Token=>stop.Token;
    private volatile RecipeProgress progress=new(RecipeStep.Scan,0,0);
    internal RecipeProgress Progress=>progress;
    internal IReadOnlyDictionary<int,int>? Inventory {get;}
    internal int Revision {get;}
    internal bool Located {get;set;}
    internal Task<PreparedRecipe> Work {get;}
    private bool closed;
    internal RecipeBuild(int revision,IReadOnlyDictionary<int,int>? inventory,Func<RecipeBuild,PreparedRecipe> prepare)
    {
        Revision=revision;
        Inventory=inventory;
        Work=Task.Run(()=>prepare(this),Token);
    }
    internal void Report(RecipeStep step,int count,int total=0)
    {
        Token.ThrowIfCancellationRequested();
        progress=new(step,count,total);
    }
    internal PreparedRecipe Take()
    {
        if(closed || !Work.IsCompleted)throw new InvalidOperationException("规划已取消或尚未完成。");
        closed=true;
        stop.Dispose();
        return Work.GetAwaiter().GetResult();
    }
    public void Dispose()
    {
        if(closed)return;
        closed=true;
        stop.Cancel();
        _=Work.ContinueWith(t=>{
            if(t.IsCompletedSuccessfully)t.Result.File?.Dispose();
            else _=t.Exception;
            stop.Dispose();
        },CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }
}

public sealed partial class PlannerService
{
    private static RecipeTree BuildBill(IWikiRepository repository,WikiEntry entry,WikiRecipe selected,int count,RecipeBuild? build)
    {
        if(build==null)return new(repository,entry,selected,count);
        var tree=new RecipeTree(repository,entry,selected,count,build.Token,n=>build.Report(RecipeStep.Scan,n));
        if(build.Inventory!=null)
        {
            build.Report(RecipeStep.Stock,tree.Nodes.Count);
            tree.Prime(repository,build.Inventory);
        }
        return tree;
    }

    internal RecipeBuild BeginRecipeBuild(int itemId,string key,int count=1,string? signature=null,string? anchor=null,
        IReadOnlyDictionary<int,int>? inventory=null,(float X,float Y)? position=null)
    {
        viewportRequest++;
        var source=ReadVersion;
        string? path=store.PreparePath();
        // Board edits replace immutable versions. The worker never observes a
        // changing world, a live inventory or Terraria UI objects.
        var draft=Fork(todos,source);
        return new(Revision,inventory,job=>{
            IReadOnlyList<PlannerNode> added;
            if(anchor==null)
                added=draft.BuildRecipeTree(itemId,key,80,80,int.MaxValue,int.MaxValue,
                    GoalEntities.Count(count),job,signature,position);
            else
            {
                int first=draft.Board.Nodes.Count;
                var result=draft.ToggleNodeRecipeTree(anchor,build:job,preferred:string.IsNullOrEmpty(key)?null:key);
                if(!result.Expanded)throw new InvalidOperationException(result.Message);
                added=draft.Board.Nodes.Skip(first).ToArray();
            }
            job.Report(RecipeStep.Write,added.Count);
            var next=draft.ReadVersion;
            if(ReferenceEquals(next,source))
            {
                job.Located=true;
                job.Report(RecipeStep.Ready,added.Count);
                return new(source,added,null);
            }
            var file=path==null?null:new PreparedFile(path,stream=>{
                JsonSerializer.Serialize(stream,next,WikiBundles.Json);
                job.Token.ThrowIfCancellationRequested();
            });
            try
            {
                job.Report(RecipeStep.Ready,added.Count);
                return new(next,added,file);
            }
            catch{file?.Dispose();throw;}
        });
    }
    // Large boards can be several MB. Coalesce wheel events and save only
    // the latest camera, without invalidating the card and route caches.
    private volatile int viewportRequest;
    internal async Task SaveLargeViewport(float x,float y,float zoom,Action<Action> dispatch,Action<string> error)
    {
        int ticket=++viewportRequest;
        var source=ReadVersion;
        var next=Board with {ViewOffsetX=Finite(x),ViewOffsetY=Finite(y),Zoom=Finite(zoom)};
        if(next==Board || zoom<=0)return;
        var updated=source with {Boards=source.Boards.Select(b=>b.Id==next.Id?next:b).ToList()};
        try
        {
            var path=store.PreparePath();
            if(path==null)return;
            await Task.Delay(220).ConfigureAwait(false);
            if(ticket!=viewportRequest)return;
            var file=new PreparedFile(path,stream=>JsonSerializer.Serialize(stream,updated,WikiBundles.Json));
            try
            {
                dispatch(()=>{
                    using(file)
                    {
                        if(ticket!=viewportRequest || !ReferenceEquals(ReadVersion,source))return;
                        try{store.PublishPrepared(updated,file);}
                        catch(Exception e){error(e.Message);}
                    }
                });
            }
            catch{file.Dispose();throw;}
        }
        catch(Exception e){dispatch(()=>error(e.Message));}
    }

    internal IReadOnlyList<PlannerNode> FinishRecipeBuild(RecipeBuild job)
    {
        var result=job.Take();
        using var file=result.File;
        if(job.Revision!=Revision || result.Workspace.ActiveBoardId!=ActiveBoardId)
            throw new InvalidOperationException("画板已修改或切换，本次合成树未写入。");
        if(!job.Located)Commit(result.Workspace,prepared:file);
        return result.Added;
    }
}
