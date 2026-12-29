using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki.UI;

// Views are transient. One world-bound controller owns the request and pumps completions on the game thread.
internal static class AdventureChat
{
    private sealed class StageSink(Action<AiActivityStage> publish):IProgress<AiActivityStage>
    { public void Report(AiActivityStage stage)=>publish(stage); }
    private static readonly ConcurrentQueue<Action> pending=new();
    private static CancellationTokenSource? cancellation,connectionTest;
    private static long generation;
    private static string? inFlight;
    internal static AiQuestionOptions? PendingOptions {get;private set;}
    private static bool regenerating;
    private static readonly Stopwatch clock=new();
    internal static WikiFacade? Facade {get;private set;}
    internal static AiPlannerSettings Settings {get;private set;}=new();
    internal static AiConversationSession? Session {get;private set;}
    internal static AiContextSnapshot? Snapshot {get;private set;}
    internal static int Revision {get;private set;}
    internal static string Notice {get;private set;}="";
    internal static AiChatMode Mode {get;private set;}
    internal static AiActivityStage Stage {get;private set;}
    internal static bool Working=>cancellation!=null;
    internal static string? PendingQuestion=>inFlight;
    internal static DateTimeOffset ShowUntil {get;private set;}
    internal static void MarkReplySeen()=>ShowUntil=default;
    private static long lastTool;
    private static string toolLabel=WikiUi.T("正在查询百科…","Checking wiki…");
    internal static string Status=>Stage switch {
        AiActivityStage.CapturingContext=>WikiUi.T("分析存档态势…","Reading world progress…"),AiActivityStage.CompactingMemory=>WikiUi.T("整理冒险记忆…","Organizing memories…"),
        AiActivityStage.UsingTool=>toolLabel,
        AiActivityStage.Parsing=>WikiUi.T("解析规划…","Reading plan…"),AiActivityStage.Thinking when lastTool!=0 && Stopwatch.GetElapsedTime(lastTool).TotalSeconds<0.7=>toolLabel,
        AiActivityStage.Thinking=>WikiUi.T($"思考规划中（{clock.Elapsed.TotalSeconds:F1}s）",$"Thinking ({clock.Elapsed.TotalSeconds:F1}s)"),
        _=>Working?WikiUi.T("准备请求…","Preparing request…"):Notice};
    internal static void Bind(WikiFacade facade)
    {
        if(Facade!=null)Facade.AiPlanner.ToolProgress-=OnTool;
        Facade=facade;facade.AiPlanner.ToolProgress+=OnTool;
        try{Settings=facade.AiPlanner.LoadSettings();Refresh();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {Notice=WikiUi.T("AI 配置或会话无法读取。","Cannot read settings or chat history.");Revision++;}
    }
    private static void OnTool(AiActivityProgress p){if(Working){Stage=p.Stage;toolLabel=p.DetailLabel;lastTool=Stopwatch.GetTimestamp();}}
    internal static void AgentAction(string id,bool? confirm)
    {
        if(Facade==null)return;
        var result=confirm is bool execute?Facade.AiPlanner.ResolveAgentConfirmation(id,execute):Facade.AiPlanner.UndoAgentAction(id);
        Refresh();Notify(result.Message);
    }
    internal static void Clear()
    {
        CancelTest();PortableChat.ResetAll();
        Cancel();Session=null;Snapshot=null;Notice="";ShowUntil=default;Revision++;
    }
    internal static void Refresh()
    {
        if(Facade is null)return;
        Session=Facade.ChatService.ViewSession();Snapshot=Facade.AiPlanner.CaptureContext();Revision++;
    }
    internal static void Notify(string text){Notice=text;Revision++;}
    internal static void Save(AiPlannerSettings settings,bool clear=false)
    {
        if(Facade is null)return;
        var previous=Settings;
        Facade.AiPlanner.SaveSettings(settings,clear);
        Settings=Facade.AiPlanner.LoadSettings();Revision++;
        SettingsChanged(previous);
    }
    private static void SettingsChanged(AiPlannerSettings previous)
    {
        CancelTest();
        if(!Settings.AiEnabled || previous.StoryPlayMode!=Settings.StoryPlayMode){PortableChat.ResetAll();Cancel();ShowUntil=default;return;}
        if(!Working || Settings.ActivePersonaId==previous.ActivePersonaId)return;
        if(inFlight!=null || regenerating)Send(inFlight??"",Mode,regenerating,options:PendingOptions);
        else Cancel();
    }
    internal static void ReloadSettings()
    {
        if(Facade==null)return;
        var previous=Settings;Settings=Facade.AiPlanner.LoadSettings();Revision++;SettingsChanged(previous);
    }
    internal static void ChangeSession(Action<IAiPlannerService> change)
    {
        if(Facade is null)return; Cancel();change(Facade.AiPlanner);Notice="";Refresh();
    }
    internal static void Cancel()
    {
        generation++;var old=cancellation;cancellation=null;old?.Cancel();
        inFlight=null;PendingOptions=null;regenerating=false;Stage=AiActivityStage.Idle;clock.Reset();lastTool=0;
    }
    internal static void Post(Action action)=>pending.Enqueue(action);
    internal static void Pump(){while(pending.TryDequeue(out var apply))apply();}
    internal static bool Send(string text,AiChatMode mode,bool regenerate=false,bool compact=false,string? displayText=null,AiQuestionOptions? options=null,Action? onFailure=null)
    {
        if(mode!=AiChatMode.FullK)return !compact && !regenerate && PortableChat.For(mode).Send(text,displayText,options,onFailure);
        if(AiVisitPlayer.Current is {} visits && (!visits.CanUse || visits.Inviting))return false;
        if(Facade is null || !Settings.AiEnabled || (!compact && !regenerate && string.IsNullOrWhiteSpace(text)))return false;
        if(regenerate && inFlight is {} question){text=question;options=PendingOptions;regenerate=false;}
        CancelTest();Cancel();long seq=generation; PendingOptions=options;Mode=mode;inFlight=compact||regenerate?null:text;regenerating=regenerate;
        var cts=new CancellationTokenSource();cancellation=cts;ShowUntil=default;Notice="";clock.Restart();Revision++;
        var progress=new StageSink(s=>pending.Enqueue(()=>{if(seq==generation && Working && s!=AiActivityStage.Idle)Stage=s;}));
        _=Execute(Facade.ChatService);
        return true;
        async Task Execute(AiPlannerService ai)
        {
            string result;
            bool accepted=false;
            try
            {
                if(compact)
                    result=await ai.CompactActiveSessionAsync(Settings,progress,cts.Token).ConfigureAwait(false)?WikiUi.T("记忆已整理","Memory updated"):WikiUi.T("暂无可整理的早期对话，或本轮未能压缩。","No older messages to summarize or summary unavailable.");
                else
                {
                    var turn=await (regenerate?ai.RegenerateAsync(Settings,mode,progress,cts.Token):
                        ai.AskWithOptions(Settings,text,mode,options,progress,cts.Token)).ConfigureAwait(false);
                    accepted=turn.Success;
                    result=turn.Success?WikiUi.T("AI 已回复","AI replied"):turn.ErrorMessage??WikiUi.T("请求未完成。","Request incomplete.");
                }
            }
            catch(OperationCanceledException){result=WikiUi.T("请求已中断。","Request interrupted.");}
            catch(Exception){result=WikiUi.T("本轮请求未完成，请检查本地配置或会话。","Request failed. Check your settings and chat.");}
            pending.Enqueue(()=>{
                if(seq==generation){cancellation=null;inFlight=null;PendingOptions=null;regenerating=false;Stage=AiActivityStage.Idle;
                    clock.Stop();Notice=result;ShowUntil=DateTimeOffset.UtcNow.AddSeconds(5);Refresh();
                    if(!accepted && !compact && !regenerate)onFailure?.Invoke();
                }
                cts.Dispose();
            });
        }
    }
    internal static event Action<AiChatMode,string,string[]>? ViewBoard;
    internal static void Locate(AiChatMode source,string id,string[] nodes)=>ViewBoard?.Invoke(source,id,nodes);

    internal static void Apply(AiPlanProposal plan,bool board,bool todos)
    {
        if(Facade is null)return;
        var r=Facade.AiPlanner.ApplyProposal(plan,board,todos);
        Notify(r.ErrorMessage??WikiUi.Format("已添加 {0} 个规划节点、{1} 条待办。","Added to planner · Nodes {0} · Tasks {1}",r.CreatedNodeCount,r.CreatedTodoCount));Refresh();
    }
    private static void CancelTest()
    {
        var test=connectionTest;
        if(test==null)return;
        connectionTest=null;
        test.Cancel();
        test.Dispose();
        Notice="";
    }
    internal static void Test(AiPlannerSettings settings,Action<bool>? finished=null)
    {
        if(Facade is null)return;
        CancelTest();
        var probe=new CancellationTokenSource();
        connectionTest=probe;
        var ai=Facade.AiPlanner; Notify(WikiUi.T("正在测试连接…","Testing connection…"));
        _=Run();
        async Task Run()
        {
            string text;bool ok=false;
            try{var r=await ai.TestConnectionAsync(settings,probe.Token).ConfigureAwait(false);ok=r.Success;text=r.Message+" ("+r.ElapsedMilliseconds+" ms)";}
            catch(Exception){text=WikiUi.T("连接测试失败。","Connection failed.");}
            pending.Enqueue(()=>{
                if(connectionTest!=probe)return;
                connectionTest=null;probe.Dispose();Notify(text);finished?.Invoke(ok);
            });
        }
    }
}
