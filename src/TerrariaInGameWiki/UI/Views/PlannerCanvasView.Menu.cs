using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    private enum Glyph
    {
        Fold,Expand,Done,Undo,Todo,Book,Edit,More,Trash,Progress,Add,Connect,Line,Ask,Text,
        Palette,Larger,Smaller,Pin,Unpin,Home,Fit,Back,Board,Select
    }
    private sealed record MenuAction(Glyph Glyph,string Label,Action Run,string Hint,bool Group,bool Submenu);
    private readonly List<MenuAction> contextMenuItems=[];
    private string menuTitle="",menuState="";
    private WikiIconRef? menuIcon;
    private Action? menuBack;
    private PlannerTextAnnotation? menuText;
    private Vector2 contextMenuPos;
    private bool contextMenuOpen;
    private PlannerNode? menuAnchor;
    private static string L(string cn,string en)=>WikiUi.T(cn,en);

    private void BeginMenu(Vector2 pos,string title,string state="",WikiIconRef? icon=null,Action? back=null,PlannerNode? anchor=null)
    {
        contextMenuItems.Clear();
        contextMenuPos=pos;menuTitle=title;menuState=state;menuIcon=icon;
        menuText=null;menuBack=back;menuAnchor=anchor;contextMenuOpen=true;
        if(back!=null)Add(Glyph.Back,L("返回上级","Back"),back,"Esc");
    }
    private void Add(Glyph icon,string label,Action action,string hint="",bool group=false,bool sub=false)
        =>contextMenuItems.Add(new(icon,label,action,hint,group,sub));

    private void DismissMenu(bool back=false)
    {
        var previous=menuBack;
        contextMenuOpen=false;contextMenuItems.Clear();
        menuText=null;menuIcon=null;menuAnchor=null;menuBack=null;
        if(back)previous?.Invoke();
    }

    private void OpenBoardMenu(PlannerBoard board,Vector2 pos)
    {
        BeginMenu(pos,board.Name,L("画板","Board"));
        Add(Glyph.Edit,L("重命名","Rename"),()=>OpenBoardRenamer(board));
        Add(Glyph.Board,L("画板历史","Board history"),()=>OpenHistory(pos),sub:true);
        Add(Glyph.Trash,L("删除画板","Delete board"),()=>{
            facade!.Planner.DeleteBoard(board.Id);
            onStatusMessage(L($"已删除画板「{board.Name}」。","Board deleted."));
        },group:true);
    }

    private void OpenBlankContextMenu(Vector2 screenPos,Vector2 worldPos)
    {
        if(selectedNodeIds.Count>1){OpenSelectionMenu(screenPos);return;}
        BeginMenu(screenPos,L("画布","Canvas"));
        Add(Glyph.Add,L("添加物品或 Boss","Add item or boss"),()=>OpenEntityPicker(worldPos));
        Add(Glyph.Board,L("新建空白任务","New task"),()=>CreateBlankNodeAt(worldPos));
        Add(Glyph.Text,L("插入文字","Insert text"),()=>CreateFreeTextAt(worldPos));
        if(AdventureChat.Settings.AiEnabled)Add(Glyph.Ask,L("快速 AI","Quick AI"),()=>OnOpenAiPlannerRequested?.Invoke());
        Add(Glyph.Fit,L("居中全览","Fit to view"),FitAllNodes,group:true);
        Add(Glyph.Home,L("回到原点","Reset view"),ReturnToOrigin);
        Add(Glyph.Board,L("画板历史","Board history"),()=>OpenHistory(screenPos),sub:true);
    }

    private void OpenSelectionMenu(Vector2 pos)
    {
        var ids=selectedNodeIds.ToList();
        BeginMenu(pos,L($"已选 {ids.Count} 个节点",$"{ids.Count} nodes selected"));
        Add(Glyph.Todo,L("整理为分级待办","Create task tree"),()=>OrganizeSelectionToTodo(ids));
        Add(Glyph.Done,L("全部标记完成","Complete selected"),()=>{
            facade!.BoardEditor.CompleteNodes(ids);
            onStatusMessage(L($"已完成 {ids.Count} 个节点。",$"Completed {ids.Count} nodes."));
        },L("含前置","Inputs"));
        Add(Glyph.Select,L("取消选择","Deselect"),()=>{selectedNodeIds.Clear();selectedNodeId=null;});
        Add(Glyph.Trash,L("删除所选节点","Delete selected"),()=>DeleteNodesList(ids),"Del",true);
    }

    private void OpenNodeContextMenu(PlannerNode node,Vector2 pos)
    {
        if(facade==null)return;
        if(selectedNodeIds.Count>1 && selectedNodeIds.Contains(node.Id)){OpenSelectionMenu(pos);return;}
        var planner=facade.Planner;
        bool done=node.Status==PlannerNodeStatus.Done;
        bool owned=folds.HasInputs(node.Id)?folds.IsReady(node.Id):
            nodeStatuses.TryGetValue(node.Id,out var live) && live.RequiredCount>0 && live.OwnedEnough;
        string state=done?L("已完成","Done"):owned?L("已备齐","Owned"):
            node.Status==PlannerNodeStatus.InProgress?L("进行中","Active"):L("未开始","Pending");
        BeginMenu(pos,node.Title,state,node.Icon,anchor:node);
        if(WikiButtonsUI.Has(WikiButton.TeamTasks) && WikiMultiplayerSync.CanOfferShare && Main.LocalPlayer.team>0){
            string id=planner.CurrentBoard.Id;
            var duty=WikiMultiplayerSync.Assignment(id,node.Id);
            void Request(TeamAction action)=>WikiMultiplayerSync.RequestJob(id,node.Id,action);
            if(duty==null)Add(Glyph.Todo,L("认领任务","Take task"),()=>Request(TeamAction.Take),L("同队","Team"));
            else if(duty.Value.Player==Main.myPlayer){
                bool finished=duty.Value.Done;
                Add(Glyph.Done,finished?L("重新开工","Resume task"):L("报告完成","Report done"),
                    ()=>Request(finished?TeamAction.Reopen:TeamAction.Finish),L("同队","Team"));
                Add(Glyph.Undo,L("放弃认领","Release task"),()=>Request(TeamAction.Release));
            }
        }
        bool expanded=TreeExpanded(node.Id);
        if(folds.HasInputs(node.Id) || planner is PlannerService ps && ps.HasRecipe(node))
            Add(expanded?Glyph.Fold:Glyph.Expand,expanded?L("收起材料","Fold materials"):L("展开材料","Expand materials"),
                ()=>ToggleSelectedRecipeTree(node.Id));
        var upstream=CollectUpstreamSubtree(planner.CurrentBoard,node.Id).ToList();
        bool tree=upstream.Count>1;
        Add(done?Glyph.Undo:Glyph.Done,done?L("取消完成","Reopen"):L("标记完成","Mark done"),()=>{
            planner.SetNodeStatusWithCascade(node.Id,done?PlannerNodeStatus.Pending:PlannerNodeStatus.Done);
            onStatusMessage(done?L("已取消完成并恢复原进度。","Progress restored."):L("已标记完成。","Marked done."));
        },tree?(done?L("恢复前置","Restore"):L("含前置","Inputs")):"");

        void Back()=>OpenNodeContextMenu(node,pos);
        void Single()=>OrganizeSelectionToTodo([node.Id]);
        if(tree)
            Add(Glyph.Todo,L("加入待办","Add to tasks"),()=>{
                BeginMenu(pos,L("加入待办","Add to tasks"),icon:node.Icon,back:Back,anchor:node);
                Add(Glyph.Todo,L("仅此节点","This node only"),Single,group:true);
                Add(Glyph.Expand,L("包含前置材料","Include inputs"),()=>OrganizeSelectionToTodo(upstream),L($"{upstream.Count} 项",$"{upstream.Count}"));
            },sub:true);
        else Add(Glyph.Todo,L("加入待办","Add to tasks"),Single);

        if(node.LinkTarget!=null)
            Add(Glyph.Book,L("查看百科","Open wiki"),()=>onNavigateToWiki(node.LinkTarget),group:true);
        Add(Glyph.Edit,L("编辑节点","Edit node"),()=>OpenQuickInspector(node),"Enter",node.LinkTarget==null);
        Add(Glyph.More,L("更多操作","More actions"),()=>{
            BeginMenu(pos,node.Title,icon:node.Icon,back:Back,anchor:node);
            if(!done)
            {
                bool active=node.Status==PlannerNodeStatus.InProgress;
                Add(Glyph.Progress,active?L("改为未开始","Set pending"):L("标记进行中","Start task"),
                    ()=>planner.SetNodeStatusWithCascade(node.Id,active?PlannerNodeStatus.Pending:PlannerNodeStatus.InProgress));
            }
            Add(Glyph.Add,L("添加关联节点","Add related node"),()=>OpenSmartRelatedPicker(node));
            if(AdventureChat.Settings.AiEnabled)
                Add(Glyph.Ask,L("询问 AI","Ask AI"),()=>OnOpenAiPlannerNodeRequested?.Invoke(node));
            Add(Glyph.Connect,L("画箭头连线","Draw arrow"),()=>Link(PlannerEdgeStyle.Arrow),group:true);
            Add(Glyph.Line,L("画普通连线","Draw line"),()=>Link(PlannerEdgeStyle.Plain));
        },sub:true);
        Add(Glyph.Trash,L("删除节点","Delete node"),()=>DeleteNodesList([node.Id]),"Del",true);
        void Link(PlannerEdgeStyle style)
        {
            linkingFromNodeId=node.Id;linkingStyle=style;
            onStatusMessage(L($"从「{node.Title}」连线，点击目标节点，右键取消。","Pick a target node. Right-click to cancel."));
        }
    }

    private void OpenEdgeContextMenu(PlannerEdge edge,Vector2 pos)
    {
        if(facade==null)return;
        bool arrow=edge.Style!=PlannerEdgeStyle.Arrow;
        BeginMenu(pos,L("连线","Connection"));
        Add(arrow?Glyph.Connect:Glyph.Line,arrow?L("改为箭头","Use arrow"):L("改为普通线","Use plain line"),
            ()=>facade.Planner.SetEdgeStyle(edge.Id,arrow?PlannerEdgeStyle.Arrow:PlannerEdgeStyle.Plain));
        Add(Glyph.Trash,L("删除连线","Delete line"),()=>facade.Planner.RemoveEdge(edge.Id),group:true);
    }

    private void OpenFreeTextContextMenu(PlannerTextAnnotation item,PlannerBoard board,Dictionary<string,PlannerNode> nodeMap,Vector2 pos)
    {
        if(facade==null)return;
        var planner=facade.Planner;
        BeginMenu(pos,L("画布文字","Text"),$"{item.Scale:0.##}×");
        menuText=item;
        Add(Glyph.Edit,L("编辑文字","Edit text"),()=>OpenFreeTextEditor(item));
        Add(Glyph.Palette,L("颜色","Color"),()=>{});
        if(item.Scale<2.4f)Add(Glyph.Larger,L("放大字号","Larger text"),()=>planner.UpdateText(item.Id,scale:Math.Min(2.4f,item.Scale+0.15f)));
        if(item.Scale>0.6f)Add(Glyph.Smaller,L("缩小字号","Smaller text"),()=>planner.UpdateText(item.Id,scale:Math.Max(0.6f,item.Scale-0.15f)));
        if(item.BoundNodeId!=null)
            Add(Glyph.Unpin,L("解除绑定","Detach text"),()=>{
                var abs=GetTextWorldPos(item,nodeMap);
                planner.UpdateText(item.Id,x:abs.X,y:abs.Y,clearBinding:true);
            },group:true);
        else if(board.Nodes.MinBy(n=>Vector2.DistanceSquared(new(n.X,n.Y),new(item.X,item.Y))) is {} near)
            Add(Glyph.Pin,L("绑定到最近节点","Attach to nearest"),
                ()=>planner.UpdateText(item.Id,x:item.X-near.X,y:item.Y-near.Y,boundNodeId:near.Id),
                Truncate(near.Title,65,0.66f),true);
        Add(Glyph.Trash,L("删除文字","Delete text"),()=>planner.RemoveText(item.Id),group:true);
    }

    private const int MenuHeader=38,MenuRow=30,MenuGap=7;
    private Rectangle GetContextMenuRect()
    {
        int w=Math.Min(WikiUi.Chinese?224:252,Main.screenWidth-16);
        int h=MenuHeader+6+contextMenuItems.Count*MenuRow+contextMenuItems.Count(m=>m.Group)*MenuGap;
        int x=(int)contextMenuPos.X+9,y=(int)contextMenuPos.Y+7;
        if(x+w>Main.screenWidth-8)x=(int)contextMenuPos.X-w-9;
        // Place the menu clear of the card, including its disclosure button.
        if(menuAnchor!=null)
        {
            var card=GetNodeScreenRect(menuAnchor,GetCanvasRect());
            if(card.Bottom+6+h<=Main.screenHeight-8)y=card.Bottom+6;
            else if(card.Top-6-h>=8)y=card.Top-6-h;
            else if(card.Right+6+w<=Main.screenWidth-8)x=card.Right+6;
            else if(card.Left-6-w>=8)x=card.Left-6-w;
        }
        return new(Math.Clamp(x,8,Math.Max(8,Main.screenWidth-w-8)),Math.Clamp(y,8,Math.Max(8,Main.screenHeight-h-8)),w,h);
    }

    private Rectangle MenuItemRect(int index)
    {
        var r=GetContextMenuRect();
        int y=r.Top+MenuHeader+index*MenuRow;
        for(int i=0;i<=index;i++)if(contextMenuItems[i].Group)y+=MenuGap;
        return new(r.Left+5,y,r.Width-10,MenuRow);
    }
    private static Rectangle Swatch(Rectangle row,int index)=>new(row.Right-124+index*20,row.Y+7,16,16);
    private void HandleMenuClick(Point p,bool right)
    {
        suppressChildClicksFrames=3;
        if(right){DismissMenu(true);return;}
        for(int i=0;i<contextMenuItems.Count;i++)
        {
            var row=MenuItemRect(i);
            if(!row.Contains(p))continue;
            var item=contextMenuItems[i];
            if(item.Glyph==Glyph.Palette && menuText!=null)
            {
                for(int j=0;j<TextColorPresets.Length;j++)
                    if(Swatch(row,j).Contains(p))
                    {
                        facade!.Planner.UpdateText(menuText.Id,colorHex:TextColorPresets[j].Hex);
                        DismissMenu();
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        return;
                    }
                return;
            }
            DismissMenu();
            SoundEngine.PlaySound(SoundID.MenuTick);
            item.Run();
            return;
        }
        if(!GetContextMenuRect().Contains(p))DismissMenu();
    }

    private static Color GlyphInk(Glyph glyph)=>glyph switch
    {
        Glyph.Trash=>new Color(255,143,139),
        Glyph.Expand or Glyph.Fold or Glyph.Todo or Glyph.Progress=>new Color(255,216,112),
        Glyph.Done or Glyph.Add or Glyph.Undo=>new Color(125,241,179),
        Glyph.Ask or Glyph.Edit or Glyph.Palette=>new Color(210,177,255),
        _=>new Color(140,222,255)
    };

    private void DrawMenu(SpriteBatch sb)
    {
        Rectangle box=GetContextMenuRect();
        var px=TextureAssets.MagicPixel.Value;
        var mouse=Main.MouseScreen.ToPoint();
        VanillaWikiTheme.DrawShadow(sb,box,6,0.36f);
        VanillaWikiTheme.DrawVanillaBox(sb,box,new Color(31,42,80),new Color(106,139,207),new Color(44,61,110));
        var header=new Rectangle(box.X+3,box.Y+3,box.Width-6,32);
        VanillaWikiTheme.DrawVanillaBox(sb,header,new Color(48,67,118),VanillaWikiTheme.WindowBorder);
        if(menuIcon!=null && menuIcon.Kind!=WikiIconKind.None)
            VanillaWikiTheme.DrawNativeIcon(sb,menuIcon,new Rectangle(box.X+9,box.Y+6,26,26),drawSlotFrame:false);
        else DrawGlyph(sb,Glyph.Board,box.X+13,box.Y+10,VanillaWikiTheme.LinkColor);
        int sw=(int)Math.Ceiling(VanillaWikiTheme.MeasureText(menuState,0.66f).X);
        VanillaWikiTheme.DrawBorderedText(sb,Truncate(menuTitle,box.Width-sw-57,0.81f),new(box.X+40,box.Y+11),Color.White,0.81f);
        VanillaWikiTheme.DrawBorderedText(sb,menuState,new(box.Right-sw-12,box.Y+12),VanillaWikiTheme.TextSecondary,0.66f);

        for(int i=0;i<contextMenuItems.Count;i++)
        {
            var item=contextMenuItems[i];var row=MenuItemRect(i);
            var hue=GlyphInk(item.Glyph);
            bool hot=row.Contains(mouse);
            if(item.Group)sb.Draw(px,new Rectangle(row.X+7,row.Y-4,row.Width-14,1),VanillaWikiTheme.DividerColor);
            if(hot)
                VanillaWikiTheme.DrawVanillaBox(sb,row,item.Glyph==Glyph.Trash?new Color(107,48,66):VanillaWikiTheme.CardSelected,VanillaWikiTheme.WindowBorder);
            DrawGlyph(sb,item.Glyph,row.X+8,row.Y+6,hue);
            var textColor=item.Glyph==Glyph.Trash?hue:hot?VanillaWikiTheme.AccentGold:VanillaWikiTheme.TextPrimary;
            int hintWidth=(int)Math.Ceiling(VanillaWikiTheme.MeasureText(item.Hint,0.66f).X);
            VanillaWikiTheme.DrawBorderedText(sb,Truncate(item.Label,row.Width-58-hintWidth,0.76f),new(row.X+35,row.Y+9),textColor,0.76f);
            if(item.Submenu)DrawGlyph(sb,Glyph.Expand,row.Right-25,row.Y+6,VanillaWikiTheme.TextSecondary);
            else if(item.Glyph==Glyph.Palette && menuText!=null)
            {
                for(int j=0;j<TextColorPresets.Length;j++)
                {
                    var chip=Swatch(row,j);var preset=TextColorPresets[j];
                    bool picked=preset.Hex.Equals(menuText.ColorHex,StringComparison.OrdinalIgnoreCase);
                    if(picked || chip.Contains(mouse))
                    {
                        var frame=chip;frame.Inflate(2,2);
                        sb.Draw(px,frame,picked?VanillaWikiTheme.AccentGold:Color.White);
                    }
                    sb.Draw(px,chip,VanillaWikiTheme.WindowBorder);
                    chip.Inflate(-2,-2);sb.Draw(px,chip,preset.Col);
                }
            }
            else if(hintWidth>0)VanillaWikiTheme.DrawBorderedText(sb,item.Hint,new(row.Right-hintWidth-10,row.Y+9),VanillaWikiTheme.TextSecondary,0.66f);
        }
    }

    // Two screen units per pixel. Draw directly so icons don't depend on font coverage.
    private static void DrawGlyph(SpriteBatch sb,Glyph glyph,int x,int y,Color ink)
    {
        var px=TextureAssets.MagicPixel.Value;
        void Box(int a,int b,int w=1,int h=1)=>sb.Draw(px,new Rectangle(x+2*a,y+2*b,2*w,2*h),ink);
        void Slash(int a,int b,int dx,int dy,int length)
        {
            for(int i=0;i<length;i++)Box(a+i*dx,b+i*dy);
        }
        switch(glyph)
        {
            case Glyph.Expand: for(int i=0;i<4;i++)Box(3+i,1+i,1,7-i*2);break;
            case Glyph.Fold: for(int i=0;i<4;i++)Box(1+i,3+i,7-i*2);break;
            case Glyph.Done:Slash(0,4,1,1,4);Slash(3,7,1,-1,6);Slash(3,6,1,-1,6);break;
            case Glyph.Undo:case Glyph.Back:
                Slash(0,4,1,-1,4);Slash(0,4,1,1,4);Box(0,4,8);
                if(glyph==Glyph.Undo){Box(7,5,1,3);Box(5,7,3);}break;
            case Glyph.Todo:
                Box(1,1,1,8);Box(7,1,1,8);Box(1,8,7);Box(1,1,7);Box(3,0,3,2);Box(3,4,3);Box(3,6,2);break;
            case Glyph.Book:
                Box(0,1,1,7);Box(8,1,1,7);Box(0,1,4);Box(5,1,4);Box(4,2,1,7);Box(0,7,4);Box(5,7,4);break;
            case Glyph.Edit:Slash(1,6,1,-1,6);Slash(2,7,1,-1,6);Slash(2,6,1,-1,5);Box(0,7,2,2);Box(7,0,2,2);break;
            case Glyph.More:Box(0,4,2,2);Box(4,4,2,2);Box(8,4,2,2);break;
            case Glyph.Trash:Box(1,1,7);Box(3,0,3);Box(2,3,1,6);Box(6,3,1,6);Box(2,8,5);Box(4,3,1,4);break;
            case Glyph.Progress:Box(2,0,5);Box(0,2,1,5);Box(8,2,1,5);Box(2,8,5);Box(1,1);Box(7,1);Box(1,7);Box(7,7);Box(4,2,1,3);Box(4,4,3);break;
            case Glyph.Add:Box(4,0,1,9);Box(0,4,9);break;
            case Glyph.Connect:case Glyph.Line:
                Box(0,3,2,3);Box(2,4,7);
                if(glyph==Glyph.Line)Box(7,3,2,3);
                else{Slash(8,4,-1,-1,4);Slash(8,4,-1,1,4);}break;
            case Glyph.Ask:Box(3,1,1,7);Box(0,4,7);Box(2,3,3,3);Box(7,0,1,3);Box(6,1,3);break;
            case Glyph.Text:Box(1,1,7);Box(1,2);Box(7,2);Box(4,1,1,7);Box(2,7,5);break;
            case Glyph.Palette:Box(1,1,3,3);Box(5,1,3,3);Box(1,5,3,3);Box(5,5,3,3);break;
            case Glyph.Larger:case Glyph.Smaller:
                Box(0,3,1,5);Box(4,3,1,5);Box(1,2,3);Box(1,5,3);Box(6,3,3);if(glyph==Glyph.Larger)Box(7,2,1,3);break;
            case Glyph.Pin:case Glyph.Unpin:
                Box(2,0,5);Box(3,1,1,3);Box(5,1,1,3);Box(1,4,7);Box(4,5,1,4);if(glyph==Glyph.Unpin)Slash(0,8,1,-1,9);break;
            case Glyph.Home:Slash(0,4,1,-1,5);Slash(4,0,1,1,5);Box(1,4,1,5);Box(7,4,1,5);Box(2,8,5);Box(4,6,1,2);break;
            case Glyph.Fit:case Glyph.Select:
                for(int i=0;i<2;i++){Box(i*8,0,1,3);Box(i*8,6,1,3);Box(i*6,0,3);Box(i*6,8,3);}
                if(glyph==Glyph.Fit)Box(3,3,3,3);break;
            case Glyph.Board:Box(0,1,9);Box(0,7,9);Box(0,2,1,5);Box(8,2,1,5);Box(3,2,1,5);Box(4,4,4);break;
        }
    }
}

