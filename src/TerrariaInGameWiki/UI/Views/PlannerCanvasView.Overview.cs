using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.Audio;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    // One progress indicator per actual recipe root. Never infer a tracked
    // task from creation order or recompute the denominator from visible edges.
    private sealed record OverviewPin(PlannerNode Node,Rectangle Box,string Text,string Detail);
    private readonly List<OverviewPin> pins=[];
    private readonly HashSet<string> pinIds=[];
    private readonly Dictionary<string,(int Ready,int Total)> goals=[];
    private PlannerBoard? pinned;
    private Rectangle pinCanvas;
    private float pinZoom;
    private Vector2 pinOffset;
    private int pinTier;
    private bool ShowPins=>viewZoom<LodZoomThreshold && !cameraAnimating && !panningCanvas && !marqueeSelecting &&
        draggingNodeId==null && linkingFromNodeId==null && pasteNodes==null && toolMode==CanvasToolMode.Select;

    private OverviewPin? PinAt(PlannerBoard board,Point mouse)
    {
        if(!ShowPins || !ReferenceEquals(pinned,board) || pinZoom!=viewZoom || pinOffset!=viewOffset)return null;
        foreach(var p in pins)if(p.Box.Contains(mouse))return p;
        return null;
    }

    private void LocatePin(OverviewPin p)
    {
        selectedNodeIds.Clear();
        selectedNodeIds.Add(p.Node.Id);
        selectedNodeId=locatedNode=p.Node.Id;
        locatedUntil=Environment.TickCount64+1600;
        FrameNodes([p.Node]);
        onStatusMessage(WikiUi.T($"已定位「{p.Node.Title}」 · 点击当前列树模式返回全览。",$"Located {p.Node.Title}. Select the current mode to return."));
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private bool pinMode;
    private void BuildPins(PlannerBoard board,Dictionary<string,PlannerNode> nodes,Rectangle canvas,
        Dictionary<string,NodeLiveStatus> live)
    {
        if(ReferenceEquals(pinned,board) && canvas==pinCanvas && pinZoom==viewZoom && pinOffset==viewOffset &&
            pinMode==ShowPins && pinTier==sizeTier)return;
        if(!ReferenceEquals(pinned,board))
        {
            goals.Clear();
            foreach(var id in forest.Goals.Keys)
                if(nodes.ContainsKey(id))
                    goals.Add(id,forest.Progress(id,n=>live.GetValueOrDefault(n.Id).OwnedEnough));
        }
        pins.Clear();
        pinIds.Clear();
        pinMode=ShowPins;
        pinned=board;pinCanvas=canvas;pinZoom=viewZoom;pinOffset=viewOffset;pinTier=sizeTier;
        if(!pinMode || canvas.Width<110 || canvas.Height<DockClearance+52)return;
        foreach(var (id,progress) in goals)
        {
            var node=nodes[id];
            var anchor=GetNodeScreenRect(node,canvas);
            if(!canvas.Intersects(anchor))continue;
            string detail=WikiUi.Format("材料 {0}/{1}","Inputs {0}/{1}",progress.Ready,progress.Total);
            int width=Math.Min(canvas.Width-8,Math.Clamp((int)Math.Ceiling(VanillaWikiTheme.MeasureText(node.Title,.78f).X)+52,128,172));
            string title=Truncate(node.Title,width-47,.78f);
            // Replace the small target at its socket, without leader lines or
            // floating labels on ingredients. Pack neighbouring goals locally.
            int left=Math.Clamp(anchor.Left,canvas.Left+4,canvas.Right-width-4);
            int top=Math.Clamp(anchor.Center.Y-22,canvas.Top+3,canvas.Bottom-DockClearance-47);
            var box=new Rectangle(left,top,width,44);
            for(int k=0;k<=pins.Count*2+2;k++)
            {
                box.Y=top+((k+1)/2)*(k%2==0?47:-47);
                if(box.Top<canvas.Top+3 || box.Bottom>canvas.Bottom-DockClearance-3 || pins.Any(p=>p.Box.Intersects(box)))continue;
                pins.Add(new(node,box,title,detail));
                pinIds.Add(id);
                break;
            }
        }
    }

    private void DrawGoalBar(SpriteBatch sb,Texture2D px,Rectangle box,string id,float opacity=1f)
    {
        if(!goals.TryGetValue(id,out var stage) || stage.Total<=0)return;
        var strip=new Rectangle(box.Left+3,box.Bottom-5,Math.Max(1,box.Width-6),3);
        sb.Draw(px,strip,new Color(12,20,39)*opacity);
        int w=strip.Width*stage.Ready/stage.Total;
        if(w>0)sb.Draw(px,new Rectangle(strip.Left,strip.Top,w,strip.Height),new Color(103,235,166)*opacity);
    }

    private void DrawPins(SpriteBatch sb,Texture2D px,PlannerBoard board,Point mouse)
    {
        if(!ShowPins || !ReferenceEquals(pinned,board))return;
        foreach(var p in pins)
        {
            var box=p.Box;
            bool hot=box.Contains(mouse);
            bool done=folds.IsReady(p.Node.Id);
            var accent=done?new Color(103,235,166):VanillaWikiTheme.AccentGold;
            VanillaWikiTheme.DrawVanillaBox(sb,box,hot?new Color(53,73,117):new Color(19,29,57),hot?Color.White:accent);
            VanillaWikiTheme.DrawNativeIcon(sb,p.Node.Icon,new Rectangle(box.X+5,box.Y+5,31,31));
            VanillaWikiTheme.DrawBorderedText(sb,p.Text,new Vector2(box.X+40,box.Y+3),accent,.78f);
            VanillaWikiTheme.DrawBorderedText(sb,p.Detail,new Vector2(box.X+40,box.Y+21),VanillaWikiTheme.TextPrimary,.67f);
            DrawGoalBar(sb,px,box,p.Node.Id);
        }
    }
}
