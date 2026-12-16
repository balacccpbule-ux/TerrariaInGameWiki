using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class OutfitSourceTab(string mod,string label,bool active,Action select):UIElement
{
    internal string Label=>label;
    public override void LeftClick(UIMouseEvent evt)
    {
        base.LeftClick(evt);
        if(AdventureLayout.ContainsVisible(this,evt.MousePosition.ToPoint()))select();
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        var rect=GetDimensions().ToRectangle();
        bool over=IsMouseHovering && AdventureLayout.ContainsVisible(this,Main.MouseScreen.ToPoint());
        sb.Draw(TextureAssets.MagicPixel.Value,rect,active?WikiChrome.Active:over?WikiChrome.Hover:WikiChrome.Deep);
        if(active)VanillaWikiTheme.DrawActiveUnderline(sb,rect,WikiChrome.Gold,2);
        int space=rect.Width>=82?26:0;
        float scale=Math.Min(.78f,Math.Max(1,rect.Width-space-8)/Math.Max(1,VanillaWikiTheme.MeasureText(label,1).X));
        int w=(int)VanillaWikiTheme.MeasureText(label,scale).X;
        int x=rect.Center.X-(w+space)/2;
        if(space>0)SourcePresentation.Icon(sb,mod,new Rectangle(x,rect.Center.Y-11,20,20));
        WikiChrome.Label(sb,label,new Rectangle(x+space,rect.Top,w,rect.Height),active||over?WikiChrome.Gold:VanillaWikiTheme.TextPrimary,scale);
        if(over)WikiHover.Offer(this,null,label+" · "+mod+"\n按当前世界进度查看离线配装。");
    }
}

internal sealed class OutfitPanel(Outfit outfit,string role,int selected,OutfitMode mode,bool scanning,bool partial,
    Action<int> choose,Action<int> inspect):UIElement,IReflowableElement
{
    private int columns,cell;
    private const int Start=54,Gap=5;
    private static readonly Color Mint=new(134,234,194),Sky=new(136,205,255);
    public float Reflow(float availableWidth)
    {
        columns=availableWidth>=845?5:availableWidth>=660?4:3;
        if(mode==OutfitMode.Overview)columns=Math.Min(5,Math.Max(3,(int)(availableWidth/127)));
        cell=mode==OutfitMode.Full?93:74;
        float height=Start+(outfit.Parts.Length+columns-1)/columns*cell+49;
        Width.Set(availableWidth,0);Height.Set(height,0);return height;
    }
    private Rectangle Tile(Rectangle r,int i)
    {
        int col=i%columns,w=r.Width-15;
        return new(r.X+10+col*w/columns,r.Y+Start+i/columns*cell,(col+1)*w/columns-col*w/columns-Gap,cell-Gap);
    }
    private void OnTap(UIMouseEvent e,bool open)
    {
        var pt=e.MousePosition.ToPoint();
        if(columns<1||!AdventureLayout.ContainsVisible(this,pt))return;
        var r=GetDimensions().ToRectangle();
        for(int i=0;i<outfit.Parts.Length;i++)
            if(Tile(r,i).Contains(pt)){if(open)inspect(i);else choose(i);return;}
    }
    public override void LeftClick(UIMouseEvent e){base.LeftClick(e);OnTap(e,false);}
    public override void RightClick(UIMouseEvent e){base.RightClick(e);OnTap(e,true);}
    private static string Caption(OutfitSlot slot)=>slot switch{
        OutfitSlot.Main=>"主手",OutfitSlot.Backup=>"备用",OutfitSlot.Head=>"头部",
        OutfitSlot.Body=>"上装",OutfitSlot.Legs=>"腿部",_=>"饰品"};
    protected override void DrawSelf(SpriteBatch sb)
    {
        if(columns<1)return;
        Rectangle r=GetDimensions().ToRectangle();
        var gold=WikiChrome.Gold;
        var px=TextureAssets.MagicPixel.Value;
        VanillaWikiTheme.DrawVanillaBox(sb,r,WikiChrome.Deep,WikiChrome.Steel);
        void Text(string s,int x,int y,int max,Color c,float scale=.74f)
        {
            VanillaWikiTheme.DrawBorderedText(sb,VanillaWikiTheme.FitSearchText(s,max,scale),new(x,y),c,scale);
        }
        Text(outfit.Preset.Name+"  ·  "+role+"配装",r.X+16,r.Y+11,r.Width-260,gold,.91f);
        string count=scanning?"正在核对库存":$"{(partial?"已核实":"已备齐")}  {outfit.Owned} / {outfit.Total}";
        if(outfit.Skipped>0)count+=$"  ·  {outfit.Skipped} 未列出";
        WikiChrome.Label(sb,count,new(r.Right-242,r.Y+4,238,30),Mint,.76f);
        sb.Draw(px,new Rectangle(r.X+15,r.Y+39,r.Width-30,4),WikiChrome.Row);
        sb.Draw(px,new Rectangle(r.X+15,r.Y+39,(r.Width-30)*outfit.Owned/Math.Max(1,outfit.Total),4),Mint);
        Point mouse=Main.MouseScreen.ToPoint();
        for(int i=0;i<outfit.Parts.Length;i++)
        {
            var p=outfit.Parts[i];var entry=p.Choice.Entry;
            Rectangle a=Tile(r,i);
            bool hover=IsMouseHovering && a.Contains(mouse);
            Color status=p.Owned?Mint:p.Choice.IngredientsReady?Sky:VanillaWikiTheme.TextSecondary;
            WikiChrome.Button(sb,a,true,hover,i==selected);
            int icon=cell==93?39:32;
            VanillaWikiTheme.DrawNativeIcon(sb,entry.PrimaryIcon,new(a.X+8,a.Y+6,icon,icon));
            Text(Caption(p.Slot)+(p.Alternatives>1?"  ›":""),a.X+icon+15,a.Y+7,a.Width-icon-18,i==selected?gold:Sky,.68f);
            if(mode==OutfitMode.Full)
            {
                Text(entry.Title,a.X+8,a.Y+45,a.Width-16,VanillaWikiTheme.TextPrimary,.77f);
                Text(p.State,a.X+8,a.Bottom-23,a.Width-16,status,.69f);
            }
            else
            {
                Text(p.State,a.X+icon+15,a.Y+25,a.Width-icon-19,status,.63f);
                Text(entry.Title,a.X+8,a.Bottom-24,a.Width-16,VanillaWikiTheme.TextPrimary,.74f);
            }
            if(hover)WikiHover.Offer(this,entry.PrimaryIcon,entry.Title+" · "+p.State+"\n左键选择，右键查百科");
        }
        var part=outfit.Parts[selected];
        string origin=part.Choice.Entry.SourceMod=="Terraria"?"原版":part.Choice.Entry.SourceMod;
        string inventory=part.Choice.Stored>0?"  ·  仓库 ×"+part.Choice.Stored:part.Choice.Personal>0?"  ·  随身 ×"+part.Choice.Personal:"";
        Text($"{part.Choice.Entry.Title}   ·   {origin}   ·   {part.State}{inventory}",r.X+14,r.Bottom-46,r.Width-26,gold,.79f);
        string note=scanning?"正在扫描，数量可能变化":partial?"部分库存未知，入板按已核实数量计算":
            "左键选择，右键查百科。换防具时会一起更换三件。";
        Text(note,r.X+14,r.Bottom-24,r.Width-26,VanillaWikiTheme.TextSecondary,.68f);
    }
}
