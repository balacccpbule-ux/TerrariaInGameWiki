using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

/// <summary>Only build-time UI constants are allowed into the independent UI translation request.</summary>
internal sealed class UiTranslation(string directory,string code)
{
    private static readonly JsonSerializerOptions Json = new(){Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    private string PathFor(string file)=>Path.Combine(directory,file);
    internal static string Preference(string directory)
    {
        try
        {
            var path=Path.Combine(directory,"language.txt");
            if(File.Exists(path))
            {
                string value=File.ReadAllText(path).Trim();
                if(WikiUi.Known(value))return value;
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        return "auto";
    }
    internal static void Write(string file,string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(temp,text); File.Move(temp,file,true); }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }

    private string FileName=>PathFor($"ui-v1-{code}.json");
    internal string[] Sources {get;}=SelectSources(code);
    private static string[] SelectSources(string code)
    {
        if(!WikiUi.Known(code)||code=="zh")return [];
        if(code=="en")return UiSources.Hints;
        bool builtIn=WikiUi.Native.Any(x=>x.Code==code);
        return UiSources.All.Where(key=>!builtIn || !WikiUi.Labels.ContainsKey(key)).Concat(UiSources.Hints).ToArray();
    }

    internal Dictionary<string,string> Load()
    {
        var valid=new Dictionary<string,string>(StringComparer.Ordinal);
        if(Sources.Length==0)return valid;
        try
        {
            if(File.Exists(FileName) && new FileInfo(FileName).Length<2_000_000 &&
                JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(FileName)) is {} entries)
                foreach(var key in Sources)
                    if(entries.TryGetValue(key,out var label) && Safe(key,label))valid[key]=label;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
        return valid;
    }

    private static bool Safe(string key,string? label) =>
        !string.IsNullOrWhiteSpace(label) && label.Length<=Math.Min(500,Math.Max(18,key.Length*2+8)) &&
        !label.Any(c=>char.IsControl(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format ||
            c is '[' or ']' or '{' or '}' or '<' or '>' or '\uFFFD') &&
        !label.Contains("://",StringComparison.Ordinal) &&
        string.Concat(key.Where(char.IsDigit))==string.Concat(label.Where(char.IsDigit));

    // Bad, missing or duplicate IDs stay untranslated. Keys are derived locally, never from the provider.
    internal static Dictionary<string,string> Decode(string[] batch,string? response)
    {
        var result=new Dictionary<string,string>();
        if(string.IsNullOrWhiteSpace(response) || response.Length>64000)return result;
        string data=response.Trim();
        int nl=data.IndexOf('\n');
        if(data.StartsWith("```",StringComparison.Ordinal) && data.EndsWith("```",StringComparison.Ordinal) &&
            nl>0 && nl<data.Length-4)data=data[(nl+1)..^3].Trim();
        try
        {
            using var doc=JsonDocument.Parse(data);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)return result;
            HashSet<int> seen=[];
            foreach(var p in doc.RootElement.EnumerateObject())
            {
                if(!int.TryParse(p.Name,out int n) || n<0 || n>=batch.Length)continue;
                string key=batch[n];
                if(!seen.Add(n)){result.Remove(key);continue;}
                if(p.Value.ValueKind==JsonValueKind.String && p.Value.GetString()?.Trim() is {} label && Safe(key,label))
                    result[key]=key[..(key.Length-key.TrimStart().Length)]+label+key[key.TrimEnd().Length..];
            }
        }
        catch(JsonException){result.Clear();}
        return result;
    }

    internal async Task<int> FillAsync(Func<string,string,CancellationToken,Task<string?>> send,
        Action<int> progress,CancellationToken cancel)
    {
        var saved=Load();
        var pending=Sources.Where(x=>!saved.ContainsKey(x)).ToArray();
        if(pending.Length==0)return saved.Count;
        string lang=WikiUi.Native.Concat(WikiUi.Additional).First(x=>x.Code==code).Name;
        string prompt=$"Translate Terraria mod interface labels and equipment hints from English or Simplified Chinese to {lang} ({code}). "+
            "Return a JSON object with the same numeric keys and only translated string values. Use compact game terminology. "+
            "Keep digits, shortcuts, icons and punctuation. No markup, explanations or line breaks.";
        foreach(string[] batch in pending.Chunk(24))
        {
            cancel.ThrowIfCancellationRequested();
            string input=JsonSerializer.Serialize(batch.Select((s,i)=>(s,i)).ToDictionary(x=>x.i,x=>x.s),Json);
            var added=Decode(batch,await send(prompt,input,cancel).ConfigureAwait(false));
            cancel.ThrowIfCancellationRequested();
            if(added.Count==0)break;
            foreach(var pair in added)saved[pair.Key]=pair.Value;
            Write(FileName,JsonSerializer.Serialize(saved,Json));
            progress(saved.Count);
        }
        return saved.Count;
    }
}
