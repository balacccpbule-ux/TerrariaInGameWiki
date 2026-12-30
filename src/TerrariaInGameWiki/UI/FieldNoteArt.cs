using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem
{
    private bool readingNote;
    private bool notePressed;
    private bool pendingTips;
    private bool checkedOpacity;

    private void CheckAppearance()
    {
        if(checkedOpacity)return;
        checkedOpacity=true;
        try
        {
            if(!ModContent.GetInstance<WikiClientConfig>().ApplyOpacityDefaults())
                Mod.Logger.Warn("Could not save Wiki opacity defaults.");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            Mod.Logger.Warn("Could not update Wiki opacity. "+ex.Message);
        }
    }

    private void ShowUpdateTips()
    {
        // Independent of inventory space, character and world. Defer to any active modal or input.
        if(!pendingTips || boundFacade==null || IsWikiOpen || languagePrompt!=null || Main.playerInventory ||
            !Main.LocalPlayer.active || Main.LocalPlayer.dead || Main.LocalPlayer.talkNPC>=0 ||
            Main.inFancyUI || Main.ingameOptionsWindow || Main.mapFullscreen || Main.drawingPlayerChat ||
            Main.mouseLeft || Main.mouseRight || WikiTextField.Active!=null || pointerCapture!=null)return;
        pendingTips=false;
        WikiButtonsUI.NotifyOnce(Mod.Version,ReadFieldNote);
    }

    internal void ReadFieldNote()
    {
        if(Main.dedServ || Main.gameMenu)return;
        WikiTextField.Active?.Blur();
        pointerCapture=null;
        readingNote=true;
        notePressed=true; // wait for the opening click to be released
    }

    internal void CloseFieldNote()=>readingNote=false;

    private void UpdateFieldNote()
    {
        if(Main.LocalPlayer.dead || Main.inFancyUI || Main.ingameOptionsWindow){readingNote=false;return;}
        Main.LocalPlayer.mouseInterface=true;
        if(Main.netMode==NetmodeID.SinglePlayer && ModContent.GetInstance<WikiClientConfig>().AutoPauseInSingleplayer)
            Main.gamePaused=true;

        var mouse=Main.MouseScreen.ToPoint();
        bool pressed=Main.mouseLeft || Main.mouseRight;
        if(pressed && !notePressed)
        {
            var page=FieldNoteArt.Layout();
            if(Main.mouseLeft && page.Settings.Contains(mouse))
                OpenHotkeyConfig();
            else if(Main.mouseLeft && (page.Open.Contains(mouse) || page.Buttons.Contains(mouse) || page.Appearance.Contains(mouse)))
            {
                readingNote=false;
                CloseAiPlanner();
                CloseQuickSearch();
                if(!isOpen)OpenWiki(false);
                if(page.Appearance.Contains(mouse))mainState?.OpenAppearanceSettings();
                else if(page.Buttons.Contains(mouse))mainState?.OpenButtonSettings();
                else mainState?.SwitchTab(WikiMainUIState.MainTab.Wiki);
                wikiInterface?.ResetLasts();
            }
            else if(Main.mouseRight || page.Close.Contains(mouse) || !page.Sheet.Contains(mouse))
                readingNote=false;
        }
        notePressed=pressed;
    }
}

internal static class FieldNoteArt
{
    // Original pixel stamp. Use the same folded corner, blue bookmark and wax
    // seal for the inventory icon and the reader, without a global texture swap.
    private static readonly string[] Stamp=[
        "..############....",
        ".#lbbblwwwwwww#...",
        ".#wBCBlppppppwB#..",
        ".#wBCBpppppppwBB#.",
        ".#wBCBppppppp####.",
        ".#wBppppppppppps#.",
        ".#wppddddddpppps#.",
        ".#wpppppppppppps#.",
        ".#wppddddddddpps#.",
        ".#wpppppppppppps#.",
        ".#wppddddpp###ps#.",
        ".#wppppppp#rrr#s#.",
        ".#wpppppp#rhggr##.",
        ".#wpppppp#rgggr##.",
        ".#lsssssss#rrr###.",
        "..#########R#R#...",
        "..........#R#R#...",
        "..........##.##..."];
    private static readonly Color Ink=new(68,44,37), Sea=new(29,75,87), Umber=new(114,72,43);
    private static readonly Color Paper=new(255,237,194), Gold=new(255,209,105);
    private static Color Tint(char ch)=>ch switch
    {
        '#'=>new(56,35,47),'l'=>new(249,208,129),'w'=>new(255,255,223),'s'=>new(212,148,76),
        'b'=>new(105,207,208),'B'=>new(24,80,108),'C'=>new(56,155,168),'d'=>new(154,97,65),
        'R'=>new(148,41,44),'r'=>new(211,61,47),'g'=>Gold,'h'=>new(255,152,88),_=>Paper
    };

