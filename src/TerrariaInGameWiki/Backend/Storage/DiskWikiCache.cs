using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

// Temp files are invisible to readers until the final same-volume replace.
internal sealed class PreparedFile:IDisposable
{
    internal string Target {get;}
    private readonly string temp;
    internal PreparedFile(string path,Action<FileStream> write,bool durable=false)
    {
        Target=path;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            write(stream);if(durable)stream.Flush(true);
        }
        catch{Dispose();throw;}
    }
    internal void Publish()=>File.Move(temp,Target,true);
    public void Dispose(){if(File.Exists(temp))File.Delete(temp);}
}

internal static class WikiFiles
{
    public static void WriteJson<T>(string path,T value, JsonSerializerOptions? options=null)
    {
        using var file=new PreparedFile(path,s=>JsonSerializer.Serialize(s,value,options??WikiBundles.Json));
        file.Publish();
    }
}

public sealed class DiskWikiCache(string directory, Func<DateTimeOffset>? clock = null)
{
    private record Cached(DateTimeOffset Expiry, WikiEntry Entry);
    private DateTimeOffset Now => clock?.Invoke() ?? DateTimeOffset.UtcNow;
    // Legacy files had no language information. Leave them intact but never serve one as a locale match.
    internal static string Locale => WikiL10n.IsChinese ? "zh" : WikiUi.Language is "" or "zh" ? "en" : WikiUi.Language;
    private string FileFor(string id,string locale) => Path.Combine(directory,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(locale+"\n"+id)))+".json");
    public void Put(WikiEntry entry,TimeSpan ttl) => Put(entry,ttl,Locale);
    internal void Put(WikiEntry entry,TimeSpan ttl,string locale) => WikiFiles.WriteJson(FileFor(entry.Id,locale), new Cached(Now + ttl,entry));
    public WikiEntry? Get(string id)=>Get(id,Locale);
    internal WikiEntry? Get(string id,string locale)
    {
        try
        {
            string path=FileFor(id,locale);
            if(!File.Exists(path))return null;
            using var file = File.OpenRead(path);
            var data = JsonSerializer.Deserialize<Cached>(file,WikiBundles.Json);
            return data?.Entry is { } entry && data.Expiry > Now && entry.Id == id ? entry : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    public IEnumerable<WikiEntry> AllEntries()
    {
        if (!Directory.Exists(directory)) yield break;
        string locale=Locale;
        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            WikiEntry? entry = null;
            try
            {
                using var file = File.OpenRead(path);
                var data = JsonSerializer.Deserialize<Cached>(file, WikiBundles.Json);
                if (data?.Entry is { } e && data.Expiry > Now && path==FileFor(e.Id,locale)) entry = e;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
            if (entry != null) yield return entry;
        }
    }
}

public sealed class OfflineOnlyProvider : IOnlineWikiProvider
{
    public Task<WikiEntry?> FetchAsync(WikiLinkTarget target, CancellationToken cancellationToken = default) =>
        Task.FromResult<WikiEntry?>(null);
}
