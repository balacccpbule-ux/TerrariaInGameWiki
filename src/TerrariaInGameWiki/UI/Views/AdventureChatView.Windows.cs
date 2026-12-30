using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class AdventureChatView
{
    private readonly UIElement windowBar=new();
    private bool Windowed=>mode is AiChatMode.FullK or AiChatMode.QuickTab;
    private sealed record Draft(string Text,string? Board,string Label,AiQuestionOptions Choices);
    private readonly Dictionary<string,Draft> drafts=[];
    private string? windowKey,attachedBoard;
    private string attachedName="";
    private int worldRevision=-1;
    private int lastChatRevision=-1;
    private bool choosingBoard;
    private int boardStart;

    private void SyncChatWindow()
    {
        if(worldRevision!=AdventureChat.WorldRevision)
        {
            if(worldRevision>=0)
            {
                Blur();input.SetText("");drafts.Clear();attachedBoard=null;attachedName="";
                panels.Clear();LoadOptions();lastSession=null;
            }
            worldRevision=AdventureChat.WorldRevision;
            windowKey=null;revision=-1;
        }
        if(lastChatRevision!=AdventureChat.Revision)
        {
            lastChatRevision=AdventureChat.Revision;
            revision=-1;
        }
        string current=AdventureChat.Session?.Id??"";
        if(windowKey==current)return;
        if(!string.IsNullOrEmpty(windowKey))
        {
            drafts[windowKey]=new(input.Text,attachedBoard,attachedName,selection);
            Blur();choosingBoard=false;
            drafts.TryGetValue(current,out var draft);
            input.SetText(draft?.Text??"");
            attachedBoard=draft?.Board;attachedName=draft?.Label??"";
            LoadOptions();
            if(draft!=null)selection=draft.Choices;
            followSend=true;
        }
        windowKey=current;
        panels.Clear();revision=-1;
    }

    private void NewChatWindow()
    {
        if(AdventureChat.Working || PortableChat.For(AiChatMode.QuickTab).Working)return;
        if(AdventureChat.Session==null)
        {
            AdventureChat.ChangeSession(ai=>ai.CreateSession());
            if(AdventureChat.Session==null)return;
            SyncChatWindow();
            _=PortableChat.For(AiChatMode.QuickTab);
        }
        AdventureChat.ChangeSession(ai=>ai.CreateSession());
        SyncChatWindow();
    }

    private void DeleteChat(string id)
    {
        if(AdventureChat.Working)return;
        AdventureChat.ChangeSession(ai=>ai.DeleteSession(id));
        if(AdventureChat.Session?.Id==id)return;
        PortableChat.Forget(id);
        SyncChatWindow();
        drafts.Remove(id);
    }

    private void ToggleSessionMenu()
    {
        if(!Full)return;
        if(!managingChat)readingPosition=scroll.ViewPosition;
        else sessionName.Blur();
        managingChat=!managingChat;
        revision=-1;
    }

    private void ChooseBoard()
    {
        if(managingChat)ToggleSessionMenu();
        input.Blur();
        choosingBoard=true;
        boardStart=-1;
        revision=-1;
    }

    private void BuildWindowBar(int w)
    {
        windowBar.RemoveAllChildren();
        windowBar.Left.Set(6,0);windowBar.Top.Set(Windowed?34:4,0);
        windowBar.Width.Set(-12,1);windowBar.Height.Set(30,0);
        var api=AdventureChat.Facade;
        if(api==null)return;
        AdventureButton Add(float x,float width,string text,Action action,bool selected=false)
        {
            var button=new AdventureButton(text,action){Selected=selected};
            AdventureLayout.Place(windowBar,button,x,0,width,27);
            return button;
        }
        string Fit(string text,float width)
        {
            if(VanillaWikiTheme.MeasureText(text,.76f).X<width-12)return text;
            return (AdventureLayout.Wrap(text,Math.Max(width-30,25),.76f).FirstOrDefault()??"")+"…";
        }
        int room=w-12;
        int boardWidth=Windowed?Math.Clamp(room/5,136,200):90;
        int right=room-boardWidth;
        if(choosingBoard)
        {
            var boards=api.Planner.BoardHeaders;
            bool paginate=boards.Count>Math.Max(1,right/142);
            int inset=paginate?34:0;
            int capacity=Math.Max(1,(right-inset*2)/142);
            string current=api.Planner.ActiveBoardId;
            if(boardStart<0)boardStart=boards.TakeWhile(b=>b.Id!=current).Count()/capacity*capacity;
            boardStart=Math.Clamp(boardStart,0,Math.Max(0,boards.Count-1)/capacity*capacity);
            if(paginate)
            {
                Add(0,28,"←",()=>{boardStart=Math.Max(0,boardStart-capacity);revision=-1;}).Disabled=boardStart==0;
                Add(right-33,28,"→",()=>{boardStart+=capacity;revision=-1;}).Disabled=boardStart+capacity>=boards.Count;
            }
            int countOnPage=Math.Max(1,Math.Min(capacity,boards.Count-boardStart));
            float step=Math.Min(208,(right-2f*inset)/countOnPage);
            float startX=right-inset-countOnPage*step;
            for(int i=0;i<capacity && i+boardStart<boards.Count;i++)
            {
                var b=boards[i+boardStart];
                Add(startX+i*step,step-5,Fit($"{boardStart+i+1}  {b.Name}",step-5),()=>{
                    attachedBoard=b.Id;attachedName=b.Name;choosingBoard=false;revision=-1;input.Focus();
                },b.Id==current);
            }
            Add(right,boardWidth,WikiUi.T("取消选择","Cancel"),()=>{choosingBoard=false;revision=-1;});
            return;
        }
        if(!Windowed){right=0;boardWidth=room;}
        if(attachedBoard!=null)
            Add(right,boardWidth,Fit(WikiUi.T("× 已引用 · ","× Board · ")+attachedName,boardWidth),
                ()=>{attachedBoard=null;attachedName="";revision=-1;},true);
        else Add(right,boardWidth,WikiUi.T("引用画板","Cite board"),ChooseBoard);
        if(!Windowed)return;
        var sessions=api.ChatService.SessionHeaders();
        bool busy=AdventureChat.Working || PortableChat.For(AiChatMode.QuickTab).Working;
        Add(right-102,96,WikiUi.T("+ 新窗口","+ New chat"),NewChatWindow).Disabled=busy;
        int available=right-108;
        int count=Math.Max(1,(available-65)/125);
        int index=Math.Max(0,Array.FindIndex(sessions,s=>s.Id==windowKey));
        int start=Math.Clamp(index-count/2,0,Math.Max(0,sessions.Length-count));
        bool paged=sessions.Length>count;
        if(paged)
        {
            Add(0,28,"←",()=>Cycle(-1)).Disabled=busy;
            Add(available-28,28,"→",()=>Cycle(1)).Disabled=busy;
            available-=65;
        }
        string TabLabel(string label,float width,bool active)=>
            Full && active?Fit(label,width-23)+"  ···":Fit(label,width);
        if(sessions.Length==0)
            Add(0,Math.Min(180,available),TabLabel(WikiUi.T("1  新会话","1  New chat"),Math.Min(180,available),true),ToggleSessionMenu,true);
        float slot=Math.Min(212,(float)available/Math.Max(1,Math.Min(count,sessions.Length)));
        for(int i=start;i<Math.Min(start+count,sessions.Length);i++)
        {
            var tab=sessions[i];
            Add((paged?33:0)+(i-start)*slot,slot-4,TabLabel($"{i+1}  {tab.Title}",slot-4,tab.Id==windowKey),()=>{
                if(tab.Id!=windowKey)AdventureChat.ChangeSession(ai=>ai.SwitchSession(tab.Id));
                else ToggleSessionMenu();
            },tab.Id==windowKey).Disabled=busy && tab.Id!=windowKey;
        }
    }
}
