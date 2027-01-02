namespace TerrariaInGameWiki;

// Snapshots refer to a complete saved workspace, including its active board, viewport and annotations.
internal sealed record PlannerCheckpoint(string FileName, DateTime At, bool Manual);

public sealed partial class PlannerService
{
    private DateTime nextArchive;
    private readonly Action<string>? historyWarning;
    internal PlannerBoard? ResumeTarget=>Board.Nodes.Count+Board.Texts.Count+Board.Strokes.Count>0?Board:
        store.Value.Boards.LastOrDefault(b=>b.Nodes.Count+b.Texts.Count+b.Strokes.Count>0);

    private string? ArchiveFolder()
    {
        if(!trackHistory)return null;
        try
        {
            if(store.PreparePath() is {} file)
                return Path.Combine(Path.GetDirectoryName(file)!,"PlannerHistory",Path.GetFileNameWithoutExtension(file));
        }
        catch(InvalidOperationException) { }
        return null;
    }

    internal IReadOnlyList<PlannerCheckpoint> Checkpoints()
    {
        var folder=ArchiveFolder();
        if(folder==null || !Directory.Exists(folder))return [];
        return Directory.EnumerateFiles(folder,"*.json")
            .Where(path=>Path.GetFileNameWithoutExtension(path).Split('-') is ["auto" or "manual",var time,var tag]
                && long.TryParse(time,out _) && Guid.TryParseExact(tag,"N",out _))
            .Select(path=>new PlannerCheckpoint(Path.GetFileName(path),File.GetLastWriteTime(path),
                Path.GetFileName(path).StartsWith("manual-")))
            .OrderByDescending(c=>c.At).ThenByDescending(c=>c.FileName,StringComparer.Ordinal).ToList();
    }

    internal PlannerCheckpoint SaveCheckpoint()=>Archive(true);
    private PlannerCheckpoint Archive(bool manual)
    {
        var folder=ArchiveFolder()??throw new InvalidOperationException("No writable world");
        var file=store.PreparePath()!;
        Directory.CreateDirectory(folder);
        var name=(manual?"manual-":"auto-")+DateTime.UtcNow.Ticks+"-"+Guid.NewGuid().ToString("N")+".json";
        var target=Path.Combine(folder,name);
        // Copy an already atomically published file. No repeated serialization of a large tree on the UI thread.
        using(var temp=new PreparedFile(target,output=>{
            if(File.Exists(file)){using var input=File.OpenRead(file);input.CopyTo(output);}
            else System.Text.Json.JsonSerializer.Serialize(output,ReadVersion,WikiBundles.Json);
        }))temp.Publish();
        var result=new PlannerCheckpoint(name,File.GetLastWriteTime(target),manual);
        foreach(var old in Checkpoints().Where(c=>c.Manual==manual).Skip(manual?4:6))
            File.Delete(Path.Combine(folder,old.FileName));
        return result;
    }

    private void ArchiveIfNeeded(PlannerWorkspace before,PlannerWorkspace after)
    {
        if(!trackHistory || !before.Boards.Any(b=>b.Nodes.Count+b.Strokes.Count+b.Texts.Count>0))return;
        bool destructive=before.Boards.Count>after.Boards.Count ||
            before.Boards.Sum(b=>b.Nodes.Count+b.Strokes.Count+b.Texts.Count)>
            after.Boards.Sum(b=>b.Nodes.Count+b.Strokes.Count+b.Texts.Count);
        if(!destructive && DateTime.UtcNow<nextArchive)return;
        nextArchive=DateTime.UtcNow.AddMinutes(5);
        try{ Archive(false); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            historyWarning?.Invoke("Could not archive planner: "+ex.Message);
        }
    }

    internal bool RestoreCheckpoint(PlannerCheckpoint checkpoint)
    {
        if(ArchiveFolder() is not {} folder || !Checkpoints().Contains(checkpoint))return false;
        PlannerWorkspace previous;
        using(var input=File.OpenRead(Path.Combine(folder,checkpoint.FileName)))
            previous=PlannerWorkspace.Read(input);
        // A failed backup must never discard the current workspace.
        Archive(false);
        Commit(previous,archive:false);
        return true;
    }

    internal int RemoveNodes(IEnumerable<string> ids)
    {
        var keys=ids.ToHashSet(StringComparer.Ordinal);
        var board=Board;
        var removed=board.Nodes.Where(n=>keys.Contains(n.Id)).ToDictionary(n=>n.Id);
        if(removed.Count==0)return 0;
        Save(board with {
            Nodes=board.Nodes.Where(n=>!removed.ContainsKey(n.Id)).ToList(),
            Edges=board.Edges.Where(e=>!removed.ContainsKey(e.FromNodeId) && !removed.ContainsKey(e.ToNodeId)).ToList(),
            Texts=board.Texts.Select(t=>t.BoundNodeId!=null && removed.TryGetValue(t.BoundNodeId,out var n)
                ? t with {BoundNodeId=null,X=n.X+t.X,Y=n.Y+t.Y}:t).ToList()});
        return removed.Count;
    }

    internal void CompleteNodes(IEnumerable<string> ids)
    {
        // Use the existing cascade rules in a memory-only workspace and commit once.
        var working=Fork(todos,ReadVersion);
        foreach(var id in ids.Distinct())working.SetNodeStatusWithCascade(id,PlannerNodeStatus.Done);
        if(working.Revision!=0)Commit(working.ReadVersion);
    }
}