    internal static void DrawIcon(SpriteBatch sb,Vector2 center,float unit,Color light)
    {
        var px=TextureAssets.MagicPixel.Value;
        int X(int x)=>(int)MathF.Round(center.X+(x-9)*unit);
        int Y(int y)=>(int)MathF.Round(center.Y+(y-9)*unit);
        for(int y=0;y<Stamp.Length;y++)
        {
            var row=Stamp[y];
            for(int x=0;x<row.Length;)
            {
                int start=x;char c=row[x++];
                while(x<row.Length && row[x]==c)x++;
                if(c=='.')continue;
                var tint=Tint(c);
                sb.Draw(px,new Rectangle(X(start),Y(y),Math.Max(1,X(x)-X(start)),Math.Max(1,Y(y+1)-Y(y))),
                    new Color(tint.ToVector4()*light.ToVector4()));
            }
        }
    }

    internal readonly record struct Page(int X,int Y,float Scale)
    {
        internal Rectangle Rect(int x,int y,int w,int h)
        {
            float s=Scale;
            int L(int n)=>(int)MathF.Round(n*s);
            return new(X+L(x),Y+L(y),L(x+w)-L(x),L(y+h)-L(y));
        }
        internal Rectangle Sheet=>Rect(0,0,642,484);
        internal Rectangle Open=>Rect(46,402,99,44);
        internal Rectangle Appearance=>Rect(153,402,135,44);
        internal Rectangle Buttons=>Rect(296,402,92,44);
        internal Rectangle Settings=>Rect(396,402,100,44);
        internal Rectangle Close=>Rect(504,402,92,44);
    }

    internal static Page Layout()
    {
        float s=Math.Clamp(Math.Min((Main.screenWidth-24)/642f,(Main.screenHeight-30)/484f),0.1f,1f);
        return new((int)((Main.screenWidth-642*s)/2),(int)((Main.screenHeight-484*s)/2),s);
    }

