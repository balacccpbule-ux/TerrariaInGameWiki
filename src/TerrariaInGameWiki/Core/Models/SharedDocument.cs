using System.IO.Compression;
using System.Text.Json;

namespace TerrariaInGameWiki;

// The base hash identifies the content the sender edited. Camera and list ordering belong to the recipient.
internal static class SharedDocument
{
    internal const int WireLimit=60*1024,JsonLimit=1024*1024;
    internal static string Hash(PlannerBoard b)=>AgentJson.Hash(AgentJson.Of(b with {ViewOffsetX=0,ViewOffsetY=0,Zoom=1}));
    internal static string Hash(TodoTask t)=>AgentJson.Hash(AgentJson.Of(t with {SortOrder=0}));
    internal static string CopyId(string hash)=>"share-"+hash.ToLowerInvariant();

    internal static byte[] Pack<T>(T value)
    {
        var plain=JsonSerializer.SerializeToUtf8Bytes(value,WikiBundles.Json);
        if(plain.Length>JsonLimit)throw new InvalidDataException("共享文档超出大小限制。");
        using var output=new MemoryStream();
        using(var gzip=new GZipStream(output,CompressionLevel.Fastest,true))gzip.Write(plain);
        if(output.Length>WireLimit)throw new InvalidDataException("压缩后的共享文档过大。");
        return output.ToArray();
    }
    internal static T Read<T>(byte[] bytes,int jsonLimit=JsonLimit) where T:class
    {
        if(jsonLimit is <=0 or >JsonLimit)throw new ArgumentOutOfRangeException(nameof(jsonLimit));
        if(bytes.Length is 0 or >WireLimit)throw new InvalidDataException("共享包长度无效。");
        using var gzip=new GZipStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
        using var bounded=new MemoryStream();
        byte[] buffer=new byte[8192];
        int count;
        while((count=gzip.Read(buffer,0,Math.Min(buffer.Length,jsonLimit+1-(int)bounded.Length)))>0)
        {
            if(bounded.Length+count>jsonLimit)throw new InvalidDataException("共享文档超出大小限制。");
            bounded.Write(buffer,0,count);
        }
        bounded.Position=0;
        var value=JsonSerializer.Deserialize<T>(bounded,WikiBundles.Json)??throw new InvalidDataException("空的共享文档。");
        switch(value)
        {
            case PlannerBoard b: Validate(b);break;
            case TodoTask t: Validate(t);break;
            default:throw new InvalidDataException("未知的共享文档类型。");
        }
        return value;
    }
    private static bool Id(string? id)=>!string.IsNullOrWhiteSpace(id) && id.Length<=200;
    private static bool Text(string? s,int max)=>s!=null && s.Length<=max;
    private static bool Coords(float x,float y)=>float.IsFinite(x) && float.IsFinite(y);
    private static bool Unique(IEnumerable<string> ids)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        return ids.All(id=>Id(id) && seen.Add(id));
    }
    private static void Validate(PlannerBoard b)
    {
        if(!Id(b.Id) || !Text(b.Name,2048) || !Coords(b.ViewOffsetX,b.ViewOffsetY) || !float.IsFinite(b.Zoom) || b.Zoom<=0 ||
            b.Nodes is not {Count:<=8192} || b.Edges is not {Count:<=16384} || b.Texts is not {Count:<=4096} || b.Strokes is not {Count:<=4096} ||
            b.Nodes.Any(n=>n==null || !Text(n.Title,2048) || !Text(n.Note,32768) || !Coords(n.X,n.Y) || !Coords(n.NoteOffsetX,n.NoteOffsetY) || n.Count<1 || !Enum.IsDefined(n.Status)) ||
            !Unique(b.Nodes.Select(n=>n.Id)))throw new InvalidDataException("共享画板的节点或视图无效。");
        var nodes=b.Nodes.Select(n=>n.Id).ToHashSet(StringComparer.Ordinal);
        if(b.Edges.Any(e=>e==null || !nodes.Contains(e.FromNodeId) || !nodes.Contains(e.ToNodeId) || !Enum.IsDefined(e.Style)) ||
            !Unique(b.Edges.Select(e=>e.Id)) || b.Texts.Any(t=>t==null || !Text(t.Text,32768) || !Text(t.ColorHex,32) ||
                !Coords(t.X,t.Y) || !float.IsFinite(t.Scale) || t.BoundNodeId!=null && !nodes.Contains(t.BoundNodeId)) ||
            !Unique(b.Texts.Select(t=>t.Id)) || b.Strokes.Any(s=>s==null || !Enum.IsDefined(s.Style) || !Text(s.ColorHex,32) || !float.IsFinite(s.Thickness) ||
                s.Points is not {Count:<=32768} || s.Points.Any(p=>p==null || !Coords(p.X,p.Y))) || !Unique(b.Strokes.Select(s=>s.Id)))
            throw new InvalidDataException("共享画板的连线或标注无效。");
    }
    private static void Validate(TodoTask t)
    {
        static bool ValidGoal(TodoGoal g)=>Id(g.Id) && Text(g.Title,2048) && g.RequiredCount>0 && Enum.IsDefined(g.Kind);
        if(!ValidGoal(t) || !Text(t.Note,32768) || t.SubTasks is not {Count:<=8192} || t.CompletionUndo==null ||
            t.CompletionUndo.Any(f=>f.Value==null || f.Value.Any(k=>k.Value==null)) ||
            t.SubTasks.Any(s=>s==null || !ValidGoal(s) || !Text(s.Note,32768)) || !Unique(t.SubTasks.Select(s=>s.Id).Prepend(t.Id)))
            throw new InvalidDataException("共享待办的内容无效。");
        var earlier=new HashSet<string>();
        foreach(var child in t.SubTasks)
        {
            if(child.ParentSubTaskId!=null && !earlier.Contains(child.ParentSubTaskId))throw new InvalidDataException("共享待办的层级无效。");
            earlier.Add(child.Id);
        }
    }

    internal static bool SameTeam(int sender,int receiver)=>sender>0 && sender==receiver;
}
