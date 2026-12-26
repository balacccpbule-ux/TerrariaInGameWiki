using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class AdventureChatView
{
    private static string Level(int i)=>i switch {
        3=>WikiUi.T("智能","Smart"),1=>WikiUi.T("帮我比较","Compare"),2=>WikiUi.T("展开攻略","Walkthrough"),_=>WikiUi.T("给点方向","Hint")};
    private static string Topic(int i)=>i switch {
        0=>WikiUi.T("接下来做什么？","What next?"),1=>WikiUi.T("这身先换哪件？","Which upgrade?"),
        2=>WikiUi.T("家里能做什么？","Craft at home?"),3=>WikiUi.T("下个 Boss 怎么准备？","Next boss?"),
        4=>WikiUi.T("这件值得留吗？","Keep this?"),_=>WikiUi.T("安排今天的计划","Plan my day")};
    private static string Caption(AiQuestionOptions o)=>
        (o.Automatic?Level(3)+" → ":"")+(o.SafeTopic<0?"":Topic(o.SafeTopic)+"  ·  ")+(o.FactOnly?WikiUi.T("简答","Brief"):Level(o.SafeDepth));
    private static string Detail(AiQuestionOptions o)=>o.FactOnly?WikiUi.T("只说重点，别剧透","Keep it short. No spoilers."):LevelHint(o.SafeDepth);
    private static string LevelHint(int index)=>index switch {
        3=>WikiUi.T("让 AI 选怎么答","Let AI choose how to answer"),
        1=>WikiUi.T("哪个更适合我？","Which works better for me?"),
        2=>WikiUi.T("缺什么？去哪找？怎么做？","What do I need and where do I get it?"),
        _=>WikiUi.T("只说下一步，别剧透","Just the next step. No spoilers.")};

    private static readonly int[] LevelIcons=[ItemID.Compass,ItemID.Binoculars,ItemID.SpellTome,ItemID.MagicMirror];
    private static readonly Color[] LevelColors=[new(113,225,198),new(125,201,255),new(201,171,255),new(255,208,115)];
    private static readonly int[] TopicIcons=[ItemID.Feather,ItemID.TreasureMap,ItemID.GoldHelmet,ItemID.Chest,
        ItemID.SuspiciousLookingEye,ItemID.MagicMirror,ItemID.GoldWatch];
    private static readonly Color MutedInk=new(183,201,230);
    private static void DrawOptionIcon(SpriteBatch sb,int id,int x,int y,int side)=>
        VanillaWikiTheme.DrawNativeIcon(sb,new(WikiIconKind.Item,id),new(x-side/2,y-side/2,side,side));
    private static void Ink(SpriteBatch sb,string text,int x,int y,Color color,float scale=.78f)=>
        VanillaWikiTheme.DrawBorderedText(sb,text,new Vector2(x,y),color,scale);

    private abstract class PickerAction(Action action):UIElement
    {
        public override void LeftClick(UIMouseEvent e)
        {
            base.LeftClick(e);
            if(AdventureLayout.ContainsVisible(this,e.MousePosition.ToPoint()))action();
        }
    }

    private sealed class QuestionBar(AdventureChatView owner):PickerAction(()=>{
        if(owner.questionMenu==null)owner.OpenQuestionMenu();else owner.CloseQuestionMenu();
    })
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            int depth=owner.selection.SafeDepth;
            DrawOptionIcon(sb,LevelIcons[depth],r.X+15,r.Center.Y,23);
            string title=owner.Full?WikiUi.T("回答方式","Reply style"):WikiUi.T("提问选项","Question options");
            string value=Caption(owner.selection);
            int x=r.X+32;
            int labelWidth=(int)VanillaWikiTheme.MeasureText(title,.72f).X+12;
            if(labelWidth+VanillaWikiTheme.MeasureText(value,.78f).X<=r.Right-x-25)
            {
                Ink(sb,title,x,r.Y+9,IsMouseHovering?Color.White:MutedInk,.72f);
                x+=labelWidth;
            }
            value=VanillaWikiTheme.FitSearchText(value,Math.Max(36,r.Right-x-25),.78f);
            if(IsMouseHovering && value!=Caption(owner.selection))WikiHover.Offer(this,null,Caption(owner.selection));
            Ink(sb,value,x,r.Y+8,IsMouseHovering?WikiChrome.Gold:LevelColors[depth]);
            int arrow=x+(int)VanillaWikiTheme.MeasureText(value,.78f).X+13;
            bool open=owner.questionMenu!=null;
            for(int k=-4;k<=4;k++)
                sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(arrow+k,r.Center.Y+(open?2-Math.Abs(k):Math.Abs(k)-2),2,2),
                    IsMouseHovering?WikiChrome.Gold:MutedInk);
        }
    }

    private sealed class DirectSwitch(string label,Func<bool> value,Action change):PickerAction(change)
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            bool on=value();
            var px=TextureAssets.MagicPixel.Value;
            Color bg=on?new Color(40,139,126):new Color(69,83,122);
            int y=r.Center.Y,x=r.Right-43;
            if(IsMouseHovering)bg=Color.Lerp(bg,Color.White,.15f);
            // Short stepped ends keep the thumb legible at fractional UI scales.
            sb.Draw(px,new Rectangle(x+4,y-9,27,18),bg);
            sb.Draw(px,new Rectangle(x+1,y-6,33,12),bg);
            sb.Draw(px,new Rectangle(x,y-3,35,6),bg);
            int knob=x+(on?25:10);
            Color cap=on?new Color(187,255,220):Color.White;
            sb.Draw(px,new Rectangle(knob-6,y-4,12,8),cap);
            sb.Draw(px,new Rectangle(knob-4,y-6,8,12),cap);
            if(r.Width<90)return;
            float scale=Math.Min(.74f,(r.Width-51)/Math.Max(1,VanillaWikiTheme.MeasureText(label,1).X));
            int tx=x-9-(int)VanillaWikiTheme.MeasureText(label,scale).X;
            Ink(sb,label,tx,y-8,IsMouseHovering?WikiChrome.Gold:on?LevelColors[0]:MutedInk,scale);
            if(IsMouseHovering)WikiHover.Offer(this,null,on?WikiUi.T("按默认选项直接发送","Send with my saved choices"):WikiUi.T("每次发送前再选","Let me choose before sending"));
        }
    }

    private sealed class QuestionMenu(AdventureChatView owner,AiQuestionOptions original,bool once):UIElement
    {
        private int w,h,panelWidth,panelHeight;
        private AiQuestionOptions current=original;
        private bool remember=owner.direct;
        private bool topicList;
        private Rectangle Box(Rectangle r)=>new(once?r.Center.X-panelWidth/2:r.X+6,
            once?r.Center.Y-panelHeight/2:r.Bottom-panelHeight,panelWidth,panelHeight);
        private void ToggleTopics()
        {
            topicList=!topicList;Build();Recalculate();
        }
        internal void Arrange(int width,int height)
        {
            if(w==width && h==height || width<120 || height<140)return;
            w=width;h=height;
            Width.Set(w,0);Height.Set(once || h<240?h:h-74,0);
            Build();
        }
        private void Build()
        {
            RemoveAllChildren();
            int span=(int)Height.Pixels;
            panelWidth=Math.Min(w-12,once?470:424);
            bool compact=span<260;
            int heading=once && span>=230?62:38;
            int topic=owner.Full?0:span<200?24:compact?30:36;
            int footer=once?53:7;
            int levels=owner.Full?4:3;
            int desired=heading+(topicList?7*35:topic+levels*58)+footer;
            panelHeight=Math.Min(span,desired);
            var r=Box(new Rectangle(0,0,w,span));
            int left=r.X+9,inner=r.Width-18,y=r.Y+heading;
            if(topicList)
            {
                AdventureLayout.Place(this,new MenuLink(WikiUi.T("‹ 返回","‹ Back"),ToggleTopics),r.Right-84,r.Top+5,74,28);
                // A short popup uses two columns and keeps every topic in reach.
                int space=panelHeight-heading-7;
                int cols=space<7*29?2:1;
                int rows=(TopicIcons.Length+cols-1)/cols;
                int step=Math.Min(38,space/rows);
                for(int i=0;i<TopicIcons.Length;i++)
                {
                    int n=i-1;
                    AdventureLayout.Place(this,new TopicRow(n,n==current.SafeTopic,()=>{
                        current=current with {Topic=n};
                        if(!once)SaveSelection();
                        ToggleTopics();
                    }),left+i%cols*(inner/cols),y+i/cols*step,inner/cols,step);
                }
                return;
            }
            if(!owner.Full)
            {
                AdventureLayout.Place(this,new TopicRow(current.SafeTopic,false,ToggleTopics,true),left,y,inner,topic);
                y+=topic;
            }
            int available=r.Bottom-footer-y;
            for(int i=0;i<levels;i++)
            {
                int n=i;
                AdventureLayout.Place(this,new DepthRow(i,()=>n==current.SafeDepth,()=>{
                    current=current with {Depth=n};
                    if(once)return;
                    SaveSelection();owner.CloseQuestionMenu();owner.input.Focus();
                }),left,y+i*available/levels,inner,(i+1)*available/levels-i*available/levels);
            }
            if(!once)return;
            int line=r.Bottom-44;
            AdventureLayout.Place(this,new DirectSwitch(WikiUi.T("以后直接发送","Send directly next time"),()=>remember,()=>remember=!remember),
                left,line,Math.Min(154,inner-175),34);
            AdventureLayout.Place(this,new MenuLink(WikiUi.T("取消","Cancel"),()=>{
                owner.CloseQuestionMenu();owner.input.Focus();
            }),r.Right-187,line,66,34);
            AdventureLayout.Place(this,new SendChoice(()=>CanSend,Confirm),r.Right-118,line,105,34);
        }
        private bool CanSend=>!string.IsNullOrWhiteSpace(current.Question(owner.waiting??""));
        private void SaveSelection()
        {
            owner.selection=current.ForMode(owner.mode);owner.direct=remember;
            owner.StoreOptions();owner.revision=-1;
        }
        private void Confirm()
        {
            if(!CanSend)return;
            if(remember)SaveSelection();
            owner.CompleteQuestion(owner.waiting??"",current);
        }
        public override void LeftClick(UIMouseEvent e)
        {
            base.LeftClick(e);
            if(!once && e.Target==this && !Box(GetDimensions().ToRectangle()).Contains(e.MousePosition.ToPoint()))
                owner.CloseQuestionMenu();
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            if(panelWidth<100)return;
            var bounds=GetDimensions().ToRectangle();
            var px=TextureAssets.MagicPixel.Value;
            if(once)sb.Draw(px,bounds,Color.Black*.52f);
            var r=Box(bounds);
            sb.Draw(px,new Rectangle(r.X+3,r.Y+4,r.Width,r.Height),Color.Black*.35f);
            VanillaWikiTheme.DrawVanillaBox(sb,r,new Color(23,35,67),new Color(76,104,160),null,1);
            string title=topicList?WikiUi.T("选择快捷问题","Choose a shortcut"):once?WikiUi.T("本次回答","This answer"):
                owner.Full?WikiUi.T("回答方式","Reply style"):WikiUi.T("提问选项","Question options");
            Ink(sb,title,r.X+17,r.Y+10,WikiChrome.Gold,.86f);
            if(!topicList)
            {
                string hint=once?WikiUi.T("仅这一次","Just this once"):WikiUi.T("自动保存","Auto-save");
                if(once && remember)hint=WikiUi.T("设为默认","Save as default");
                int hx=r.Right-17-(int)VanillaWikiTheme.MeasureText(hint,.66f).X;
                Ink(sb,hint,hx,r.Y+13,remember&&once?LevelColors[0]:MutedInk,.66f);
            }
            bool previewVisible=once && h>=230;
            if(previewVisible)
            {
                string preview=string.IsNullOrWhiteSpace(owner.waiting)?WikiUi.T("选个问题，或返回自己写","Pick a question or write your own"):owner.waiting.ReplaceLineEndings(" ");
                Ink(sb,VanillaWikiTheme.FitSearchText(preview,r.Width-34,.74f),r.X+17,r.Y+35,MutedInk,.74f);
            }
            sb.Draw(px,new Rectangle(r.X+13,r.Y+(previewVisible?59:36),r.Width-26,1),WikiChrome.Steel*.6f);
            if(once && !topicList)sb.Draw(px,new Rectangle(r.X+13,r.Bottom-53,r.Width-26,1),WikiChrome.Steel*.6f);
        }
    }

    private static void Tick(SpriteBatch sb,int x,int y)
    {
        for(int i=0;i<5;i++)sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(x+i-7,y+i,3,3),WikiChrome.Gold);
        for(int i=0;i<10;i++)sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(x+i-3,y+4-i,3,3),WikiChrome.Gold);
    }
    private sealed class DepthRow(int index,Func<bool> chosen,Action select):PickerAction(select)
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r=GetDimensions().ToRectangle();
            bool active=chosen();
            var px=TextureAssets.MagicPixel.Value;
            if(active||IsMouseHovering)
            {
                sb.Draw(px,new Rectangle(r.X,r.Y+2,r.Width,r.Height-4),active?new Color(45,68,111):new Color(35,53,91));
                if(active)sb.Draw(px,new Rectangle(r.X,r.Y+6,3,r.Height-12),WikiChrome.Gold);
            }
            int y=r.Center.Y;
            DrawOptionIcon(sb,LevelIcons[index],r.X+28,y,Math.Min(32,r.Height-5));
            int x=r.X+54;
            bool tall=r.Height>=45;
            Ink(sb,Level(index),x,y-(tall?19:9),active?WikiChrome.Gold:LevelColors[index],.82f);
            string hint=LevelHint(index);
            int hx=tall?x:x+Math.Max(82,(int)VanillaWikiTheme.MeasureText(Level(index),.82f).X+12);
            float scale=tall?.68f:.63f;
            int room=r.Right-hx-36;
            bool fits=room>=VanillaWikiTheme.MeasureText(hint,scale).X;
            if(fits)Ink(sb,hint,hx,tall?y+3:y-7,MutedInk,scale);
            else if(IsMouseHovering)WikiHover.Offer(this,null,hint);
            if(active)Tick(sb,r.Right-24,y);
        }
    }
    private sealed class TopicRow(int topic,bool chosen,Action click,bool summary=false):PickerAction(click)
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            if(chosen||IsMouseHovering)sb.Draw(TextureAssets.MagicPixel.Value,r,WikiChrome.Hover);
            int y=r.Center.Y;
            DrawOptionIcon(sb,TopicIcons[topic+1],r.X+17,y,22);
            string label=topic<0?WikiUi.T("自由提问","Free question"):Topic(topic);
            if(summary)label=WikiUi.T("快捷问题   ·   ","Quick question   ·   ")+label;
            float scale=Math.Min(.73f,Math.Max(1,r.Width-64)/VanillaWikiTheme.MeasureText(label,1).X);
            Ink(sb,label,r.X+35,y-8,chosen?WikiChrome.Gold:summary?LevelColors[1]:Color.White,scale);
            if(chosen)Tick(sb,r.Right-18,y);
            if(summary)WikiChrome.Arrow(sb,r.Right-16,y,1,LevelColors[1]);
        }
    }
    private sealed class MenuLink(string text,Action click):PickerAction(click)
    {
        protected override void DrawSelf(SpriteBatch sb)=>WikiChrome.Label(sb,text,GetDimensions().ToRectangle(),
            IsMouseHovering?Color.White:MutedInk);
    }
    private sealed class SendChoice(Func<bool> enabled,Action send):PickerAction(send)
    {
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            bool ok=enabled();
            VanillaWikiTheme.DrawVanillaBox(sb,r,!ok?WikiChrome.Deep:IsMouseHovering?new Color(32,113,116):new Color(31,86,98),
                ok?LevelColors[0]:WikiChrome.Steel,null,1);
            WikiChrome.Label(sb,WikiUi.T("确认发送","Send now"),r,ok?Color.White:MutedInk,.8f);
        }
    }
}