    internal static void Draw(SpriteBatch sb,Point mouse)
    {
        var page=Layout();
        var px=TextureAssets.MagicPixel.Value;
        var font=FontAssets.MouseText.Value;
        var fold=new Color(191,132,69);
        var warm=new Color(238,197,132);
        void Box(int x,int y,int w,int h,Color c)=>sb.Draw(px,page.Rect(x,y,w,h),c);
        void Card(int x,int y,int w,int h,int inset,Color c)
        {
            Box(x+inset,y,w-2*inset,h,c);
            Box(x,y+inset,inset,h-2*inset,c);
            Box(x+w-inset,y+inset,inset,h-2*inset,c);
        }
        void Word(string text,int x,int y,int w,float size,Color tint,bool center=false)
        {
            var r=page.Rect(x,y,w,0);
            var measure=font.MeasureString(text);
            float scale=Math.Min(size*page.Scale,r.Width/Math.Max(1f,measure.X));
            float left=r.X+(center?(r.Width-measure.X*scale)/2:0);
            var pos=new Vector2(MathF.Round(left),MathF.Round(r.Y-measure.Y*scale/2+2*scale));
            sb.DrawString(font,text,pos,tint,0,Vector2.Zero,scale,SpriteEffects.None,0);
        }
        void Star(int x,int y,Color c)
        {
            Box(x-2,y-10,4,20,c);Box(x-9,y-2,18,4,c);Box(x-5,y-5,10,10,c);
        }
        string T(string cn,string en)=>WikiUi.T(cn,en);

        sb.Draw(px,new Rectangle(0,0,Main.screenWidth,Main.screenHeight),new Color(11,16,32)*0.58f);
        Card(7,10,642,484,9,new Color(18,12,26)*0.55f);
        Card(0,0,642,484,8,Ink);
        Card(4,4,634,476,6,fold);
        Card(7,7,628,466,5,warm);
        Card(11,11,620,458,4,Paper);
        Box(17,13,609,3,new Color(255,250,219));
        Box(14,17,3,445,new Color(255,248,215));
        Box(23,24,2,436,warm);Box(617,24,2,436,warm);
        Box(35,25,572,2,warm);Box(35,456,572,2,warm);
        // A woven ribbon hooked over the top edge.
        Box(48,-4,52,82,Ink);Box(51,-1,46,77,Sea);Box(55,1,3,75,new Color(70,148,146));
        Box(91,1,3,75,new Color(70,148,146));
        for(int row=0;row<6;row++)
        {
            Box(48,77+row*3,24-row*4,3,Ink);Box(76+row*4,77+row*3,24-row*4,3,Ink);
            if(row<5){Box(51,76+row*3,19-row*4,3,Sea);Box(78+row*4,76+row*3,19-row*4,3,Sea);}
        }
        Star(74,38,Gold);Box(72,36,4,4,Paper);
        Word(WikiFieldNote.Title,121,57,410,1.4f,Ink);
        DrawIcon(sb,page.Rect(565,60,1,1).Center.ToVector2(),3.05f*page.Scale,Color.White);
        Box(121,85,398,2,fold);Box(121,89,398,1,warm);
        Word(T("冒险家，把光标移到快捷栏或背包里的物品上。","Adventurer, point at an item in your hotbar or inventory."),46,119,550,0.95f,Umber);
        void Shortcut(int y,string action,string label,string hint)
        {
            var key=WikiKeybinds.Label(action);
            Card(46,y-18,88,38,4,new Color(17,48,62));
            Card(48,y-16,84,32,3,Sea);
            Box(53,y-14,74,2,new Color(65,130,139));
            Word(key,51,y,78,1.02f,Color.White,true);
            Word(label,150,y,109,0.94f,Sea);
            Word(hint,266,y,331,0.86f,Ink);
        }
        Shortcut(166,nameof(WikiKeybinds.InspectUnderCursor),T("光标查词","Inspect"),
            T("查看指向的物品、怪物或方块。","Look up an item, enemy or tile."));
        Shortcut(215,nameof(WikiKeybinds.ToggleWiki),T("打开百科","Full wiki"),
            T("按名称搜索，查配方、掉落和用途。","Search recipes, drops and uses by name."));
        Shortcut(264,nameof(WikiKeybinds.QuickSearch),T("便携速查","Quick search"),
            T("边探索边搜索，随时查看置顶待办。","Search and check pinned tasks as you go."));
        Box(46,300,207,2,warm);Box(389,300,207,2,warm);
        Word(T("试一试","Try it"),258,304,126,0.92f,Umber,true);
        Word(WikiButtonsUI.Has(WikiButton.BuildTree)
            ? T("搜「火把」，点「生成规划图」展开合成树。","Search for Torch and click Build tree to see its ingredients.")
            : T("搜「火把」，看看配方需要多少木材和凝胶。","Look up Torch to see how much wood and gel it takes."),46,330,551,0.88f,Ink);
        Word(T("配置 → 通用，换个配色，百科和画板的透明度可以分开调。",
            "Config → General. Pick a theme and adjust wiki and board opacity separately."),46,356,551,0.89f,Sea);
        Word(T("两处默认都是 50%。想少看几个按钮？试试顶栏的「轻便」。",
            "Both start at 50%. For fewer buttons, try Lite on the top bar."),46,381,551,0.85f,Umber);
        void Button(Rectangle rect,string text,bool primary)
        {
            bool hover=rect.Contains(mouse);
            var fill=primary?(hover?new Color(45,115,119):Sea):(hover?new Color(255,220,153):warm);
            VanillaWikiTheme.DrawVanillaBox(sb,rect,fill,primary?new Color(17,48,62):Umber,primary?new Color(85,147,152):Paper);
            float scale=Math.Min(0.94f*page.Scale,(rect.Width-10)/Math.Max(1f,font.MeasureString(text).X));
            var pos=rect.Center.ToVector2()-font.MeasureString(text)*scale/2;
            pos=new Vector2(MathF.Round(pos.X),MathF.Round(pos.Y+5*scale));
            sb.DrawString(font,text,pos,primary?Color.White:Ink,0,Vector2.Zero,scale,SpriteEffects.None,0);
        }
        Button(page.Open,T("打开百科","Open wiki"),false);
        Button(page.Appearance,T("配色与透明度","Appearance"),true);
        Button(page.Buttons,T("按钮设置","Buttons"),false);
        Button(page.Settings,T("快捷键","Key bindings"),false);
        Button(page.Close,T("收好纸条","Close"),false);
    }
}
