using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.Audio;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    // At overview scale a card can be just two pixels high. Label the root
    // and the direct inputs nearest it without laying text over every leaf.
    private sealed record OverviewPin(PlannerNode Node,Rectangle Box,Point Anchor,string Text,bool Goal);
    private readonly List<OverviewPin> pins=[];
    private PlannerBoard? pinned;
    private Rectangle pinCanvas;
    private float pinZoom;
    private Vector2 pinOffset;
    private int pinTier;
    private bool ShowPins=>viewZoom<0.16f && !cameraAnimating && !panningCanvas && !marqueeSelecting &&
        draggingNodeId==null && linkingFromNodeId==null && pasteNodes==null && toolMode==CanvasToolMode.Select;

    private OverviewPin? PinAt(PlannerBoard board,Point mouse)
    {
        if(!ShowPins || !ReferenceEquals(pinned,board) || pinZoom!=viewZoom || pinOffset!=viewOffset)return null;
        foreach(var p in pins)if(p.Box.Contains(mouse))return p;
        return null;
    }

    private void LocatePin(OverviewPin p)
    {
        FrameNodes([p.Node]);
        onStatusMessage(WikiUi.T($"已定位「{p.Node.Title}」 · 点击当前列树模式返回全览。",$"Located {p.Node.Title}. Select the current mode to return."));
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void BuildPins(PlannerBoard board,Dictionary<string,PlannerNode> nodes,Rectangle canvas)
    {
        if(!ShowPins)return;
        if(ReferenceEquals(pinned,board) && canvas==pinCanvas && pinZoom==viewZoom && pinOffset==viewOffset &&
            pinTier==sizeTier)return;
        pins.Clear();
        pinned=board;pinCanvas=canvas;pinZoom=viewZoom;pinOffset=viewOffset;pinTier=sizeTier;
        var goal=board.Nodes.LastOrDefault(n=>n.MaterialRequirement==null && n.SelectedRecipe!=null && folds.HasInputs(n.Id));
        if(goal==null)return;
        var major=board.Edges.Where(e=>e.ToNodeId==goal.Id && e.Style==PlannerEdgeStyle.Arrow)
            .Select(e=>nodes[e.FromNodeId]).Prepend(goal).Take(9).ToArray();
        var cards=board.Nodes.Select(n=>GetNodeScreenRect(n,canvas)).Where(r=>canvas.Intersects(r)).ToArray();
        foreach(var n in major)
        {
            var anchor=GetNodeScreenRect(n,canvas).Center;
            if(!canvas.Contains(anchor))continue;
            string text=n.Title+(n.Count>1?" ×"+n.Count:"");
            if(folds.IsFolded(n.Id))text+=WikiUi.T(" · 已收起"," · Folded");
            text=Truncate(text,148,0.78f);
            int w=(int)Math.Ceiling(VanillaWikiTheme.MeasureText(text,0.78f).X)+43;
            Rectangle best=default;
            int cost=int.MaxValue;
            // Choose a nearby gap. Penalize covering cards and reject other labels.
            foreach(int dy in new[]{0,-33,33,-66,66})
            foreach(int side in new[]{1,-1})
            {
                var box=new Rectangle(side>0?anchor.X+13:anchor.X-w-13,anchor.Y-15+dy,w,30);
                if(box.Left<canvas.Left+3 || box.Right>canvas.Right-3 || box.Top<canvas.Top+3 ||
                    box.Bottom>canvas.Bottom-DockClearance || pins.Any(p=>p.Box.Intersects(box)))continue;
                int score=Math.Abs(dy);
                foreach(var r in cards)if(r.Intersects(box))score+=9;
                if(score>=cost)continue;
                cost=score;best=box;
            }
            if(!best.IsEmpty)pins.Add(new(n,best,anchor,text,n==goal));
        }
    }

    private void DrawPins(SpriteBatch sb,Texture2D px,PlannerBoard board,Point mouse)
    {
        if(!ShowPins || !ReferenceEquals(pinned,board))return;
        foreach(var p in pins)
        {
            bool hot=p.Box.Contains(mouse);
            var accent=hot || p.Goal?VanillaWikiTheme.AccentGold:folds.IsReady(p.Node.Id)?
                new Color(103,235,166):new Color(130,208,255);
            var point=p.Anchor;
            var box=p.Box;
            DrawConnection(sb,px,new Vector2(point.X,point.Y),new Vector2(point.X<box.Left?box.Left:box.Right,box.Center.Y),accent,1.5f,false);
            sb.Draw(px,new Rectangle(point.X-3,point.Y-3,6,6),accent);
            VanillaWikiTheme.DrawVanillaBox(sb,box,hot?new Color(53,73,117):new Color(19,29,57),accent);
            VanillaWikiTheme.DrawNativeIcon(sb,p.Node.Icon,new Rectangle(box.X+5,box.Y+3,24,24));
            VanillaWikiTheme.DrawBorderedText(sb,p.Text,new Vector2(box.X+32,box.Y+7),accent,0.78f);
        }
    }
}
