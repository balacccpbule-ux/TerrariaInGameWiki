using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.OS;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class AdventureChatView : UIElement
{
    private readonly AiChatMode mode;
    private readonly Action<WikiLinkTarget> navigate;
    private readonly Action openConfig;
    internal Action? OfflineGuide {get;set;}
    private readonly Func<string> entryReference,boardReference;
    private readonly VanillaSearchInput input=new(){Placeholder=WikiL10n.T("输入问题，回车发送","Ask anything, press Enter to send")};
    private readonly VanillaSearchInput sessionName=new(){Placeholder=WikiL10n.T("会话名称","Chat title")};
    internal static UIList CreateTranscriptList()=>new SmoothScrollList(){ListPadding=6,ManualSortMethod=static _=>{},OverflowHidden=true};
    private readonly UIList list=CreateTranscriptList();
    private readonly AdventureButton latest,tools;
    private readonly AdventureButton? modeToggle;
    private readonly List<UIElement> rows=[];
    private readonly List<(int Message,float Top)> anchors=[];
    private readonly List<UIElement> parts=[];
    private bool inMessage,showTools,followSend,keepReading;
    private const int PageSize=8;
    private int? pageStart;
    private bool pageChanged,morePanels;
    private sealed record CachedPanel(AiStoredMessage Source,bool Quick,bool Expanded,bool BoardExists,UIElement Element);
    private readonly Dictionary<int,CachedPanel> panels=[];
    private WikiFacade? lastFacade;

    private void ShowPage(int? start)
    {
        pageStart=start;pageChanged=true;revision=-1;
    }
    private int layoutHeight=-1;
    private float readingPosition=-1;
    private readonly UIScrollbar scroll=new();
    private readonly AdventureButton send;
    private readonly UIElement[] chatControls;
    private bool invitation;
    private int invitationWidth;
    private int revision=-1;
    private int layoutWidth=-1;
    private bool memory,renaming;
    private readonly HashSet<string> expandedReceipts=[];
    private readonly Dictionary<int,int> selectedSteps=[];
    private readonly HashSet<int> openRecipes=[],openAnswers=[];
    private string? lastSession;

    private float width;
    private string sessionHeading="";
    private bool Full=>mode==AiChatMode.FullK;
    private PortableChat Portable=>PortableChat.For(mode);
    private bool Working=>Full?AdventureChat.Working:Portable.Working;
    private int ChatRevision=>Full?AdventureChat.Revision:Portable.Revision;
    private void AgentAction(string id,bool? confirm)
    {
        if(Full)AdventureChat.AgentAction(id,confirm);else Portable.Action(id,confirm);
    }
    private void Apply(AiPlanProposal plan,bool board,bool todos)
    {
        if(Full)AdventureChat.Apply(plan,board,todos);else Portable.Apply(plan,board,todos);
    }
    internal void ResetPortable()
    {
        if(Full)return;Portable.Reset();Blur();LoadOptions();input.SetText("");panels.Clear();rows.Clear();list.Clear();
        openRecipes.Clear();openAnswers.Clear();selectedSteps.Clear();expandedReceipts.Clear();lastSession=null;revision=-1;
        scroll.ViewPosition=0;followSend=true;morePanels=false;sessionHeading="";
    }
    internal bool Focused=>input.Focused || sessionName.Focused;
    internal AdventureChatView(AiChatMode mode,Action<WikiLinkTarget> navigate,Action config,Func<string> entry,Func<string> board,
        Action? onToggleMode=null,string? toggleLabel=null)
    {
        OverflowHidden=true;
        this.mode=mode;this.navigate=navigate;openConfig=config;entryReference=entry;boardReference=board;
        input.OnSubmitted+=_=>Submit();sessionName.OnSubmitted+=_=>Rename();
        send=new AdventureButton(WikiL10n.T("发送","Send"),Submit);
        latest=new(WikiL10n.T("回到最新","Latest"),()=>{
            sessionName.Blur();
            if(showTools || pageStart!=null){showTools=false;followSend=true;ShowPage(null);}
            else
            {
                scroll.ViewPosition=Math.Max(0f,scroll.MaxViewSize-scroll.ViewSize);
                (list as SmoothScrollList)?.SyncToScrollbar();
            }
        });
        tools=new(WikiL10n.T("会话工具","Tools"),()=>{if(!showTools)readingPosition=scroll.ViewPosition;else sessionName.Blur();showTools=!showTools;revision=-1;});
        if(Full){Append(latest);Append(tools);}else input.Placeholder=WikiL10n.T("快速提问，回车发送","Quick ask, press Enter");
        if(onToggleMode!=null){modeToggle=new AdventureButton(toggleLabel??WikiL10n.T("切换模式","Switch"),onToggleMode);Append(modeToggle);}
        if(mode==AiChatMode.PlannerPopup)
            AdventureLayout.Place(this,new AdventureButton(WikiL10n.T("引用画板","Cite Board"),()=>Cite(boardReference())),6,4,84,25);
        Append(list);Append(scroll);Append(input);Append(send);list.SetScrollbar(scroll);
        BuildQuestionControls();
        chatControls=Children.ToArray();
    }
    internal void SetModeToggleLabel(string label,bool disabled)
    {
        if(modeToggle==null)return;
        modeToggle.Label=label;modeToggle.Disabled=disabled;
    }
    internal void Blur(){input.Blur();sessionName.Blur();CloseQuestionMenu();}
    private bool SendMessage(string text,AiQuestionOptions options)
    {
        string wireText=text;
        if(mode==AiChatMode.PlannerPopup)
        {
            string ctx=entryReference();
            if(!string.IsNullOrWhiteSpace(ctx))
                wireText=ctx+"\n"+WikiL10n.T("玩家针对该节点提问：","Player question about this node: ")+text;
        }
        if(!AdventureChat.Send(wireText,mode,displayText:text,options:options))return false;
        showTools=false;followSend=true;pageStart=null;return true;
    }
    internal void PrepareLoadout(string prompt)
    {
        selection=new(-1,selection.SafeDepth);revision=-1;
        // Nothing is sent until the player reviews the request and presses Enter.
        input.SetText(string.IsNullOrWhiteSpace(input.Text)?prompt:input.Text+" "+prompt);
        input.Focus();
    }

    private void Submit()=>RequestQuestion(input.Text,true);
    private void Add(UIElement element)=>(inMessage?parts:rows).Add(element);
    private sealed class MessagePanel(bool player):UIElement
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var rect=GetDimensions().ToRectangle();
            VanillaWikiTheme.DrawVanillaBox(sb,rect,player?new Color(38,55,86):new Color(34,42,73),
                player?new Color(100,144,184):new Color(74,86,124));
        }
    }
    private void BeginMessage(string label,bool player)
    {
        inMessage=true;parts.Clear();
        InlineLine([new TextInline(label,HexColor:player?"#A8D7FA":"#F6D489")]);
    }
    private void EndMessage(int index,bool player,ref float top)
    {
        var panel=new MessagePanel(player);panel.Width.Set(0,1);
        float y=6;
        foreach(var child in parts)
        {
            child.Left.Set(8,0);child.Top.Set(y,0);child.Width.Set(width,0);panel.Append(child);
            y+=child.Height.Pixels+3;
        }
        panel.Height.Set(y+4,0);rows.Add(panel);anchors.Add((index,top));
        top+=panel.Height.Pixels+list.ListPadding;inMessage=false;
    }
    private void Cite(string source){if(!string.IsNullOrWhiteSpace(source))input.SetText(input.Text+"【"+source+"】 ");input.Focus();}
    private void Rename()
    {
        var s=AdventureChat.Session;
        if(s!=null && !string.IsNullOrWhiteSpace(sessionName.Text))
            AdventureChat.ChangeSession(ai=>ai.RenameSession(s.Id,sessionName.Text));
        sessionName.Blur();renaming=false;revision=-1;
    }
    private void Cycle(int delta)
    {
        var sessions=AdventureChat.Facade?.ChatService.SessionIds();
        if(sessions is null || sessions.Length==0)return;
        int i=Array.IndexOf(sessions,AdventureChat.Session?.Id);
        AdventureChat.ChangeSession(ai=>ai.SwitchSession(sessions[(i+delta+sessions.Length)%sessions.Length]));
    }
    private sealed class ChatDividerElement : UIElement
    {
        public ChatDividerElement() { Height.Set(7f, 0f); }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r = GetDimensions().ToRectangle();
            sb.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value,
                new Rectangle(r.X + 2, r.Y + 3, Math.Max(4, r.Width - 4), 1),
                VanillaWikiTheme.DividerColor * 0.85f);
        }
    }

    private sealed class ChatHeadingElement : UIElement
    {
        private readonly InlineFlowElement inner;
        public ChatHeadingElement(string heading, Action<WikiLinkTarget> navigate, float width, float scale,string? question)
        {
            var runs=AdventureChat.Facade!.ChatService.ParseReplyParagraph(heading,question).Select(r=>r switch {
                TextInline t=>(WikiInline)(t with {Bold=true,HexColor="#FFE745"}),
                LinkInline link=>link with {Bold=true},_=>r}).ToArray();
            inner = new InlineFlowElement(runs, navigate, scale);
            float h = inner.Reflow(Math.Max(24f, width - 10f));
            inner.Left.Set(9f, 0f);
            inner.Top.Set(2f, 0f);
            Append(inner);
            Height.Set(h + 4f, 0f);
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r = GetDimensions().ToRectangle();
            sb.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value,
                new Rectangle(r.X + 1, r.Y + 3, 3, Math.Max(4, r.Height - 6)),
                VanillaWikiTheme.AccentGold);
        }
    }

    private void Line(string text,bool rich=false)=>MessageBody(text,rich,null);
    private void MessageBody(string text,bool rich,string? question)=>RenderBody(text,rich,question,navigate);
    private void RenderBody(string text,bool rich,string? question,Action<WikiLinkTarget> follow)
    {
        if (!rich)
        {
            InlineLine([new TextInline(text)]);
            return;
        }

        // Clean AI markdown: strip raw '##' headings into styled headings, turn '---' into sleek dividers,
        // collapse consecutive blank lines, and normalize '- ' bullets to '• '.
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] rawLines = normalized.Split('\n');
        var paragraph = new List<string>();
        bool lastWasDivider = true;

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            string joined = string.Join("\n", paragraph);
            paragraph.Clear();
            InlineLine(AdventureChat.Facade!.ChatService.ParseReplyParagraph(joined,question),follow);
            lastWasDivider = false;
        }

        foreach (string raw in rawLines)
        {
            string trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                continue;
            }
            if (trimmed.Length >= 3 && trimmed.All(c => c is '-' or '*' or '_' or '—' or '─'))
            {
                FlushParagraph();
                if (!lastWasDivider)
                {
                    Add(new ChatDividerElement());
                    lastWasDivider = true;
                }
                continue;
            }
            if (trimmed.StartsWith('#'))
            {
                string heading = trimmed.TrimStart('#').Trim();
                if (heading.Length > 0)
                {
                    FlushParagraph();
                    Add(new ChatHeadingElement(heading, follow, width, Full ? 0.82f : 0.76f,question));
                    lastWasDivider = true;
                }
                continue;
            }
            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
                trimmed = "• " + trimmed[2..].TrimStart();

            paragraph.Add(trimmed);
        }
        FlushParagraph();
    }
    private void InlineLine(IReadOnlyList<WikiInline> runs,Action<WikiLinkTarget>? follow=null)
    {
        var line=new InlineFlowElement(runs,follow??navigate,Full?0.78f:0.73f);
        line.Reflow(width); Add(line);
    }
    private static WikiInline GoalLink(AiProposedGoal goal)=>goal.IsVerifiedEntity && goal.LinkTarget is {} link
        ?new LinkInline(goal.Title,link,goal.Icon):new TextInline(goal.Title);
    private static string ReadableMemory(string? text)
    {
        if(string.IsNullOrWhiteSpace(text))return "尚无长期记忆。";
        try
        {
            using var json=System.Text.Json.JsonDocument.Parse(text);
            var lines=new List<string>();
            foreach(var (key,label) in new[]{("preferences","偏好"),("goals","目标"),("rejected","已排除"),("progress","进度")})
                if(json.RootElement.TryGetProperty(key,out var v) && v.ValueKind==System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()))lines.Add(label+"："+v.GetString());
            return lines.Count>0?string.Join("\n",lines):text;
        }
        catch(System.Text.Json.JsonException){return text;}
    }
    private void Buttons(params (string Label,Action Click)[] choices)
    {
        UIElement row=AdventureLayout.Row();float x=0;
        foreach(var (label,click) in choices)
        {
            float w=Math.Min(width,Math.Max(36,VanillaWikiTheme.MeasureText(label,0.74f).X+18));
            if(x+w>width && x>0){Add(row);row=AdventureLayout.Row();x=0;}
            AdventureLayout.Button(row,x,w,label,click);x+=w+4;
        }
        if(x>0)Add(row);
    }
    private sealed class ConfirmationBorder:UIElement
    {
        protected override void DrawSelf(SpriteBatch sb)=>VanillaWikiTheme.DrawVanillaBox(sb,GetDimensions().ToRectangle(),
            new Color(63,31,38),new Color(224,101,104));
    }
    private void UndoButton(AiUndoBatch? handle)
    {
        if(handle==null)return;
        if(handle.Undone)Line("✓ 已撤销");else Buttons(("↺ 撤销本轮改动",()=>AgentAction(handle.Id,null)));
    }
    private void Receipt(AiAgentReceipt r)
    {
        if(r.Undo?.Undone!=true)
        {
            var boards=AgentWorkspace.ReceiptBoards(r);
            foreach(var b in boards)
            {
                Line(b.Describe());
                Buttons(("查看这张画板",()=>AdventureChat.Locate(mode,b.BoardId,b.NodeIds)));
            }
            if(r.Undo?.Domains is {} domains)
            {
                var labels=domains.Keys.Where(k=>k!="planner" || boards.Count==0).Select(AgentEnvironment.Label);
                if(labels.Any())Line("已写入 · "+string.Join("、",labels));
            }
            else if(r.ExecutedActions.Count>0 && r.Boards.Count==0)Line("本轮没有写入改动");
        }
        if(r.ExecutedActions.Count>0)
        {
            Buttons((($"工具记录（{r.ExecutedActions.Count}）"+(expandedReceipts.Contains(r.Id)?"−":"+")),()=>{
                if(!expandedReceipts.Add(r.Id))expandedReceipts.Remove(r.Id);keepReading=true;revision=-1;}));
            if(expandedReceipts.Contains(r.Id))Line(string.Join(" · ",r.ExecutedActions.GroupBy(x=>x).Select(g=>
                g.Count()==1?g.Key:$"{g.Key}（{g.Count()}）")));
        }
        UndoButton(r.Undo);
        foreach(var c in r.Confirmations){
            if(c.State!=AiConfirmationState.Pending)
            {
                Line((c.State==AiConfirmationState.Ignored?"已忽略 · ":"已确认 · ")+c.Description);
                UndoButton(c.Undo);continue;
            }
            var card=new ConfirmationBorder();card.Width.Set(width,0);
            string heading=c.State switch {AiConfirmationState.Pending=>"待确认操作",AiConfirmationState.Confirmed=>"已确认执行",_=>"已忽略"};
            var flow=new InlineFlowElement([new TextInline(heading+" · "+c.Description,HexColor:"#FFBAB7")],_=>{},0.73f);
            float h=flow.Reflow(Math.Max(30,width-16));AdventureLayout.Place(card,flow,8,5,width-16,h);
            if(c.State==AiConfirmationState.Pending){
                AdventureLayout.Place(card,new AdventureButton("确认执行",()=>AgentAction(c.Id,true)),8,h+9,90,27);
                AdventureLayout.Place(card,new AdventureButton("忽略",()=>AgentAction(c.Id,false)),104,h+9,60,27);
                h+=32;
            }
            card.Height.Set(h+15,0);Add(card);UndoButton(c.Undo);
        }
    }
    private void Rebuild(float oldPosition,bool atBottom)
    {
        var ai=AdventureChat.Facade?.AiPlanner;
        if(ai is null)return;
        var s=Full?AdventureChat.Session:Portable.Session;var settings=AdventureChat.Settings;
        bool newSession=lastSession!=s?.Id || lastFacade!=AdventureChat.Facade;
        lastFacade=AdventureChat.Facade;
        int previousFirst=anchors.Count>0?anchors[0].Message:-1;
        bool hadAnchor=anchors.Count>0;
        var reading=ChatReadingPosition.Capture(anchors,oldPosition,atBottom,followSend || newSession,keepReading || morePanels && pageStart!=null,readingPosition);
        morePanels=false;
        lastSession=s?.Id;list.Clear();rows.Clear();anchors.Clear();parts.Clear();inMessage=false;
        if(newSession){panels.Clear();pageStart=null;pageChanged=false;showTools=false;renaming=false;sessionName.Blur();readingPosition=-1;expandedReceipts.Clear();openRecipes.Clear();openAnswers.Clear();selectedSteps.Clear();}
        var title=Full?s?.Title??"新冒险":"快速 AI · 单次问答";
        float headerSpace=layoutWidth-(mode==AiChatMode.MinimalL?108:205);
        sessionHeading=headerSpace>=64?AdventureLayout.Wrap(title,headerSpace,0.7f).FirstOrDefault()??"":"";
        if(sessionHeading!=title && sessionHeading.Length>0)sessionHeading+="…";
        tools.Label=showTools?"返回对话":"会话工具";
        if(Full && showTools)
        {
            var persona=AiPromptCatalog.Personas(settings).FirstOrDefault(p=>p.Id==settings.ActivePersonaId)?.Name??"无名";
            Line((AdventureChat.Snapshot?.SummaryLine??"")+"  ·  "+persona+"  ·  "+(settings.StoryPlayMode && AdventureChat.Snapshot?.DefeatedMoonLord!=true?"剧情游玩":"全阶段"));
            Line("会话 · "+(s?.Title??"新冒险"));
            Buttons(("＋新建",()=>AdventureChat.ChangeSession(a=>a.CreateSession())),("上一会话",()=>Cycle(-1)),("下一会话",()=>Cycle(1)),
                ("重命名",()=>{renaming=!renaming;sessionName.SetText(s?.Title??"");revision=-1;}),
                ("删除",()=>{if(s!=null)AdventureChat.ChangeSession(a=>a.DeleteSession(s.Id));}),
                ("刷新态势",AdventureChat.Refresh),("⚙ 配置",openConfig));
            if(renaming && s!=null)
            {
                var row=AdventureLayout.Row();AdventureLayout.Place(row,sessionName,0,1,width-76,28);
                AdventureLayout.Button(row,width-72,72,"确认名称",Rename);Add(row);
            }
            Buttons(("引用词条",()=>Cite(entryReference())),("引用画板",()=>Cite(boardReference())),
                ("冒险记忆",()=>{memory=!memory;revision=-1;}),("重新生成",()=>{if(AdventureChat.Send("",mode,true)){showTools=false;followSend=true;}}),
                ("复制末答",()=>{var msg=s?.Messages.LastOrDefault(m=>m.Role=="assistant");
                    if(msg!=null)Platform.Get<IClipboard>().Value=AdventureChat.Facade!.ChatService.ReadableReply(msg);}));
            if(memory){Line($"已整理 {(s?.CompactedMessageCount??0)/2} 轮\n"+ReadableMemory(s?.MemorySummary));
                Buttons(("整理早期对话",()=>AdventureChat.Send("",mode,compact:true)));}
        }
        if(showTools)
        {
            list.AddRange(rows);list.Recalculate();
            scroll.ViewPosition=hadAnchor?0:oldPosition;return;
        }
        var history=s?.Messages??[];
        float top=0;
        int latestStart=Math.Max(0,history.Count-PageSize);
        if(followSend)pageStart=null;
        else if(Full && !newSession && !atBottom && !pageChanged && pageStart==null && previousFirst>=0 && previousFirst<latestStart)
            pageStart=previousFirst;
        int first=Full?Math.Min(pageStart??latestStart,latestStart):Math.Max(0,history.Count-2);
        int end=Full?Math.Min(history.Count,first+PageSize):history.Count;
        int pageFirst=first,pageEnd=end;
        foreach(int key in panels.Keys.Where(k=>k<first || k>=end).ToArray())panels.Remove(key);
        if(Full)
        {
            // Materialize a cold page over several updates. Start at the newest reply
            // when following the conversation, or at the requested end of an older page.
            int fresh=0;bool forward=pageStart!=null;
            for(int n=0;n<pageEnd-pageFirst;n++)
            {
                int i=forward?pageFirst+n:pageEnd-1-n;
                if(panels.TryGetValue(i,out var p) && ReferenceEquals(p.Source,history[i]))continue;
                if(++fresh<=2)continue;
                if(forward)end=i;else first=i+1;
                morePanels=true;break;
            }
        }
        if(Full && pageFirst>0)
        {
            Buttons(("查看更早的消息",()=>ShowPage(Math.Max(0,pageFirst-PageSize))));
            top=rows[^1].Height.Pixels+list.ListPadding;
        }
        for(int index=first;index<end;index++)
        {
            var message=history[index];bool player=message.Role=="user";
            bool quick=index==history.Count-1 && !player && !Working;
            bool expanded=message.Agent is {} agent && expandedReceipts.Contains(agent.Id);
            bool boardExists=message.ApplyResult?.CreatedBoardId is {} id && AdventureChat.Facade!.Planner.BoardHeaders.Any(b=>b.Id==id);
            if(panels.TryGetValue(index,out var cached) && ReferenceEquals(cached.Source,message) && cached.Quick==quick &&
                cached.Expanded==expanded && cached.BoardExists==boardExists)
            {
                rows.Add(cached.Element);anchors.Add((index,top));top+=cached.Element.Height.Pixels+list.ListPadding;
                continue;
            }
            BeginMessage(player?"你":"向导",player);
            string? question=!player && index>0 && history[index-1].Role=="user"?history[index-1].Content:null;
            int rowIndex=index;
            string fullText=AdventureChat.Facade!.ChatService.ReadableReply(message);
            string? preview=player?null:AiShortAnswer.Preview(fullText,question);
            bool expandedAnswer=openAnswers.Contains(index);
            var binding=message.VerifiedRecipe;
            void Redraw(){panels.Remove(rowIndex);keepReading=true;revision=-1;}
            int selectedIndex=selectedSteps.GetValueOrDefault(rowIndex);
            void OpenRoute(int step){selectedSteps[rowIndex]=step;openRecipes.Add(rowIndex);Redraw();}
            void Follow(WikiLinkTarget target)
            {
                string? id=AdventureChat.Facade?.Repository.ResolveLink(target)?.Id;
                if(binding!=null && id==binding.ProductId)OpenRoute(0);
                else if(binding?.Steps?.FirstOrDefault(s=>s.ProductId==id && s.Parent==selectedIndex) is {} child)OpenRoute(child.Index);
                else if(binding?.Steps?.FirstOrDefault(s=>s.ProductId==id) is {} step)OpenRoute(step.Index);
                else navigate(target);
            }
            RenderBody(expandedAnswer?fullText:preview??fullText,!player,question,Follow);
            if(player && message.QuestionOptions is {} choices)AddQuestionBlock(choices);
            if(preview!=null)Buttons((expandedAnswer?"收起详情":"展开详情",()=>{if(!openAnswers.Add(rowIndex))openAnswers.Remove(rowIndex);Redraw();}));
            if(binding!=null)
            {
                bool opened=openRecipes.Contains(index);
                Buttons((opened?"收起配方":"查看配方 · "+binding.Name,()=>{if(!openRecipes.Add(rowIndex))openRecipes.Remove(rowIndex);Redraw();}));
                if(opened)
                {
                    var step=binding.Steps?.FirstOrDefault(s=>s.Index==selectedIndex);
                    if(binding.Steps is {Length:>1} steps)
                        Buttons(steps.Select((s,i)=>($"步骤 {i+1} · {s.Name}",(Action)(()=>OpenRoute(s.Index)))).ToArray());
                    var current=RecipeRoute.Find(AdventureChat.Facade!.Repository.GetById(step?.ProductId??binding.ProductId)?.RuntimeData?.Item,step?.Key??binding.Key);
                    if(current==null)Line("这条配方已更改或移除，请重新核验。");
                    else
                    {
                        if(step!=null)Line($"本轮核验 · {step.Name} · 制作 {step.Crafts} 次");
                        var row=new RecipeRowElement(current,Follow,Follow,SlotContext.Portable,true,step,binding.TreeSignature,binding.Scope,binding.GoalCount);
                        row.Reflow(width);Add(row);
                    }
                }
            }
            if(message.Agent is {} receipt && (Full || receipt.Undo!=null || receipt.Confirmations.Count>0))Receipt(receipt);
            if(message.Proposal is {} plan)
            {
                string state=message.ApplyResult?.BoardStatus==AiApplyStatus.Applied && boardExists?"画板已生成":plan.Nodes.Count>0?"画板提案 · 待应用":"待办提案";
                Line(state+" · "+plan.BoardTitle+$"　{plan.Nodes.Count} 个步骤 · {plan.Todos.Count} 条待办");
                if(plan.Nodes.Count>0)
                {
                    var steps=new List<WikiInline>();foreach(var n in plan.Nodes){if(steps.Count>0)steps.Add(new TextInline("、"));steps.Add(GoalLink(n));}
                    InlineLine(steps);
                }
                foreach(var task in plan.Todos)
                {
                    var steps=new List<WikiInline>{new TextInline("• "),GoalLink(task)};
                    foreach(var sub in task.SubTasks){steps.Add(new TextInline("\n"+new string('　',Math.Clamp(sub.Depth,1,6))+"- "));steps.Add(GoalLink(sub));}
                    InlineLine(steps);
                }
                var actions=new List<(string,Action)>();
                bool board=plan.Nodes.Count>0 && !boardExists;
                bool todo=plan.Todos.Count>0 && message.ApplyResult?.TodoStatus!=AiApplyStatus.Applied;
                if(boardExists)actions.Add(("查看这张画板",()=>AdventureChat.Locate(mode,message.ApplyResult!.CreatedBoardId!,[])));
                if(board)actions.Add(("生成画板",()=>Apply(plan,true,false)));
                if(todo)actions.Add(("张贴待办",()=>Apply(plan,false,true)));
                if(board && todo)actions.Add(("全部应用",()=>Apply(plan,true,true)));
                Buttons(actions.ToArray());
                if(message.ApplyResult?.ErrorMessage is {} error)Line(error);
                if(message.ApplyResult?.TodoStatus==AiApplyStatus.Applied)Line($"已张贴 {message.ApplyResult.CreatedTodoCount} 条待办");
            }
            if(Full && quick)
                Buttons(message.QuickReplies.Select(q=>(q,(Action)(()=>RequestQuestion(q,false)))).ToArray());
            EndMessage(index,player,ref top);
            panels[index]=new(message,quick,expanded,boardExists,rows[^1]);
        }
        if(Full && pageEnd<history.Count)Buttons(("查看较新的消息",()=>ShowPage(pageEnd>=latestStart?null:pageEnd)));
        if(end==history.Count && (Full?AdventureChat.PendingQuestion:Portable.Question) is {} pending)
        {
            BeginMessage(WikiL10n.T("你 · 发送中","You · Sending..."),true);Line(pending);
            if((Full?AdventureChat.PendingOptions:Portable.PendingOptions) is {} options)AddQuestionBlock(options);
            EndMessage(history.Count,true,ref top);
        }
        if(rows.Count==0)
        {
            Line(Full?"直接输入你的问题。点输入栏上方的「回答方式」，可调整回答的详细程度。":
                "直接输入问题，或从输入栏上方的「提问选项」选择快捷问题。");
            if(OfflineGuide!=null)Buttons(("离线时期推荐",OfflineGuide),("配置向导",openConfig));
        }
        list.AddRange(rows);list.Recalculate();
        scroll.ViewPosition=pageChanged && !followSend?0:reading.Restore(anchors,list.GetTotalHeight());
        pageChanged=false;
        followSend=false;keepReading=false;readingPosition=-1;
    }
    private void SyncLayout()=>LayoutPage(false);
    private void LayoutPage(bool advance)
    {
        int w=(int)GetDimensions().Width;
        int h=(int)GetDimensions().Height;
        if(w>60 && h>60 && (w!=layoutWidth || h!=layoutHeight || revision!=ChatRevision || advance && morePanels))
        {
            if(layoutWidth!=w)panels.Clear();
            layoutWidth=w;layoutHeight=h;revision=ChatRevision;width=Math.Max(24,w-54);
            tools.Left.Set(6,0);tools.Top.Set(4,0);tools.Width.Set(84,0);tools.Height.Set(25,0);
            latest.Left.Set(-92,1);latest.Top.Set(4,0);latest.Width.Set(84,0);latest.Height.Set(25,0);
            if(modeToggle!=null)
            {
                if(Full){modeToggle.Left.Set(-186,1);modeToggle.Top.Set(4,0);modeToggle.Width.Set(88,0);modeToggle.Height.Set(25,0);}
                else{modeToggle.Left.Set(6,0);modeToggle.Top.Set(4,0);modeToggle.Width.Set(118,0);modeToggle.Height.Set(25,0);}
            }
            int bottom=98;
            int top=Full||mode==AiChatMode.PlannerPopup || modeToggle!=null?34:5;
            list.Left.Set(6,0);list.Top.Set(top,0);list.Width.Set(-34,1);list.Height.Set(-top-bottom,1);
            scroll.Left.Set(-24,1);scroll.Top.Set(top,0);scroll.Width.Set(18,0);scroll.Height.Set(-top-bottom,1);
            float inputY=-36;float inputAnchor=1;LayoutQuestionControls(w,h);
            input.Left.Set(4,0);input.Top.Set(inputY,inputAnchor);input.Width.Set(-76,1);input.Height.Set(32,0);
            send.Left.Set(-68,1);send.Top.Set(inputY,inputAnchor);send.Width.Set(62,0);send.Height.Set(32,0);
            float position=scroll.ViewPosition;
            bool atBottom=position+scroll.ViewSize>=scroll.MaxViewSize-3;
            Recalculate();Rebuild(position,atBottom);
        }
    }
    private bool ShowInvitation()
    {
        var visits=Full?AiVisitPlayer.Current:null;
        bool show=visits?.Inviting==true;
        int w=(int)GetDimensions().Width;
        if(show==invitation && (!show || w==invitationWidth))return show;
        Blur();RemoveAllChildren();invitation=show;invitationWidth=w;
        if(!show){foreach(var control in chatControls)Append(control);revision=-1;return false;}
        var prompt=new InlineFlowElement([new TextInline($"要为这个角色开启 AI 助手使用限制吗？\n每 {visits!.Period} 分钟可开启 {visits.Allowance} 次，每次从打开起 {visits.Window} 分钟内可以重进。百科保持打开时可以一直使用；快速 AI 随时可用。\n开启后，本次算作第 1 次。可在设置中随时更改。")],_=>{},0.8f);
        int width=Math.Max(100,w-24);float h=prompt.Reflow(width);AdventureLayout.Place(this,prompt,12,12,width,h);
        AdventureLayout.Place(this,new AdventureButton("开启限制",()=>visits.Choose(true,AiVisitPlayer.Now)),12,h+24,94,30);
        AdventureLayout.Place(this,new AdventureButton("保持自由使用",()=>visits.Choose(false,AiVisitPlayer.Now)),114,h+24,118,30);
        Recalculate();return true;
    }
    public override void Update(GameTime time){if(!ShowInvitation())LayoutPage(true);base.Update(time);}
    protected override void DrawSelf(SpriteBatch sb)
    {
        bool prompt=ShowInvitation();if(!prompt)SyncLayout();
        var r=GetDimensions().ToRectangle();
        VanillaWikiTheme.DrawVanillaBox(sb,r,VanillaWikiTheme.WindowBg,VanillaWikiTheme.WindowBorder);
        if(prompt)return;
        if(Full && sessionHeading.Length>0)VanillaWikiTheme.DrawBorderedText(sb,sessionHeading,
            new Vector2(r.X+(mode==AiChatMode.MinimalL?8:97),r.Y+7),VanillaWikiTheme.TextMuted,0.7f);
        string status=Full?AdventureChat.Status:Portable.Status;
        if(!Working && status.Length==0 && r.Width>=560)
            VanillaWikiTheme.DrawBorderedText(sb,"单击预览 · Shift+左键查词",new Vector2(r.X+6,r.Bottom-92),VanillaWikiTheme.TextMuted,0.66f);
        if(status.Length>0 && (Full || Working || status!="AI 已回复"))VanillaWikiTheme.DrawBorderedText(sb,(Working?(Main.GameUpdateCount%60<30?"● ":"○ "):"")+status,
            new Vector2(r.X+6,r.Bottom-92),VanillaWikiTheme.AccentGold,0.69f);
    }
}
