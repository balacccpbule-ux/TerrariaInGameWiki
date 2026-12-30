using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiMainUIState
{
    private sealed class WelcomeBannerCard : UIElement, IReflowableElement
    {
        private readonly string title = WikiUi.T("泰拉瑞亚游戏内百科", "Terraria In-Game Wiki");
        private readonly string stats, shortStats;
        private readonly Asset<Texture2D>? book;
        private string[] lines = [];
        private int left;
        private int shade;
        private float scale;

        public WelcomeBannerCard(int totalCount, int offlineCount)
        {
            stats = WikiUi.Format("离线攻略  {0:N0} 篇    ·    游戏与模组数据  {1:N0} 条","{0:N0} offline articles (ZH)    ·    {1:N0} game & mod entries",offlineCount,totalCount);
            shortStats = WikiUi.Format("攻略 {0:N0} 篇   ·   数据 {1:N0} 条","{0:N0} guides   ·   {1:N0} entries",offlineCount,totalCount);
            if (ModContent.HasAsset("TerrariaInGameWiki/icon"))
                book = ModContent.Request<Texture2D>("TerrariaInGameWiki/icon", AssetRequestMode.ImmediateLoad);
        }

        public float Reflow(float availableWidth)
        {
            left = book != null && availableWidth >= 406 ? 103 : 16;
            int limit = (int)availableWidth - left - 14;
            scale = Math.Min(availableWidth<600 ? 1.04f : 1.25f, limit / Math.Max(1f, VanillaWikiTheme.MeasureText(title,1).X));
            lines = AdventureLayout.Wrap(availableWidth<625 ? shortStats : stats,limit,.78f);
            shade = left + (int)Math.Max(VanillaWikiTheme.MeasureText(title,scale).X,
                lines.Max(line=>VanillaWikiTheme.MeasureText(line,.78f).X));
            float h = Math.Max(availableWidth >= 580 ? 132 : 106, 68 + lines.Length * 20);
            Width.Set(availableWidth,0);
            Height.Set(h,0);
            return h;
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r = GetDimensions().ToRectangle();
            if (r.Width < 16 || r.Height < 16) return;
            VanillaWikiTheme.DrawVanillaBox(sb, r, VanillaWikiTheme.HeaderBg, new Color(94,131,195));
            Rectangle inside = r;
            inside.Inflate(-2,-2);
            WikiHorizon.Draw(sb,inside,shade);
            if (left == 103 && book is { IsLoaded: true })
            {
                var stamp = new Rectangle(r.X+18,r.Center.Y-35,70,70);
                VanillaWikiTheme.DrawVanillaBox(sb,stamp,WikiPalette.Classic?new Color(21,30,60):WikiChrome.Deep,new Color(220,171,87));
                stamp.Inflate(-3,-3);
                sb.Draw(book.Value,stamp,Color.White);
            }
            int x = r.X + left;
            int y = r.Center.Y - 16 - 10*lines.Length;
            VanillaWikiTheme.DrawBorderedText(sb,title,new Vector2(x,y),new Color(255,235,163),scale);
            y += 36;
            foreach (string line in lines)
            {
                VanillaWikiTheme.DrawBorderedText(sb,line,new Vector2(x,y),new Color(212,228,255),.78f);
                y += 20;
            }
        }
    }

    private sealed class WelcomeShortcutsGrid : UIElement, IReflowableElement
    {
        private readonly ShortcutCard[] cards;
        public WelcomeShortcutsGrid(string currentStageHeading,int pinnedTodoCount,int plannerNodeCount,
            Action onOpenStage,Action onOpenClassSetups,Action onOpenPlanner,Action onOpenTodo)
        {
            var options=new List<ShortcutCard>();
            if(WikiButtonsUI.Has(WikiButton.Progression))options.AddRange([
                new(WikiUi.T("时期推荐与配装","Stage & loadouts"),
                    WikiUi.Format("当前进度 · {0}","Current stage · {0}",currentStageHeading),
                    WikiUi.T("根据库存比较可用装备","Compare upgrades with your inventory"),
                    ItemID.Compass, new(255,213,114),onOpenStage),
                new(WikiUi.T("职业装备表","Class setups"),
                    WikiUi.T("9 个时期 · 5 种职业","9 stages · 5 classes"),
                    WikiUi.T("悬停看属性，点击查配方","Hover for stats or click for recipes"),
                    ItemID.HermesBoots,new(129,221,255),onOpenClassSetups)]);
            if(WikiButtonsUI.Has(WikiButton.Planner))options.Add(
                new(WikiUi.T("合成规划板","Planning board"),
                    WikiUi.Format("当前画板 · {0} 个节点","Current board · {0} nodes",plannerNodeCount),
                    WikiUi.T("展开合成树，追踪缺少的材料","Map recipes and find missing materials"),
                    ItemID.GPS,new(200,174,255),onOpenPlanner));
            if(WikiButtonsUI.Has(WikiButton.Todo))options.Add(
                new(WikiUi.T("待办任务","Tasks"),
                    WikiUi.Format("屏幕追踪 · {0} 项未完成","Tracking · {0} still to do",pinnedTodoCount),
                    WikiUi.T("查看目标、进度和材料清单","Review goals, progress and materials"),
                    ItemID.GoldWatch,new(118,236,187),onOpenTodo));
            cards=options.ToArray();
            foreach(var card in cards) Append(card);
        }

        public float Reflow(float availableWidth)
        {
            int cols=availableWidth>=480 && cards.Length>1?2:1;
            const int gap=10;
            float cardWidth=(availableWidth-gap*(cols-1))/cols;
            float cardHeight=cards.Max(c=>c.Measure(cardWidth,cols==1 || cardWidth<266));
            for(int i=0;i<cards.Length;i++)
            {
                cards[i].Left.Set(i%cols*(cardWidth+gap),0);
                cards[i].Top.Set(i/cols*(cardHeight+gap),0);
                cards[i].Width.Set(i==cards.Length-1 && i%cols==0?availableWidth:cardWidth,0);
                cards[i].Height.Set(cardHeight,0);
            }
            float total=((cards.Length+cols-1)/cols)*(cardHeight+gap)-gap;
            Width.Set(availableWidth,0);
            Height.Set(total,0);
            return total;
        }

        private sealed class ShortcutCard(string title,string info,string hint,int id,Color accent,Action click) : UIElement
        {
            private readonly WikiIconRef icon=new(WikiIconKind.Item,id);
            private string[] text=[];
            private bool compact;
            private float titleScale;
            public float Measure(float width,bool singleColumn)
            {
                compact=singleColumn;
                float available=width-(compact?78:96);
                titleScale=Math.Min(.94f,available/Math.Max(1,VanillaWikiTheme.MeasureText(title,1).X));
                text=AdventureLayout.Wrap(compact ? info : info+"\n"+hint,available,.73f);
                return Math.Max(compact?62:88,42+text.Length*19);
            }
            public override void LeftClick(UIMouseEvent e)
            {
                base.LeftClick(e);
                SoundEngine.PlaySound(SoundID.MenuTick);
                click();
            }
            protected override void DrawSelf(SpriteBatch sb)
            {
                Rectangle r=GetDimensions().ToRectangle();
                Color fill=Color.Lerp(WikiPalette.Classic?new Color(32,47,90):WikiPalette.Current.Panel,accent,IsMouseHovering ? .20f : .055f);
                Color edge=IsMouseHovering?accent:Color.Lerp(WikiPalette.Classic?new(51,74,126):WikiChrome.Steel,accent,.18f);
                VanillaWikiTheme.DrawVanillaBox(sb,r,fill,edge,accent*.16f);
                int side=compact?34:46;
                Rectangle slot=new(r.X+(compact?10:15),r.Center.Y-side/2,side,side);
                VanillaWikiTheme.DrawVanillaBox(sb,slot,WikiPalette.Classic?new Color(22,32,66):WikiChrome.Deep,Color.Lerp(fill,accent,.5f),accent*.18f);
                slot.Inflate(-4,-4);
                VanillaWikiTheme.DrawNativeIcon(sb,icon,slot);
                int x=r.X+(compact?53:73), y=r.Center.Y-11-text.Length*9;
                VanillaWikiTheme.DrawBorderedText(sb,title,new(x,y),accent,titleScale);
                for(int i=0;i<text.Length;i++)
                    VanillaWikiTheme.DrawBorderedText(sb,text[i],new(x,y+26+19*i),
                        i==0?VanillaWikiTheme.TextPrimary:VanillaWikiTheme.TextSecondary,.73f);
                WikiChrome.Arrow(sb,r.Right-(IsMouseHovering?11:14),r.Center.Y,1,IsMouseHovering?accent:edge);
                if(compact && IsMouseHovering) WikiHover.Offer(this,null,hint);
            }
        }
    }

    private sealed class WelcomeHints : UIElement, IReflowableElement
    {
        private readonly (string Key,string Caption,string Hint)[] rows=[
            (WikiKeybinds.Label(nameof(WikiKeybinds.ToggleWiki)),WikiUi.T("开关百科","Toggle wiki"),WikiUi.T("再按一次关闭，点搜索框输入","Press again to close. Click to search.")),
            (WikiKeybinds.Label(nameof(WikiKeybinds.QuickSearch)),WikiUi.T("便携速查","Quick search"),WikiUi.T("再按一次关闭，留空看待办","Press again to close. Leave blank for tasks.")),
            (WikiKeybinds.Label(nameof(WikiKeybinds.InspectUnderCursor)),WikiUi.T("光标直查","Inspect"),WikiUi.T("指向物品、生物、增益或物块","Point to an item, NPC, buff or tile")),
            ("@",WikiUi.T("选择模组","Filter by mod"),WikiUi.T("@魔法存储 存储核心","@MagicStorage Storage Heart")),
            ("#",WikiUi.T("搜物品说明","Search tips"),WikiUi.T("#移动速度","#movement speed")),
            (WikiUi.T("拼","Aa"),WikiUi.T("首字母","Initials"),WikiUi.T("输入 tdj 找到天顶剑","Search by name or pinyin"))
        ];
        private bool twoColumns;
        private readonly List<(Rectangle Box,string Key,string[] Lines)> labels=[];
        public float Reflow(float availableWidth)
        {
            labels.Clear();
            twoColumns=availableWidth>=720;
            int col=twoColumns?(int)availableWidth/2:(int)availableWidth;
            int bottom=0;
            for(int i=0;i<rows.Length;i++)
            {
                if(twoColumns && i==3) bottom=0;
                string key=rows[i].Key;
                int keyW=Math.Clamp((int)Math.Ceiling(VanillaWikiTheme.MeasureText(key,.74f).X)+12,30,Math.Min(100,col/2));
                int w=col-keyW-36;
                string[] lines=AdventureLayout.WrapWords(rows[i].Caption+"   ·   "+rows[i].Hint,w,.73f);
                int h=Math.Max(36,lines.Length*19+10);
                labels.Add((new Rectangle((twoColumns && i>=3?col:0)+8,bottom,keyW,h),
                    VanillaWikiTheme.FitSearchText(key,keyW-6,.74f),lines));
                bottom+=h;
            }
            int height=labels.Max(l=>l.Box.Bottom);
            Width.Set(availableWidth,0);
            Height.Set(height,0);
            return height;
        }
        protected override void DrawSelf(SpriteBatch sb)
        {
            var r=GetDimensions().ToRectangle();
            if(twoColumns)sb.Draw(TextureAssets.MagicPixel.Value,new Rectangle(r.Center.X-6,r.Y+4,1,r.Height-8),VanillaWikiTheme.DividerColor);
            for(int i=0;i<labels.Count;i++)
            {
                var (box,key,lines)=labels[i];
                box.Offset(r.X,r.Y);
                Rectangle keycap=new(box.X,box.Center.Y-12,box.Width,24);
                Color color=i<3?new(255,222,137):new(136,228,247);
                VanillaWikiTheme.DrawVanillaBox(sb,keycap,WikiPalette.Classic?new Color(23,36,70):WikiChrome.Deep,Color.Lerp(WikiPalette.Classic?new(52,66,122):WikiChrome.Steel,color,.42f));
                WikiChrome.Label(sb,key,keycap,color,.74f);
                if(key!=rows[i].Key && keycap.Contains(Main.MouseScreen.ToPoint()))WikiHover.Offer(this,null,rows[i].Key);
                int y=box.Center.Y-lines.Length*9+2;
                foreach(var line in lines)
                {
                    VanillaWikiTheme.DrawBorderedText(sb,line,new Vector2(box.Right+10,y),VanillaWikiTheme.TextSecondary,.73f);
                    y+=19;
                }
            }
        }
    }
}
