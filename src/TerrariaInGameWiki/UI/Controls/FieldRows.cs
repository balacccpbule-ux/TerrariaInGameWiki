using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;
namespace TerrariaInGameWiki.UI;

internal sealed class FieldTabs:UIElement,IReflowableElement
{
    private readonly string[] tabs;
    private readonly int active;
    private readonly Action<int> change;
    private int columns;
    public FieldTabs(string[] tabs,int active,Action<int> change){
        this.tabs=tabs;this.active=active;this.change=change;Width.Set(0,1);Reflow(600);
    }
    public float Reflow(float width){
        columns=Math.Clamp((int)(width/90),1,tabs.Length);
        int h=32*((tabs.Length+columns-1)/columns);
        Height.Set(h,0);return h;
    }
    private Rectangle Cell(int i){
        var r=GetDimensions().ToRectangle();
        return new(r.X+i%columns*r.Width/columns,r.Y+i/columns*32,r.Width/columns-1,30);
    }
    public override void LeftClick(UIMouseEvent evt){
        base.LeftClick(evt);
        for(int i=0;i<tabs.Length;i++)if(Cell(i).Contains(evt.MousePosition.ToPoint())){change(i);return;}
    }
    protected override void DrawSelf(SpriteBatch sb){
        var px=TextureAssets.MagicPixel.Value;
        for(int i=0;i<tabs.Length;i++){
            var r=Cell(i);bool hover=IsMouseHovering&&r.Contains(Main.MouseScreen.ToPoint());
            sb.Draw(px,r,(hover?WikiChrome.Hover:i==active?WikiChrome.Active:WikiChrome.Deep)*VanillaWikiTheme.SurfaceAlpha);
            if(i==active)sb.Draw(px,new Rectangle(r.X+4,r.Bottom-3,r.Width-8,3),WikiChrome.Gold);
            var scale=Math.Min(.77f,(r.Width-5)/Math.Max(1f,VanillaWikiTheme.MeasureText(tabs[i],1).X));
            WikiChrome.Label(sb,tabs[i],r,i==active?WikiChrome.Gold:Color.White,scale);
        }
    }
}

internal sealed class FieldInputRow:UIElement,IReflowableElement
{
    private readonly WikiIconRef icon;
    private readonly string name;
    private readonly long need,owned,supply;
    private readonly Action show;
    internal FieldInputRow(int id,string name,long need,long owned,long supply,Action show){
        icon=new(WikiIconKind.Item,RuntimeId:id);this.name=name;this.need=need;this.owned=owned;this.supply=supply;this.show=show;
        Width.Set(0,1);Reflow(600);
    }
    public float Reflow(float width){Height.Set(44,0);return 44;}
    public override void LeftClick(UIMouseEvent evt){base.LeftClick(evt);show();}
    protected override void DrawSelf(SpriteBatch sb){
        var r=GetDimensions().ToRectangle();
        WikiChrome.ListTile(sb,r,false,IsMouseHovering);
        VanillaWikiTheme.DrawNativeIcon(sb,icon,new(r.X+6,r.Y+4,36,36),true,false);
        var color=supply>=need?Color.Aquamarine:owned>=need?Color.Wheat:new Color(255,165,143);
        int side=Math.Min(220,r.Width/2);
        string amount=$"{need}   /   {owned}   /   {supply}";
        var scale=Math.Min(.79f,(side-12)/Math.Max(1f,VanillaWikiTheme.MeasureText(amount,1).X));
        int left=r.Right-side;
        WikiChrome.Label(sb,amount,new(left,r.Y,side,34),color,scale);
        var bar=new Rectangle(left+8,r.Bottom-8,side-16,3);
        var px=TextureAssets.MagicPixel.Value;
        sb.Draw(px,bar,WikiChrome.Deep);
        if(need>0){
            sb.Draw(px,bar with {Width=(int)(bar.Width*Math.Min(1d,(double)owned/need))},Color.Wheat);
            sb.Draw(px,bar with {Width=(int)(bar.Width*Math.Min(1d,(double)supply/need))},Color.Aquamarine);
        }
        VanillaWikiTheme.DrawBorderedText(sb,SourcePresentation.Fit(name,Math.Max(10,left-r.X-61),.8f),new(r.X+52,r.Y+12),Color.White,.8f);
    }
}
