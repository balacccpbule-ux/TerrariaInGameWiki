using System.Text.Json;
using System.Threading;

namespace TerrariaInGameWiki;

internal sealed class AiSessionStore(string directory,Func<string?> currentWorld,bool memoryOnly=false)
{
    internal bool MemoryOnly=>memoryOnly;
    internal sealed record Document(string? ActiveId,IReadOnlyList<AiConversationSession> Sessions);
    internal sealed record Turn(string World,string? OriginalActive,AiConversationSession Session,long Sequence,CancellationTokenSource Source);
    private readonly object gate=new();
    private Document document=new(null,[]);
    private string? loadedWorld;
    private long sequence;
    private CancellationTokenSource? running;

    private void Interrupt()
    {
        sequence++;
        if(running is {} old) {running=null; _=old.CancelAsync();}
    }
    internal void WorldChanged()
    {
        lock(gate){Interrupt();loadedWorld=null;document=new(null,[]);}
    }
    private string PathFor(string key)=>Path.Combine(directory,"Worlds",WorldStorageKey.For(key),"ai_sessions.json");
    private string? Load()
    {
        string? world=currentWorld();
        if(world==loadedWorld) return world;
        Interrupt();
        Document next=new(null,[]);
        if(!memoryOnly && !string.IsNullOrWhiteSpace(world))
        {
            try
            {
                using var file=File.OpenRead(PathFor(world));
                next=JsonSerializer.Deserialize<Document>(file,WikiBundles.Json)??throw new InvalidDataException("会话存档为空。");
                if(next.Sessions is null || next.Sessions.Any(s=>s is null || s.Messages is null) ||
                    next.Sessions.Count>0 && !next.Sessions.Any(s=>s.Id==next.ActiveId)) throw new InvalidDataException("会话存档无效。");
            }
            catch(FileNotFoundException) { }
            catch(DirectoryNotFoundException) { }
        }
        document=next; loadedWorld=world;
        return world;
    }
    private void Save(Document next,Action<JsonElement,JsonElement>? commit=null)
    {
        if(string.IsNullOrWhiteSpace(loadedWorld)) throw new InvalidOperationException("请先进入世界。");
        if(commit!=null)commit(AgentJson.Of(next),AgentJson.Of(document));
        else if(!memoryOnly)WikiFiles.WriteJson(PathFor(loadedWorld),next);
        document=next;
    }
    private AiConversationSession? Active=>document.Sessions.FirstOrDefault(s=>s.Id==document.ActiveId);
    private static AiConversationSession Copy(AiConversationSession session)=>
        JsonSerializer.SerializeToElement(session,WikiBundles.Json).Deserialize<AiConversationSession>(WikiBundles.Json)!;
    internal IReadOnlyList<AiConversationSession> List()
    {
        lock(gate){Load();return document.Sessions.Select(Copy).ToArray();}
    }
    // Internal views only read these copy-on-write records. Public service calls still return detached copies.
    internal AiConversationSession? CurrentForView(){lock(gate){Load();return Active;}}
    internal (string Id,string Title)[] Headers()
    {lock(gate){Load();return document.Sessions.Select(s=>(s.Id,s.Title)).ToArray();}}
    internal string[] SessionIds(){lock(gate){Load();return document.Sessions.Select(s=>s.Id).ToArray();}}

    internal AiConversationSession? Current()
    {
        lock(gate){Load();return Active is {} session?Copy(session):null;}
    }
    internal AiConversationSession Create(string? title)
    {
        lock(gate)
        {
            Load();
            var s=new AiConversationSession {Title=string.IsNullOrWhiteSpace(title)?WikiL10n.T("新冒险","New adventure"):title.Trim()};
            Save(new(s.Id,[..document.Sessions,s])); Interrupt();return Copy(s);
        }
    }
    internal bool Switch(string id)
    {
        lock(gate)
        {
            Load();if(document.ActiveId==id || !document.Sessions.Any(s=>s.Id==id))return false;
            Save(document with {ActiveId=id}); Interrupt(); return true;
        }
    }
    private void Replace(AiConversationSession session,Action<JsonElement,JsonElement>? commit=null)=>Save(document with {
        Sessions=document.Sessions.Select(s=>s.Id==session.Id?session:s).ToArray()},commit);
    internal bool Rename(string id,string title)
    {
        lock(gate)
        {
            Load();var s=document.Sessions.FirstOrDefault(s=>s.Id==id);
            if(s is null || string.IsNullOrWhiteSpace(title) || s.Title==title.Trim())return false;
            Replace(s with {Title=title.Trim(),UpdatedAt=DateTimeOffset.UtcNow});return true;
        }
    }
    internal bool Delete(string id)
    {
        lock(gate)
        {
            Load();var remaining=document.Sessions.Where(s=>s.Id!=id).ToArray();
            if(remaining.Length==document.Sessions.Count)return false;
            bool active=document.ActiveId==id;
            Save(new(active?remaining.LastOrDefault()?.Id:document.ActiveId,remaining));
            if(active) Interrupt();return true;
        }
    }
    internal Turn? Begin(string world,CancellationToken cancellation)
    {
        lock(gate)
        {
            if(string.IsNullOrWhiteSpace(world) || Load()!=world || cancellation.IsCancellationRequested)return null;
            Interrupt();
            if(memoryOnly)document=new(null,[]);
            running=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            return new(world,document.ActiveId,Active??new(),sequence,running);
        }
    }
    internal sealed record Draft(Document Prior,Document Next,string Path);

