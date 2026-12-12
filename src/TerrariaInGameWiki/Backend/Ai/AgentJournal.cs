using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TerrariaInGameWiki;

internal static class AgentJson
{
    internal static JsonElement Of<T>(T value)=>JsonSerializer.SerializeToElement(value,WikiBundles.Json);
    internal static T As<T>(JsonElement e)=>e.Deserialize<T>(WikiBundles.Json)??throw new InvalidDataException("事务快照无效。");
    internal static string Hash(JsonElement element)
    {
        using var output=new MemoryStream();
        using(var w=new Utf8JsonWriter(output))Canonical(w,element);
        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }
    private static void Canonical(Utf8JsonWriter w,JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Object)
        {
            w.WriteStartObject();
            foreach(var p in e.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal)){w.WritePropertyName(p.Name);Canonical(w,p.Value);}
            w.WriteEndObject();
        }
        else if(e.ValueKind==JsonValueKind.Array){w.WriteStartArray();foreach(var i in e.EnumerateArray())Canonical(w,i);w.WriteEndArray();}
        else e.WriteTo(w);
    }
}

// A durable decision precedes every multi-file commit. Replay is idempotent; never overwrite
// a file whose bytes differ from both images in the prepared record.
internal sealed class AgentJournal(string directory,string bookmarkPath)
{
    internal sealed record Image(string? Before,string After);
    internal sealed record Record(string World,Dictionary<string,Image> Files,bool Rollback=false);
    private string JournalPath=>Path.Combine(directory,"agent_transaction.json");
    private string Target(string world,string domain)=>domain switch {
        "planner" or "todos"=>Path.Combine(directory,"Saves",WorldStorageKey.For(world)+"_"+domain+".json"),
        "bookmarks"=>bookmarkPath,
        "session"=>Path.Combine(directory,"Worlds",WorldStorageKey.For(world),"ai_sessions.json"),
        _=>throw new InvalidDataException("未知的事务文件类型。")};
    internal static string? Read(string file)
    {
        try{return File.ReadAllText(file);}
        catch(FileNotFoundException){return null;}catch(DirectoryNotFoundException){return null;}
    }
    private static void Put(string file,string? value)
    {
        if(value==null){File.Delete(file);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {stream.Write(Encoding.UTF8.GetBytes(value));stream.Flush(true);}
            File.Move(tmp,file,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    private void Apply(Record r)
    {
        var writes=new List<(string Path,string? Value)>();
        foreach(var (domain,img) in r.Files)
        {
            string path=Target(r.World,domain);var actual=Read(path);
            string? desired=r.Rollback?img.Before:img.After;
            if(actual==desired)continue;
            if(actual!=img.Before && actual!=img.After)throw new InvalidOperationException("事务恢复发现外部修改，已保留原文件。");
            writes.Add((path,desired));
        }
        foreach(var (path,value) in writes)Put(path,value);
    }
    private FileStream Lock()
    {
        Directory.CreateDirectory(directory);
        return new FileStream(Path.Combine(directory,"agent_transaction.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    internal void CheckOriginals(string world,Dictionary<string,JsonElement> before,JsonElement? sessionBefore,Dictionary<string,Image>? images=null)
    {
        foreach(var (domain,expected) in sessionBefore is {} doc?before.Append(new KeyValuePair<string,JsonElement>("session",doc)):before.AsEnumerable())
        {
            if(domain is "page" or "trail")continue;
            string? raw=images==null?Read(Target(world,domain)):images[domain].Before;JsonElement actual;
            if(raw==null)
            {
                bool fresh=domain switch{
                    "planner"=>AgentJson.As<PlannerWorkspace>(expected) is {Boards.Count:1} w && w.Boards[0] is {Nodes.Count:0,Edges.Count:0,Texts.Count:0,Strokes.Count:0},
                    "session"=>expected.GetProperty("sessions").GetArrayLength()==0,
                    _=>expected.GetArrayLength()==0};
                if(fresh)continue;
                throw new InvalidOperationException(AgentEnvironment.Label(domain)+"的存档已移除，本轮未覆盖。");
            }
            if(domain=="planner"){using var input=new MemoryStream(Encoding.UTF8.GetBytes(raw));actual=AgentJson.Of(PlannerWorkspace.Read(input));}
            else if(domain=="bookmarks")actual=AgentJson.Of((JsonSerializer.Deserialize<string[]>(raw)??[]).Order(StringComparer.OrdinalIgnoreCase).ToArray());
            else if(domain=="todos")actual=AgentJson.Of((JsonSerializer.Deserialize<List<TodoTask>>(raw,WikiBundles.Json)??[]).OrderBy(t=>t.SortOrder).ToArray());
            else
            {
                // Older session files omit newer optional fields. Normalize via the same DTO used on load.
                var value=JsonSerializer.Deserialize<AiSessionStore.Document>(raw,WikiBundles.Json)??throw new JsonException();
                actual=AgentJson.Of(value);
            }
            if(AgentJson.Hash(actual)!=AgentJson.Hash(expected))throw new InvalidOperationException(AgentEnvironment.Label(domain)+"的存档已变化，本轮未覆盖。");
        }
    }
    // Serialize and fsync complete images off the game thread. Publication still
    // verifies the exact original files under the journal lock before any replace.
    internal sealed class Prepared:IDisposable
    {
        private readonly AgentJournal owner;
        private readonly Record transaction;
        private readonly List<PreparedFile> files=[];
        private PreparedFile? decision;
        internal Prepared(AgentJournal owner,string world,Dictionary<string,JsonElement> after,Dictionary<string,JsonElement> before,JsonElement? prior)
        {
            this.owner=owner;
            var images=after.ToDictionary(k=>k.Key,k=>new Image(Read(owner.Target(world,k.Key)),k.Value.GetRawText()));
            owner.CheckOriginals(world,before,prior,images);
            transaction=new(world,images);
            try
            {
                foreach(var (domain,img) in images)
                    files.Add(new(owner.Target(world,domain),s=>s.Write(Encoding.UTF8.GetBytes(img.After)),true));
                decision=new(owner.JournalPath,s=>JsonSerializer.Serialize(s,transaction,WikiBundles.Json),true);
            }
            catch{Dispose();throw;}
        }
        internal void Commit(Action publish,Action restore)
        {
            using var held=owner.Lock();
            if(File.Exists(owner.JournalPath))throw new InvalidOperationException("仍有待恢复的 Wiki 事务。");
            foreach(var (key,img) in transaction.Files)
                if(Read(owner.Target(transaction.World,key))!=img.Before)
                    throw new InvalidOperationException(AgentEnvironment.Label(key)+"的存档已变化，本轮未覆盖。");
            decision!.Publish();
            try{foreach(var file in files)file.Publish();publish();File.Delete(owner.JournalPath);}
            catch
            {
                var back=transaction with {Rollback=true};
                Put(owner.JournalPath,JsonSerializer.Serialize(back,WikiBundles.Json));owner.Apply(back);restore();File.Delete(owner.JournalPath);throw;
            }
        }
        public void Dispose(){decision?.Dispose();foreach(var file in files)file.Dispose();}
    }

    internal void Recover()
    {
        if(!File.Exists(JournalPath))return;
        using var held=Lock();var raw=Read(JournalPath);if(raw==null)return;
        var r=JsonSerializer.Deserialize<Record>(raw,WikiBundles.Json)??throw new InvalidDataException("事务记录损坏。");
        Apply(r);File.Delete(JournalPath);
    }
    internal void Commit(string world,Dictionary<string,JsonElement> files,Action publish,Action restore,Action? check=null)
    {
        using var held=Lock();check?.Invoke();
        if(File.Exists(JournalPath))throw new InvalidOperationException("仍有待恢复的 Wiki 事务。");
        var images=files.ToDictionary(k=>k.Key,k=>new Image(Read(Target(world,k.Key)),k.Value.GetRawText()));
        var transaction=new Record(world,images);
        Put(JournalPath,JsonSerializer.Serialize(transaction,WikiBundles.Json));
        try{Apply(transaction);publish();File.Delete(JournalPath);}
        catch
        {
            var back=transaction with {Rollback=true};
            Put(JournalPath,JsonSerializer.Serialize(back,WikiBundles.Json));Apply(back);restore();File.Delete(JournalPath);throw;
        }
    }
}
