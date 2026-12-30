using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki.UI;

// Each portable surface owns its pending request and most recent answer.
internal sealed class PortableChat(AiChatMode mode)
{
    private static readonly PortableChat minimal=new(AiChatMode.MinimalL),popup=new(AiChatMode.PlannerPopup);
    private static readonly Dictionary<string,PortableChat> quick=[];
    private static PortableChat CurrentTab()
    {
        var key=AdventureChat.Session?.Id??"";
        if(!quick.TryGetValue(key,out var value))
        {
            if(key!="" && quick.Remove("",out var first))value=first;
            else value=new(AiChatMode.QuickTab);
            quick[key]=value;
        }
        return value;
    }
    internal static void Forget(string id){if(quick.Remove(id,out var tab))tab.Reset();}
    internal static PortableChat For(AiChatMode mode)=>mode switch{AiChatMode.MinimalL=>minimal,AiChatMode.PlannerPopup=>popup,_=>CurrentTab()};
    private CancellationTokenSource? request;
    private AiPlannerService? service;
    internal AiConversationSession? Session {get;private set;}
    internal int Revision {get;private set;}
    internal string? Question {get;private set;}
    internal AiQuestionOptions? PendingOptions {get;private set;}
    internal string Status {get;private set;}="";
    internal bool Working=>request!=null;

    internal static void ResetAll(){minimal.Reset();popup.Reset();foreach(var tab in quick.Values)tab.Reset();quick.Clear();}
    internal void Reset()
    {
        var old=request;request=null;old?.Cancel();
        service?.ClearPortable();service=null;Session=null;Question=null;PendingOptions=null;Status="";Revision++;
    }
    internal bool Send(string text,string? displayText=null,AiQuestionOptions? options=null,Action? onFailure=null)
    {
        if(string.IsNullOrWhiteSpace(text) || !AdventureChat.Settings.AiEnabled || AdventureChat.Facade is not {} facade)return false;
        Reset();
        var ai=mode==AiChatMode.QuickTab?facade.ChatService.NewQuickWindow():facade.ChatService.ForMode(mode);service=ai;
        var source=new CancellationTokenSource();request=source;PendingOptions=options;Question=displayText??text;Status=WikiUi.T("正在查询…","Querying...");Revision++;
        _=Run();return true;
        async Task Run()
        {
            string status;
            bool accepted=false;
            try
            {
                var result=await ai.AskWithOptions(AdventureChat.Settings,text,mode,options,null,source.Token).ConfigureAwait(false);
                accepted=result.Success;
                status=result.Success?WikiUi.T("AI 已回复","AI replied"):result.ErrorMessage??WikiUi.T("请求未完成。","Request incomplete.");
            }
            catch(OperationCanceledException){status=WikiUi.T("请求已取消。","Cancelled.");}
            catch(Exception){status=WikiUi.T("本轮请求未完成，请检查 AI 配置。","Request failed. Check AI settings.");}
            AdventureChat.Post(()=>{
                if(ReferenceEquals(request,source))
                {
                    request=null;Question=null;PendingOptions=null;Status=status;Session=ai.ViewSession();Revision++;
                    if(!accepted)onFailure?.Invoke();
                }
                source.Dispose();
            });
        }
    }
    internal void Action(string id,bool? confirm)
    {
        if(service==null)return;
        var result=confirm is bool execute?service.ResolveAgentConfirmation(id,execute):service.UndoAgentAction(id);
        Status=result.Message;Session=service.ViewSession();Revision++;
    }
    internal void Apply(AiPlanProposal plan,bool board,bool todos)
    {
        if(service==null)return;
        var result=service.ApplyProposal(plan,board,todos);Status=result.ErrorMessage??WikiUi.T("方案已应用。","Plan applied.");
        Session=service.ViewSession();Revision++;
    }
}
