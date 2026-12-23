using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.Audio;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    // At overview scale a card can be just two pixels high. Label the root
    // and the direct inputs nearest it without laying text over every leaf.
    private sealed record OverviewPin(PlannerNode Node,Rectangle Box,Point Anchor,string Text,bool Goal,bool Banner=false);
    private readonly List<OverviewPin> pins=[];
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
        FrameNodes([p.Node]);
        onStatusMessage(WikiUi.T($"已定位「{p.Node.Title}」 · 点击当前列树模式返回全览。",$"Located {p.Node.Title}. Select the current mode to return."));
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private void BuildPins(PlannerBoard board,Dictionary<string,PlannerNode> nodes,Rectangle canvas,
        Dictionary<string,NodeLiveStatus> live)
    {
        if(!ShowPins)return;
        if(ReferenceEquals(pinned,board) && canvas==pinCanvas && pinZoom==viewZoom && pinOffset==viewOffset &&
            pinTier==sizeTier)return;
        pins.Clear();
        pinned=board;pinCanvas=canvas;pinZoom=viewZoom;pinOffset=viewOffset;pinTier=sizeTier;
        var goal=board.Nodes.LastOrDefault(n=>n.MaterialRequirement==null && n.SelectedRecipe!=null && folds.HasInputs(n.Id));
        if(goal==null)return;
        var inputs=board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow && nodes.ContainsKey(e.FromNodeId))
            .ToLookup(e=>e.ToNodeId,e=>nodes[e.FromNodeId]);
        var direct=inputs[goal.Id].DistinctBy(n=>n.Id).ToArray();
        // Follow the target's own branches. A second tree on the same board must not supply its next step.
        var next=NextRequirement(goal,inputs,live);
        int ready=direct.Count(n=>live.GetValueOrDefault(n.Id).OwnedEnough || n.Status==PlannerNodeStatus.Done);
        int split=canvas.Left+canvas.Width/2;
        string stage=WikiUi.Format("一级材料 {0}/{1}","Inputs {0}/{1}",ready,direct.Length);
        var targetBox=new Rectangle(canvas.Left+6,canvas.Top+5,split-canvas.Left-10,31);
        string name=Truncate(goal.Title,Math.Max(32,targetBox.Width-60-VanillaWikiTheme.MeasureText(stage,.78f).X),.78f);
        pins.Add(new(goal,targetBox,default,name+"    ·    "+stage,true,true));
        if(next!=null)
        {
            var state=live[next.Id];
            string action=state.Craftable?WikiUi.T("材料已齐","Materials ready"):WikiUi.T("先收集","Gather next");
            var actionBox=new Rectangle(split+4,canvas.Top+5,canvas.Right-split-10,31);
            string detail=action+"   ›   "+next.Title+" ×"+Math.Max(1,state.RequiredCount-state.OwnedCount);
            pins.Add(new(next,actionBox,default,Truncate(detail,actionBox.Width-42,.78f),false,true));
        }
        var major=direct.Prepend(goal).Take(9);
        var cards=board.Nodes.Select(n=>GetNodeScreenRect(n,canvas)).Where(r=>canvas.Intersects(r)).ToArray();
        foreach(var n in major)
        {
            var anchor=GetNodeScreenRect(n,canvas).Center;
            if(!canvas.Contains(anchor))continue;
            var state=live.GetValueOrDefault(n.Id);
            string qty=state.IsEntity && state.RequiredCount>0?
                $"   {state.OwnedCount}/{state.RequiredCount}":n.Count>1?" ×"+n.Count:"";
            string text=Truncate(n.Title,182,.78f)+qty;
            int w=(int)Math.Ceiling(VanillaWikiTheme.MeasureText(text,0.78f).X)+43;
            Rectangle best=default;
            int cost=int.MaxValue;
            // Choose a nearby gap. Penalize covering cards and reject other labels.
            foreach(int dy in new[]{0,-33,33,-66,66,-99,99,-132,132})
            foreach(int side in new[]{1,-1})
            {
                int offset=Math.Max(13,GetNodeScreenRect(n,canvas).Width/2+5);
                var box=new Rectangle(side>0?anchor.X+offset:anchor.X-w-offset,anchor.Y-15+dy,w,30);
                if(box.Left<canvas.Left+3 || box.Right>canvas.Right-3 || box.Top<canvas.Top+3 ||
                    box.Bottom>canvas.Bottom-DockClearance || pins.Any(p=>p.Box.Intersects(box)))continue;
                int score=Math.Abs(dy);
                foreach(var r in cards)if(r.Intersects(box))score+=25;
                if(score>=cost)continue;
                cost=score;best=box;
            }
            if(!best.IsEmpty)pins.Add(new(n,best,anchor,text,n==goal));
        }
    }

    private static PlannerNode? NextRequirement(PlannerNode goal,ILookup<string,PlannerNode> inputs,
        Dictionary<string,NodeLiveStatus> live)
    {
        var pending=new Queue<PlannerNode>();
        var seen=new HashSet<string>();
        PlannerNode? missing=null;
        pending.Enqueue(goal);
        while(pending.TryDequeue(out var node))
        {
            if(!seen.Add(node.Id) || node.Status==PlannerNodeStatus.Done ||
                !live.TryGetValue(node.Id,out var state) || state.OwnedEnough)continue;
            if(state.Craftable)return node;
            if(!inputs.Contains(node.Id) && state.IsEntity && state.RequiredCount>0 && state.Shortfall>0)
                missing??=node;
            foreach(var ingredient in inputs[node.Id])pending.Enqueue(ingredient);
        }
        return missing;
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
            if(!p.Banner)
            {
                DrawConnection(sb,px,new Vector2(point.X,point.Y),new Vector2(point.X<box.Left?box.Left:box.Right,box.Center.Y),accent,1.5f,false);
                sb.Draw(px,new Rectangle(point.X-3,point.Y-3,6,6),accent);
            }
            VanillaWikiTheme.DrawVanillaBox(sb,box,hot?new Color(53,73,117):new Color(19,29,57),accent);
            VanillaWikiTheme.DrawNativeIcon(sb,p.Node.Icon,new Rectangle(box.X+5,box.Y+3,24,24));
            VanillaWikiTheme.DrawBorderedText(sb,p.Text,new Vector2(box.X+32,box.Y+7),accent,0.78f);
        }
    }
}
