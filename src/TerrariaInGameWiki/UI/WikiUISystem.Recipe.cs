using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace TerrariaInGameWiki.UI;

public sealed partial class WikiUISystem
{
    private RecipeBuild? recipeBuild;
    private bool expandingBranch;

    internal void ExpandRecipeNode(string id)
    {
        string key="";
        if(boundFacade is {} f && f.Planner.CurrentBoard.Nodes.Find(n=>n.Id==id) is {SelectedRecipe:null,ItemId:int itemId} node &&
            f.Repository.ResolveLink(node.LinkTarget??new(ItemId:itemId))?.RuntimeData?.Item is { CraftedFrom.Count:>1 } item &&
            FieldWorkshop.Check(item,f,Math.Max(node.Count,1),f.Field.Book.Value.Priority).FirstOrDefault() is {} best)
            key=RecipeRoute.Key(best.Recipe);
        StartRecipeBuild(0,key,1,null,id);
    }

    internal void PlaceRecipe(WikiRecipe route,float x,float y)
        =>StartRecipeBuild(route.ResultId,RecipeRoute.Key(route),1,null,null,(x,y));

    private int checkedCards;
    private void StartRecipeBuild(int item,string key,int amount,string? signature,string? anchor=null,(float X,float Y)? position=null)
    {
        if(recipeBuild!=null || boundFacade?.Planner is not PlannerService planner || mainState==null)return;
        CloseQuickSearch();
        if(!isOpen)OpenWiki(false);
        expandingBranch=anchor!=null;
        checkedCards=0;
        recipeBuild=planner.BeginRecipeBuild(item,key,amount,signature,anchor,TerrariaInventory.Counts,position);
    }

    private void CancelRecipeBuild()
    {
        if(recipeBuild==null)return;
        mainState?.ClearRecipePreview();
#if WIKI_LOCAL_COMPANION
        SetPlacementResult(recipeBuild,"cancelled");
#endif
        recipeBuild.Dispose();
        recipeBuild=null;
        mainState?.ShowStatusMessage(WikiUi.T("已取消，画板未修改。","Cancelled. Board unchanged."));
    }

    private void PumpRecipeBuild()
    {
        if(recipeBuild is not {} job || !job.Work.IsCompleted)return;
        bool pending=false;
        try
        {
            if(boundFacade?.Planner is not PlannerService planner || mainState==null)return;
            if(job.Work.IsCompletedSuccessfully && job.Work.Result.Added.Count>150 &&
                !mainState.CheckRecipePreview(job,ref checkedCards)){pending=true;return;}
            var nodes=planner.FinishRecipeBuild(job);
#if WIKI_LOCAL_COMPANION
            SetPlacementResult(job,"committed");
#endif
            if(!expandingBranch && nodes.Count>0)mainState.FocusRecipePlan(nodes);
            mainState.ShowStatusMessage(job.Located
                ?WikiUi.Format("已定位已有合成树 · {0}","Located existing tree · {0}",nodes[0].Title)
                :expandingBranch
                ?WikiUi.Format("已展开 {0} 个材料节点。","Expanded {0} ingredients.",nodes.Count)
                :WikiUi.Format("智能列树 · 共 {0} 个节点，已备齐的材料可手动展开。","Smart · {0} nodes. Open stocked branches for details.",nodes.Count));
        }
        catch(Exception ex)
        {
            mainState?.ShowStatusMessage(ex.Message);
            Mod.Logger.Warn("Recipe planning failed",ex);
        }
        finally
        {
            if(!pending)
            {
#if WIKI_LOCAL_COMPANION
                SetPlacementResult(job,"failed");
#endif
                mainState?.ClearRecipePreview();
                recipeBuild=null;
                job.Dispose();
            }
        }
    }

    private void DrawRecipeBuild(SpriteBatch sb)
    {
        if(recipeBuild==null || mainState==null)return;
        var p=recipeBuild.Progress;
        var bounds=mainState.Bounds;
        var panel=new Rectangle(bounds.Center.X-176,bounds.Center.Y-61,352,122);
        var px=TextureAssets.MagicPixel.Value;
        sb.Draw(px,bounds,Color.Black*0.38f);
        VanillaWikiTheme.DrawVanillaBox(sb,panel,new Color(22,32,65),new Color(116,160,237));
        float t=(float)(Environment.TickCount64%60000)/1000f;
        int x=panel.X+49,y=panel.Center.Y;
        for(int i=0;i<10;i++)
        {
            float angle=t*4-i*0.55f;
            int size=8-i/2;
            sb.Draw(px,new Rectangle(x+(int)(23*MathF.Cos(angle))-size/2,y+(int)(23*MathF.Sin(angle))-size/2,size,size),
                Color.Lerp(VanillaWikiTheme.AccentGold,new Color(112,192,255),i/9f)*(1f-0.075f*i));
        }
        sb.Draw(px,new Rectangle(x-8,y-1,17,3),VanillaWikiTheme.AccentGold);
        sb.Draw(px,new Rectangle(x-1,y-8,3,17),VanillaWikiTheme.AccentGold);
        void Line(string text,int top,float scale,Color color)=>
            VanillaWikiTheme.DrawCenteredButtonText(sb,text,new Rectangle(panel.X+80,panel.Y+top,252,30),color,scale);
        Line(WikiUi.T("少女祈祷中","Weaving recipes")+new string('.',1+(int)(t*4)%3),13,0.98f,VanillaWikiTheme.AccentGold);
        Line(p.Step switch {
            RecipeStep.Scan=>WikiUi.T($"正在查找材料 · {p.Count}",$"Reading recipes · {p.Count}"),
            RecipeStep.Cards=>WikiUi.T($"生成节点 · {p.Count} / {p.Total}",$"Cards · {p.Count} / {p.Total}"),
            RecipeStep.Layout=>WikiUi.T($"排布合成树 · {p.Count} 个节点",$"Layout · {p.Count} nodes"),
            RecipeStep.Stock=>WikiUi.T($"核对库存 · {p.Count} 个节点",$"Inventory · {p.Count} nodes"),
            RecipeStep.Ready when checkedCards>0=>WikiUi.T($"核对节点 · {checkedCards} / {p.Count}",$"Checking · {checkedCards} / {p.Count}"),
            RecipeStep.Write=>WikiUi.T($"保存规划板 · {p.Count} 个节点",$"Saving · {p.Count} nodes"),
            _=>WikiUi.T($"排布完成 · {p.Count} 个节点",$"Ready · {p.Count} nodes")
        },46,0.83f,Color.White);
        Line(WikiUi.T("Esc 取消","Esc to cancel"),78,0.71f,VanillaWikiTheme.TextMuted);
    }
}
