using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    internal void ResumeCamera()
    {
        missingOnly=false;
        recipeView=RecipeView.Smart;
        firstLevel.Reset();
        folds=new();
        cachedBoard=null;
        selectedNodeIds.Clear();
        selectedNodeId=linkingFromNodeId=null;
        CloseQuickInspector();
        SyncViewportFromBoard();
    }

    private void OpenHistory(Vector2 pos)
    {
        if(facade==null)return;
        var planner=facade.BoardEditor;
        void Run(Action action)
        {
            try{action();}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
            {
                onStatusMessage(L("无法读写快照，请检查存档。","Check the snapshot and save folder."));
            }
        }
        BeginMenu(pos,L("画板快照","Snapshots"),L("自动 6 · 手动 4","6 auto · 4 manual"));
        Add(Glyph.Add,L("保存快照","Save snapshot"),()=>Run(()=>{
            planner.SaveCheckpoint();
            onStatusMessage(L("已保存当前世界的全部画板。","All boards saved."));
        }));
        Run(()=>{
            int ordinal=0;
            foreach(var checkpoint in planner.Checkpoints())
            {
                string stamp=checkpoint.At.ToString("MM-dd HH:mm:ss");
                ordinal++;
                string mode=checkpoint.Manual ? L("手动","Manual") : L("自动","Auto");
                Add(Glyph.Board,ordinal+"  "+mode+"  "+stamp,()=>{
                    BeginMenu(pos,L("恢复全部画板？","Restore all boards?"),stamp,back:()=>OpenHistory(pos));
                    Add(Glyph.Undo,L("先备份，再恢复","Back up and restore"),()=>Run(()=>{
                        if(!planner.RestoreCheckpoint(checkpoint)){
                            onStatusMessage(L("快照已失效。","Snapshot unavailable."));return;
                        }
                        ResumeCamera();
                        onStatusMessage(L("画板已恢复，Ctrl+Z 可撤销。","Restored. Ctrl+Z to undo."));
                    }));
                },sub:true);
            }
        });
    }

    private readonly Dictionary<string,NodeLiveStatus> craftBadges=[];
    private long nextCraftCheck;
    private bool lastInventory;
    private int craftRevision;
    private NodeLiveStatus CraftBadge(PlannerNode node,NodeLiveStatus live)
    {
        if(facade==null)return live;
        long now=Environment.TickCount64;
        if(now>=nextCraftCheck || craftRevision!=facade.BoardEditor.Revision || lastInventory!=Main.playerInventory){
            craftBadges.Clear();
            nextCraftCheck=now+500;
            craftRevision=facade.BoardEditor.Revision;
            lastInventory=Main.playerInventory;
        }
        if(craftBadges.TryGetValue(node.Id,out var current) && current.OwnedCount==live.OwnedCount &&
            current.RequiredCount==live.RequiredCount)return current;
        int id=node.ItemId??0;
        if(!string.IsNullOrEmpty(node.ModItemFullName))
            id=ModContent.TryFind<ModItem>(node.ModItemFullName,out var mod)?mod.Type:0;
        if(id<=0 || facade.Repository.ResolveLink(new(ItemId:id))?.RuntimeData?.Item is not {} item)return live;
        var recipe=node.SelectedRecipe==null?null:RecipeRoute.Find(item,node.SelectedRecipe);
        var check=FieldWorkshop.Check(item,facade,Math.Max(1,live.RequiredCount-live.OwnedCount),RoutePriority.ReadyHere)
            .FirstOrDefault(c=>c.Kinds==0 && (recipe==null || c.Recipe.Index==recipe.Index));
        if(check==null)return live;
        string text=check.BoardState switch{
            BoardCraft.Ready=>L("✦ 现在可合成","✦ Craft now"),
            BoardCraft.Station=>L("材料齐 · 缺","Need ")+facade.TileDisplayName(check.Away[0]),
            BoardCraft.Condition=>L("材料齐 · 条件未满足","Check conditions"),
            BoardCraft.TakeOut=>L("材料齐 · 先取料","Get materials"),
            _=>Main.playerInventory ? L("材料齐 · 待核实","Check recipe") : L("材料齐 · 开背包核验","Open inventory")
        };
        return craftBadges[node.Id]=live with {LiveBadge=text,
            BadgeColor=check.BoardState==BoardCraft.Ready?Color.Aquamarine:Color.Khaki};
    }
}
