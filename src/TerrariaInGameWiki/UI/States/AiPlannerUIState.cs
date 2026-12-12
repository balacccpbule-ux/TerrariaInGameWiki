using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed class AiPlannerUIState:UIState
{
    private UIElement box=null!;
    private AdventureChatView chat=null!;
    private bool positioned,dragging;
    private Vector2 offset;
    private string focusedTitle="",focusedContext="";
    internal Func<string> BoardReference=()=>"";
    public event Action? OnCloseRequested;
    public event Action<WikiLinkTarget>? OpenEntry;
    internal Rectangle Bounds=>box.GetDimensions().ToRectangle();
    internal bool CapturesMouse=>dragging;
    internal bool Focused=>chat.Focused;
    internal void Blur()=>chat.Blur();
    public override void OnInitialize()
    {
        box=AdventureLayout.Place(this,new UIElement(),0,0,410,320);
        chat=AdventureLayout.Place(box,new AdventureChatView(AiChatMode.PlannerPopup,t=>OpenEntry?.Invoke(t),()=>{},()=>focusedContext,()=>BoardReference()),4,32,402,284);
        AdventureLayout.Place(box,new AdventureButton("×",()=>OnCloseRequested?.Invoke()),372,3,32,25);
    }

    internal void SetFocusedNode(PlannerNode? node)
    {
        if(node==null)
        {
            focusedTitle="";focusedContext="";
            return;
        }
        focusedTitle=node.Title;
        focusedContext=BuildFocusedNodeContext(node);
    }

    private static string BuildFocusedNodeContext(PlannerNode node)
    {
        var parts=new List<string>();
        var facade=WikiFacade.Instance;
        var board=facade?.Planner.CurrentBoard;
        string header=$"【当前规划板焦点节点】{node.Title}（需求×{Math.Max(1,node.Count)}，状态：{node.Status}";
        int? itemId=node.ItemId;
        if(!string.IsNullOrEmpty(node.ModItemFullName))
            itemId=Terraria.ModLoader.ModContent.TryFind<Terraria.ModLoader.ModItem>(node.ModItemFullName,out var mi)?mi.Type:itemId;
        if(itemId is int id && id>0)
            header+=$"，当前库存：{TerrariaInventory.CountOwned(id)}/{Math.Max(1,node.Count)}";
        header+="）";
        parts.Add(header);

        if(board!=null)
        {
            var nodeMap=board.Nodes.ToDictionary(n=>n.Id,n=>n.Title);
            var upstream=board.Edges.Where(e=>e.ToNodeId==node.Id).Select(e=>nodeMap.GetValueOrDefault(e.FromNodeId)).Where(t=>!string.IsNullOrEmpty(t)).Distinct().Take(6).ToArray();
            var downstream=board.Edges.Where(e=>e.FromNodeId==node.Id).Select(e=>nodeMap.GetValueOrDefault(e.ToNodeId)).Where(t=>!string.IsNullOrEmpty(t)).Distinct().Take(6).ToArray();
            if(upstream.Length>0) parts.Add("前置节点："+string.Join("、",upstream));
            if(downstream.Length>0) parts.Add("下游目标："+string.Join("、",downstream));
        }
        if(!string.IsNullOrWhiteSpace(node.Note))
            parts.Add("节点备注："+node.Note.Replace('\n',' ')[..Math.Min(160,node.Note.Length)]);

        if(facade!=null)
        {
            WikiEntry? entry=null;
            if(node.LinkTarget!=null) entry=facade.Repository.ResolveLink(node.LinkTarget);
            entry??=itemId is int iid && iid>0 ? facade.Repository.ResolveLink(new WikiLinkTarget(ItemId:iid)) : null;
            entry??=node.NpcId is int nid && nid>0 ? facade.Repository.ResolveLink(new WikiLinkTarget(NpcId:nid)) : null;
            entry??=facade.Repository.ResolveLink(new WikiLinkTarget(Title:node.Title));
            if(entry!=null)
            {
                string idLine=$"关联词条：{entry.Title}";
                if(!string.IsNullOrWhiteSpace(entry.EnglishTitle)) idLine+=$" ({entry.EnglishTitle})";
                idLine+=$" [{entry.Id}, {entry.SourceMod}]";
                parts.Add(idLine);
                if(!string.IsNullOrWhiteSpace(entry.Summary))
                    parts.Add("词条摘要："+entry.Summary[..Math.Min(260,entry.Summary.Length)]);
                if(entry.RuntimeData?.Item is {} item)
                {
                    if(item.CraftedFrom.Count>0)
                        parts.Add($"可合成（{item.CraftedFrom.Count} 条配方，请用 get_entry_details 查看精确材料）。");
                    if(item.SoldBy.Count>0)
                        parts.Add("NPC 商店购买："+string.Join("、",item.SoldBy.Take(4).Select(o=>$"{VanillaWikiTheme.GetNpcDisplayName(o.NpcId)}({VanillaWikiTheme.FormatCoins(o.Price)})")));
                    if(item.DroppedBy.Count>0)
                        parts.Add("生物掉落："+string.Join("、",item.DroppedBy.Take(4).Select(d=>$"{VanillaWikiTheme.GetNpcDisplayName(d.NpcId)}({VanillaWikiTheme.FormatDropRate(d.Rate)})")));
                    if(item.OpenedFrom.Count>0)
                        parts.Add("宝匣/礼袋开启："+string.Join("、",item.OpenedFrom.Take(4).Select(d=>$"{VanillaWikiTheme.GetItemDisplayName(d.ContainerItemId)}({VanillaWikiTheme.FormatDropRate(d.Rate)})")));
                    if(item.ShimmerFrom.Count>0)
                        parts.Add("微光转化自："+string.Join("、",item.ShimmerFrom.Take(4).Select(VanillaWikiTheme.GetItemDisplayName)));
                }
                string tips=ExtractConciseNotes(entry,240);
                if(tips.Length>0) parts.Add("百科要点："+tips);
            }
        }
        return string.Join("\n",parts);
    }

    internal static string ExtractConciseNotes(WikiEntry entry,int maxChars)
    {
        var lines=new List<string>();
        int total=0;
        foreach(var sec in entry.Sections)
        {
            if(sec.Id is "wiki-source" or "intro") continue;
            foreach(var block in sec.Blocks)
            {
                if(block is ParagraphBlock p)
                {
                    string t=FlattenInlines(p.Inlines).Trim();
                    if(t.Length==0) continue;
                    lines.Add(t);total+=t.Length;
                }
                else if(block is ListBlock lb)
                {
                    foreach(var li in lb.Items)
                    {
                        string t=FlattenInlines(li).Trim();
                        if(t.Length==0) continue;
                        // Prioritize obtaining/location clues like chest, dungeon, biome, NPC, fishing, shimmer
                        bool clue=t.Contains("宝箱") || t.Contains("箱") || t.Contains("地牢") || t.Contains("获得") || t.Contains("掉落") ||
                            t.Contains("钓鱼") || t.Contains("出售") || t.Contains("生成") || t.Contains("chest",StringComparison.OrdinalIgnoreCase) ||
                            t.Contains("dungeon",StringComparison.OrdinalIgnoreCase) || t.Contains("obtain",StringComparison.OrdinalIgnoreCase);
                        if(clue || lines.Count<2){lines.Add(t);total+=t.Length;}
                        if(total>=maxChars) break;
                    }
                }
                if(total>=maxChars) break;
            }
            if(total>=maxChars) break;
        }
        string joined=string.Join("；",lines);
        return joined.Length>maxChars?joined[..maxChars]+"…":joined;
    }

    private static string FlattenInlines(IReadOnlyList<WikiInline> inlines)=>
        string.Concat(inlines.Select(x=>x switch{TextInline t=>t.Text,LinkInline l=>l.DisplayText,BadgeInline b=>b.Label,_=>""}));

    public void OnOpened()
    {
        chat.ResetPortable();
        if(!positioned){box.Left.Set(Math.Max(4,GetDimensions().Width-430),0);box.Top.Set(70,0);positioned=true;}
        Recalculate();
    }
    public void OnClosed(){dragging=false;focusedTitle="";focusedContext="";chat.ResetPortable();}
    public override void LeftMouseDown(UIMouseEvent e)
    {
        base.LeftMouseDown(e);var r=Bounds;
        if(e.Target==box && e.MousePosition.Y<r.Y+31){dragging=true;offset=e.MousePosition-r.Location.ToVector2();}
    }
    public override void Update(GameTime time)
    {
        base.Update(time);
        if(!Main.mouseLeft)dragging=false;
        if(dragging)
        {
            var p=Main.MouseScreen-offset;
            box.Left.Set(Math.Clamp(p.X,0,Math.Max(0,GetDimensions().Width-box.Width.Pixels)),0);
            box.Top.Set(Math.Clamp(p.Y,0,Math.Max(0,GetDimensions().Height-box.Height.Pixels)),0);Recalculate();
        }
        if(dragging || Bounds.Contains(Main.MouseScreen.ToPoint())){Main.LocalPlayer.mouseInterface=true;Terraria.GameInput.PlayerInput.LockVanillaMouseScroll("WikiAI");}
    }
    protected override void DrawSelf(SpriteBatch sb)
    {
        VanillaWikiTheme.DrawVanillaBox(sb,Bounds,VanillaWikiTheme.WindowSurface,VanillaWikiTheme.AccentGold);
        string title=string.IsNullOrEmpty(focusedTitle)
            ? WikiL10n.T("⋮⋮ 规划板 · 快速 AI","⋮⋮ Planner · Quick AI")
            : WikiL10n.T($"⋮⋮ 快速 AI · {focusedTitle}",$"⋮⋮ Quick AI · {focusedTitle}");
        VanillaWikiTheme.DrawBorderedText(sb,title,Bounds.Location.ToVector2()+new Vector2(9,5),VanillaWikiTheme.AccentGold,0.80f);
    }
}
