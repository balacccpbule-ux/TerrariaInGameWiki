using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TerrariaInGameWiki;

internal static class WorldStorageKey
{
    internal static string For(string key)=>Guid.TryParse(key,out var id)?id.ToString("N"):
        "name-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim().Normalize())))[..24];
}

// World-bound snapshots are replaced only after the atomic write succeeds.
// Call from the client game thread. A bad save must not be overwritten by an empty document.
internal sealed class WorldDocument<T>(string directory,string suffix,Func<T> empty,Action<string>? warn,Func<Stream,T>? read=null) where T:class
{
    private string? path;
    private bool writable;
    public T Value { get; private set; } = empty();

    private bool memory;
    internal void UseMemory(T state){memory=true;Value=state;}
    internal void Adopt(T state)=>Value=state;
    internal string? PreparePath()=>memory?null:writable && path!=null?path:
        throw new InvalidOperationException("当前世界的存档不可写。");
    internal void PublishPrepared(T next,PreparedFile file)
    {
        if(PreparePath()!=file.Target)throw new InvalidOperationException("世界已切换。");
        file.Publish();
        Value=next;
    }
    internal void EnsureWritable(string world)
    {
        if(!writable || path!=Path.Combine(directory,"Saves",WorldStorageKey.For(world)+"_"+suffix+".json"))
            throw new InvalidOperationException("当前世界数据不可写。");
    }
    public void SelectWorld(string? key)
    {
        string? next=null;
        if(!string.IsNullOrWhiteSpace(key))
        {
            string safe=WorldStorageKey.For(key);
            next=Path.Combine(directory,"Saves",safe+"_"+suffix+".json");
        }
        path=next;
        Value=empty();
        writable=next is not null;
        if(next is null) return;
        try
        {
            using var input=File.OpenRead(next);
            Value=read is null ? JsonSerializer.Deserialize<T>(input,WikiBundles.Json) ?? throw new JsonException("Empty document") : read(input);
        }
        catch(FileNotFoundException) { }
        catch(DirectoryNotFoundException) { }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException)
        {
            writable=false;
            warn?.Invoke($"Cannot read {next}; writes are disabled for this document: {ex.Message}");
        }
    }
    public void Commit(T next)
    {
        if(memory){Value=next;return;}
        if(path is null || !writable) throw new InvalidOperationException("当前世界的存档不可写。");
        WikiFiles.WriteJson(path,next);
        Value=next;
    }
}

internal static class GoalEntities
{
    internal static WikiEntry Item(IWikiRepository repo,int id) =>
        id>0 && repo.ResolveLink(new(ItemId:id)) is {} doc ? doc : throw new ArgumentOutOfRangeException(nameof(id));
    internal static WikiEntry Npc(IWikiRepository repo,int id) =>
        id>0 && repo.ResolveLink(new(NpcId:id)) is {} doc ? doc : throw new ArgumentOutOfRangeException(nameof(id));
    internal static WikiLinkTarget Link(WikiEntry doc)=>new(EntryId:doc.Id,ModFullName:doc.PrimaryIcon?.ModFullName);
    internal static string Title(string value)=>!string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("请输入标题。");
    internal static int Count(int count)=>count>0 ? count : throw new ArgumentOutOfRangeException(nameof(count));

    internal static IEnumerable<(int ItemId,int Count)> Materials(WikiEntry product,int count,bool automaticBranch=false)
    {
        var recipe=RecipeRoute.Default(product.RuntimeData?.Item,automaticBranch);
        if(recipe is null || recipe.Stack<=0) yield break;
        long crafts=((long)count+recipe.Stack-1)/recipe.Stack;
        foreach(var group in recipe.Ingredients.Where(x=>x.ItemId>0 && x.Stack>0).GroupBy(x=>x.ItemId))
        {
            var perCraft=Math.Min(int.MaxValue,group.Sum(x=>(long)x.Stack));
            yield return (group.Key,(int)Math.Min(int.MaxValue,perCraft*crafts));
        }
    }
}
