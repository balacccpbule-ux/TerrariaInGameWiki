using Microsoft.Xna.Framework;
using Terraria;
using static TerrariaInGameWiki.WikiUi;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem
{
    private int trackingItem;
    private int trackingStation=-1;
    private long stopTracking;
    private string? lastGoal;
    private int lastOwned=-1;
    private long goalCheck;
    private string? goalText;
    internal void LocateStock(int id,int station=-1)
    {
        trackingItem=id;trackingStation=station;
        stopTracking=Environment.TickCount64+18000;
        CloseWiki();
    }
    private void ResetField()
    {
        trackingItem=0;trackingStation=-1;stopTracking=0;lastGoal=goalText=null;lastOwned=-1;goalCheck=0;
    }
    private bool DrawFieldHud()
    {
        if(boundFacade is not {} f || Main.gameMenu || Main.mapFullscreen || Main.LocalPlayer.dead)return true;
        var now=Environment.TickCount64;
        var sb=Main.spriteBatch;
        float scale=Main.UIScale;
        int w=(int)(Main.screenWidth/scale),h=(int)(Main.screenHeight/scale);
        var pin=WikiButtonsUI.Has(WikiButton.FieldGuide)?f.Field.Book.Value.Goal:null;
        if(pin!=lastGoal){lastGoal=pin;lastOwned=-1;goalCheck=0;goalText=null;}
        if(pin!=null && !isOpen && !isQuickOpen && !isAiOpen && !Main.playerInventory)
        {
            if(now>=goalCheck){
                goalCheck=now+1000;
                if(f.Repository.GetById(pin) is {RuntimeData.Item:{} target} e){
                    var owned=f.PlanningMaterials().GetValueOrDefault(target.ItemId);
                    string change=owned>0?T("已持有","Owned"):T("待收集","Tracking");
                    if(lastOwned<=0 && lastOwned!=-1 && owned>0)Main.NewText(T("已获得目标物品 · ","Goal acquired · ")+e.Title,Color.Aquamarine);
                    lastOwned=owned;
                    goalText=e.Title+"  ×"+owned+"   ·   "+change;
                    if(owned==0 && FieldWorkshop.Check(target,f,1,f.Field.Book.Value.Priority).FirstOrDefault() is {} route)
                        goalText=e.Title+"   ·   "+(route.Kinds>0?T($"还差 {route.Kinds} 种材料",$"{route.Kinds} inputs short"):
                            route.Away.Length>0?T("前往 ","Find ")+f.TileDisplayName(route.Away[0]):
                            route.Blocked.Length>0?route.Blocked[0]:route.Direct?T("材料已齐","Materials ready"):T("检查仓储供料","Check stored inputs"));
                }
            }
            if(goalText!=null){
                int width=Math.Min(w/2,365);
                var r=new Rectangle(w-width-16,h-77,width,34);
                VanillaWikiTheme.DrawVanillaBox(sb,r,VanillaWikiTheme.HeaderBg,Color.CadetBlue);
                VanillaWikiTheme.DrawCenteredButtonText(sb,SourcePresentation.Fit(goalText,r.Width-18,.76f),r,
                    lastOwned>0?Color.Aquamarine:Color.Wheat,.76f);
            }
        }
        if(stopTracking<=now||isOpen||isAiOpen||isQuickOpen)return true;
        if(Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape)){stopTracking=0;return true;}
        var stock=f.GuideStock(false);
        var player=Main.LocalPlayer.Center;
        var targets=trackingStation>=0?stock.Stations.Where(s=>s.CraftsAt.Contains(trackingStation))
            .Select(s=>new StockPlace(s.Bounds,null,0)):stock.Locate(trackingItem);
        int shown=0;
        foreach(var hit in targets.OrderBy(s=>Vector2.DistanceSquared(player,new(s.Bounds.CenterX2*8,s.Bounds.CenterY2*8))).Take(6)){
            var pos=new Vector2(hit.Bounds.CenterX2*8,hit.Bounds.CenterY2*8);
            var screen=Vector2.Transform(pos-Main.screenPosition,Main.GameViewMatrix.TransformationMatrix)/scale;
            var center=new Vector2(w/2f,h/2f);
            var delta=screen-center;
            bool outside=screen.X<55||screen.X>w-55||screen.Y<52||screen.Y>h-35;
            if(outside){
                if(shown>0)continue;
                float k=Math.Min((center.X-61)/Math.Max(1,Math.Abs(delta.X)),(center.Y-58)/Math.Max(1,Math.Abs(delta.Y)));
                screen=center+delta*k;
            }
            float dist=Vector2.Distance(player,pos)/16;
            var r=new Rectangle((int)screen.X-48,(int)screen.Y-47,96,26);
            var color=hit.Count>0?Color.Aquamarine:Color.Gold;
            VanillaWikiTheme.DrawVanillaBox(sb,r,VanillaWikiTheme.WindowBg,color);
            VanillaWikiTheme.DrawCenteredButtonText(sb,(hit.Count>0?"×"+hit.Count+"  ":"")+(int)dist+T(" 格"," tiles"),r,color,.7f);
            var marker=outside?(Math.Abs(delta.X)>Math.Abs(delta.Y)?delta.X<0?"<":">":delta.Y<0?"^":"v"):"V";
            VanillaWikiTheme.DrawBorderedText(sb,marker,screen+new Vector2(-6,-19+3*(float)Math.Sin(now/150d)),color,1f);
            shown++;
        }
        string tip=shown==0?T("当前范围没有可定位的来源","No accessible locations in range"):
            (trackingStation>=0?f.TileDisplayName(trackingStation):f.Repository.ResolveLink(new(ItemId:trackingItem))?.Title??"");
        var bar=new Rectangle(w/2-148,h-60,296,30);
        VanillaWikiTheme.DrawVanillaBox(sb,bar,VanillaWikiTheme.HeaderBg,Color.CadetBlue);
        VanillaWikiTheme.DrawCenteredButtonText(sb,SourcePresentation.Fit(tip,185,.72f)+"   ·   Esc   "+((stopTracking-now)/1000+1)+"s",bar,Color.White,.72f);
        return true;
    }
}