    internal Draft? PrepareFinish(Turn turn,string summary,int compacted,IReadOnlyList<AiStoredMessage> append,bool regenerate,PlannerBoard? adopted)
    {
        Document prior;AiConversationSession? active;
        lock(gate)
        {
            if(!Matches(turn))return null;
            prior=document;active=Active;
        }
        var s=active??turn.Session;
        var history=s.Messages.AsEnumerable();
        if(regenerate && s.Messages.Count>=2)
        {
            var applied=s.Messages[^1].ApplyResult;
            var receipt=s.Messages[^1].Agent;
            if(receipt?.Undo==null && !(receipt?.Confirmations.Count>0) && applied?.BoardStatus!=AiApplyStatus.Applied && applied?.TodoStatus!=AiApplyStatus.Applied)
                history=history.SkipLast(2);
        }
        if(adopted!=null)history=history.Select(m=>m.Proposal?.ProposalId!=adopted.Id?m:m with {
            ApplyResult=new(adopted.Id,adopted.Name,adopted.Nodes.Count,m.ApplyResult?.CreatedTodoCount??0){
                BoardStatus=AiApplyStatus.Applied,TodoStatus=m.ApplyResult?.TodoStatus??AiApplyStatus.NotRequested}});
        var next=s with {MemorySummary=summary,CompactedMessageCount=compacted,UpdatedAt=DateTimeOffset.UtcNow,
            Messages=[..history,..(append.Count==0?append:JsonSerializer.SerializeToElement(append,WikiBundles.Json).Deserialize<AiStoredMessage[]>(WikiBundles.Json)!)]};
        var updated=active==null?new Document(next.Id,[..prior.Sessions,next]):prior with {
            Sessions=prior.Sessions.Select(x=>x.Id==next.Id?next:x).ToArray()};
        return new(prior,updated,PathFor(turn.World));
    }

    private bool Matches(Turn turn)=>loadedWorld==turn.World && currentWorld()==turn.World && turn.Sequence==sequence &&
        turn.OriginalActive==document.ActiveId && !turn.Source.IsCancellationRequested;

    internal bool Superseded(Turn turn,Draft draft){lock(gate)return Matches(turn) && !ReferenceEquals(document,draft.Prior);}

    // null means a rename or receipt update landed while the draft was being prepared.
    internal bool? Publish(Turn turn,Draft draft,Action persist)
    {
        lock(gate)
        {
            if(!Matches(turn))return false;
            if(!ReferenceEquals(document,draft.Prior))return null;
            persist();document=draft.Next;return true;
        }
    }

    internal void EditReceipt(string world,string id,Func<AiAgentReceipt,AiAgentReceipt> edit,Action<JsonElement,JsonElement> commit)
    {
        lock(gate)
        {
            if(Load()!=world || Active is not {} s)throw new InvalidOperationException("原世界或会话已切换。");
            var messages=s.Messages.ToArray();
            for(int i=0;i<messages.Length;i++)
            {
                var receipt=messages[i].Agent;
                if(receipt==null || receipt.Undo?.Id!=id && !receipt.Confirmations.Any(c=>c.Id==id || c.Undo?.Id==id))continue;
                var updated=edit(receipt);if(updated==receipt)return;
                messages[i]=messages[i] with {Agent=updated};Replace(s with {Messages=messages,UpdatedAt=DateTimeOffset.UtcNow},commit);return;
            }
            throw new InvalidOperationException("当前会话没有这项操作。");
        }
    }
    internal bool IsCurrent(Turn turn)
    {
        lock(gate)return turn.Sequence==sequence && currentWorld()==turn.World;
    }
    internal void End(Turn turn)
    {
        lock(gate){if(running==turn.Source)running=null;turn.Source.Dispose();}
    }
    internal void RecordApply(AiPlanProposal plan,AiApplyPlanResult result)
    {
        lock(gate)
        {
            if(Load()!=plan.WorldKey)return;
            foreach(var session in document.Sessions)
            {
                int index=session.Messages.ToList().FindIndex(m=>m.Proposal?.ProposalId==plan.ProposalId);
                if(index<0)continue;
                var messages=session.Messages.ToArray();
                var previous=messages[index].ApplyResult;
                var merged=result with {
                    CreatedBoardId=result.CreatedBoardId??previous?.CreatedBoardId,
                    CreatedBoardName=result.CreatedBoardName??previous?.CreatedBoardName,
                    BoardStatus=result.BoardStatus==AiApplyStatus.NotRequested?previous?.BoardStatus??result.BoardStatus:result.BoardStatus,
                    TodoStatus=result.TodoStatus==AiApplyStatus.NotRequested?previous?.TodoStatus??result.TodoStatus:result.TodoStatus,
                    CreatedNodeCount=result.BoardStatus==AiApplyStatus.NotRequested?previous?.CreatedNodeCount??0:result.CreatedNodeCount,
                    CreatedTodoCount=result.TodoStatus==AiApplyStatus.NotRequested?previous?.CreatedTodoCount??0:result.CreatedTodoCount};
                messages[index]=messages[index] with {ApplyResult=merged};
                Replace(session with {UpdatedAt=DateTimeOffset.UtcNow,Messages=messages});return;
            }
        }
    }
}
