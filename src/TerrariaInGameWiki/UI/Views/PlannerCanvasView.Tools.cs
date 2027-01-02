using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class PlannerCanvasView
{
    private enum CanvasToolMode { Select, Pen, Eraser, Text }
    private enum EraserMode { WholeStroke, CircleArea }

    private static readonly (string Name, string Hex, Color Col)[] TextColorPresets =
    [
        (WikiUi.T("淡黄","Pale yellow"), "#FFF4CC", new Color(255, 244, 204)),
        (WikiUi.T("纯白","White"), "#F4F7FF", new Color(244, 247, 255)),
        (WikiUi.T("亮金","Gold"), "#FFE745", new Color(255, 231, 69)),
        (WikiUi.T("天蓝","Sky"), "#84DCFF", new Color(132, 220, 255)),
        (WikiUi.T("翠绿","Green"), "#78F09C", new Color(120, 240, 156)),
        (WikiUi.T("浅红","Pink"), "#FF9E9E", new Color(255, 158, 158))
    ];

    private static readonly (string Hex, Color Col)[] PenPalette =
    [
        ("#FFE745", new Color(255, 231, 69)),
        ("#84DCFF", new Color(132, 220, 255)),
        ("#78F09C", new Color(120, 240, 156)),
        ("#FF7B7B", new Color(255, 123, 123)),
        ("#F4F7FF", new Color(244, 247, 255))
    ];

    private CanvasToolMode toolMode = CanvasToolMode.Select;
    private PlannerStrokeStyle penStyle = PlannerStrokeStyle.Freehand;
    private string penColorHex = "#FFE745";
    private float penThickness = 2.6f;
    private EraserMode eraserMode = EraserMode.WholeStroke;
    private float eraserRadiusWorld = 24f;

    private List<PlannerStrokePoint>? activeStrokePoints;
    private bool erasingDrag;
    private bool erasedAnyInDrag;

    private string? draggingTextId;
    private Vector2 dragTextStartMouseWorld;
    private Vector2 dragTextInitialPos;
    private Vector2 dragTextPreviewPos;
    private string? lastClickedTextId;
    private double lastTextClickTime;

    // Direct in-place canvas text editing (NO modal popup box, 100% native Chinese IME support!)
    private string? inlineEditFreeTextId;
    private PlannerTextAnnotation? draftText;
    private string? inlineBoardId;
    private string? inlineEditNoteNodeId;
    private string inlineBuffer = "";
    private int inlineCaret;
    private int inlineBlink;
    private Rectangle inlineLastRect;
    private bool inlineSavePending;
    private Keys inlineHeldKey;
    private float inlineRepeatTimer;
    private bool inlinePrevEnter;

    private readonly List<(Rectangle Rect, Action OnClick, string? Tip)> toolDockZones = [];
    private Rectangle toolDockRect, styleDockRect;
    private bool OverToolDock(Point mouse)=>toolDockRect.Contains(mouse) || styleDockRect.Contains(mouse);
    private bool prevV, prevP, prevE, prevT, prevF;
    private bool highlightFrontier;
    private ulong liveProgressTick = ulong.MaxValue;
    private WorldProgressSnapshot? cachedWorldProgress;

    private readonly record struct NodeLiveStatus(
        bool IsEntity,
        bool OwnedEnough,
        bool Craftable,
        bool BossDefeated,
        int OwnedCount,
        int RequiredCount,
        string? LiveBadge,
        Color BadgeColor,
        int Shortfall=0);

    private WorldProgressSnapshot? GetCachedProgress()
    {
        if (facade is null) return null;
        if (cachedWorldProgress is null || liveProgressTick == ulong.MaxValue || Main.GameUpdateCount - liveProgressTick >= 30)
        {
            liveProgressTick = Main.GameUpdateCount;
            cachedWorldProgress = facade.Progression.CaptureCurrentProgress();
        }
        return cachedWorldProgress;
    }

    private PlannerBoard? liveBoard;
    private IReadOnlyDictionary<int,int>? liveMaterials;
    private WorldProgressSnapshot? liveProgress;
    private Dictionary<string,NodeLiveStatus> nodeStatuses=[];
    private HashSet<string>? cachedFrontier;

    // Items from mods and NPC progress must stay on the game thread. Resolve
    // them in short batches while the prepared document is still cancellable.
    private Dictionary<string,NodeLiveStatus>? previewStatuses;
    private PlannerWorkspace? previewVersion;
    private IReadOnlyDictionary<int,int>? previewStock;
    private int checkedNodes;
    internal void ClearRecipePreview()
    {
        previewStatuses=null;previewVersion=null;previewStock=null;checkedNodes=0;
    }
    internal bool CheckRecipePreview(RecipeBuild job,ref int count)
    {
        var prepared=job.Work.Result;
        var workspace=prepared.Workspace;
        var board=workspace.Boards.First(b=>b.Id==workspace.ActiveBoardId);
        if(!ReferenceEquals(previewVersion,workspace))
        {
            previewVersion=workspace;previewStock=job.Inventory??TerrariaInventory.Counts;
            previewStatuses=new(board.Nodes.Count);checkedNodes=0;
        }
        long start=System.Diagnostics.Stopwatch.GetTimestamp();
        while(checkedNodes<board.Nodes.Count)
        {
            var node=board.Nodes[checkedNodes++];
            previewStatuses![node.Id]=EvaluateNodeLiveStatus(node,previewStock!);
            if(checkedNodes%32==0 && System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds>=2.5)break;
        }
        count=Math.Max(0,prepared.Added.Count-(board.Nodes.Count-checkedNodes));
        return checkedNodes==board.Nodes.Count;
    }
    private static bool SameSources(IReadOnlyDictionary<int,int> a,IReadOnlyDictionary<int,int> b)
    {
        var x=(a as KnownMaterialCounts)?.Breakdown;
        var y=(b as KnownMaterialCounts)?.Breakdown;
        return ReferenceEquals(x,y) || x!=null && y!=null && x.SameOrigins(y);
    }
    private static bool SameStock(IReadOnlyDictionary<int,int>? a,IReadOnlyDictionary<int,int> b)=>
        ReferenceEquals(a,b) || a!=null && SameSources(a,b) && a.Count==b.Count && KnownMaterialCounts.Scope(a)==KnownMaterialCounts.Scope(b) &&
        a.All(kv=>b.TryGetValue(kv.Key,out var value) && kv.Value==value);

    private Dictionary<string,NodeLiveStatus> LiveStatuses(PlannerBoard board)
    {
        var inventory=TerrariaInventory.Counts;
        var progress=GetCachedProgress();
        bool changed=!ReferenceEquals(liveBoard,board);
        if(changed || !ReferenceEquals(liveMaterials,inventory) || !ReferenceEquals(liveProgress,progress))
        {
            if(changed && previewStatuses!=null && facade?.Planner is PlannerService ps &&
                ReferenceEquals(ps.ReadVersion,previewVersion) && SameStock(previewStock,inventory))
                nodeStatuses=previewStatuses;
            else if(changed || !SameStock(liveMaterials,inventory) ||
                (!ReferenceEquals(liveProgress,progress) && board.Nodes.Any(n=>n.NpcId is >0)))
                nodeStatuses=board.Nodes.ToDictionary(n=>n.Id,n=>EvaluateNodeLiveStatus(n,inventory));
            if(inventory is KnownMaterialCounts {Breakdown:{} sources} && sources.Table is {Synced:true} table)
            {
                var budgets=new Dictionary<string,ExchangeBudget>();
                foreach(var node in board.Nodes)
                {
                    int item=node.ItemId??0;
                    if(!string.IsNullOrEmpty(node.ModItemFullName))
                        item=Terraria.ModLoader.ModContent.TryFind<Terraria.ModLoader.ModItem>(node.ModItemFullName,out var current)?current.Type:0;
                    if(item<=0)continue;
                    var status=nodeStatuses[node.Id];
                    if(status.OwnedEnough || status.Craftable || status.RequiredCount<=0)continue;
                    var scope=forest.Scope(node);
                    if(!budgets.TryGetValue(scope,out var budget))budgets.Add(scope,budget=new ExchangeBudget(table));
                    int n=budget.Reserve(item,status.RequiredCount-status.OwnedCount);
                    if(n>0)nodeStatuses[node.Id]=status with {LiveBadge=WikiUi.T($"已有 {status.OwnedCount}/{status.RequiredCount} · 可兑 {n}",
                        $"Stock {status.OwnedCount}/{status.RequiredCount} · Buy {n}"),BadgeColor=Color.Orange};
                }
            }
            liveBoard=board;liveMaterials=inventory;liveProgress=progress;
        }
        return nodeStatuses;
    }

    private NodeLiveStatus EvaluateNodeLiveStatus(PlannerNode node,IReadOnlyDictionary<int,int> inventory)
    {
        if (facade is null)
            return default;

        int req = Math.Max(1, node.Count);
        int? itemId = node.ItemId;
        if (!string.IsNullOrEmpty(node.ModItemFullName))
            itemId=Terraria.ModLoader.ModContent.TryFind<Terraria.ModLoader.ModItem>(node.ModItemFullName,out var modItem)?modItem.Type:null;

        if (itemId is int id && id > 0)
        {
            int owned = inventory.GetValueOrDefault(id);
            RecipeTree.State? allocation=null;
            if(node.MaterialRequirement is {Position:not null} nested)
            {
                allocation=RecipeTree.Progress(facade.Repository,nested,inventory);
                if(allocation==null)return new(true,false,false,false,0,req,WikiUi.T("所选路线已失效","Route unavailable"),Color.Orange);
                req=allocation.Needed;owned=allocation.Owned;
                if(req==0)return new(true,true,false,false,0,0,WikiUi.T("上级已满足","Parent fulfilled"),VanillaWikiTheme.TextMuted);
            }
            else if (node.MaterialRequirement is { } source)
            {
                int? credit = RecipeRoute.Credit(facade.Repository,source,inventory,out int? outstanding);
                req=outstanding??req;
                if(req==0 && credit.HasValue)return new(true,true,false,false,0,0,WikiUi.T("上级已满足","Parent fulfilled"),VanillaWikiTheme.TextMuted);
                if (!credit.HasValue) return new(true,false,false,false,0,req,WikiUi.T("所选配方已失效","Recipe unavailable"),Color.Orange);
                owned = credit.Value;
            }
            bool enough = owned >= req;
            bool craftable = false;
            var itemInfo = facade.Repository.ResolveLink(new WikiLinkTarget(ItemId: id))?.RuntimeData?.Item;
            var selected = node.SelectedRecipe == null ? null : RecipeRoute.Find(itemInfo,node.SelectedRecipe);
            if (node.SelectedRecipe != null && selected == null)
                return new(true,enough,false,false,owned,req,WikiUi.T("所选配方已失效","Recipe unavailable"),Color.Orange);
            if(allocation!=null)craftable=allocation.DirectReady;
            else if (!enough && itemInfo is { CraftedFrom.Count: > 0 })
            {
                foreach (WikiRecipe r in selected == null ? itemInfo.CraftedFrom : (IEnumerable<WikiRecipe>)[selected])
                {
                    if(r.Stack<=0)continue;
                    int crafts=(int)(((long)req-owned+r.Stack-1)/r.Stack);
                    if(RecipeMaterials.Covers(r.Ingredients,inventory,crafts)){craftable=true;break;}
                }
            }

            if(enough && inventory is KnownMaterialCounts {Breakdown:{} breakdown} &&
                breakdown.ModStock.GetValueOrDefault("MagicStorage")?.GetValueOrDefault(id)>0)
                return new(true,true,false,false,owned,req,WikiUi.Format("含魔法存储 {0}/{1}","Incl. MS {0}/{1}",owned,req),Color.Plum);
            if (enough)
                return new(true, true, false, false, owned, req, req > 1 ? WikiUi.T($"✓ 已有 {owned}/{req}", $"✓ {owned}/{req}") : WikiUi.Format("✓ 已有 {0}","✓ Owned {0}",owned), new Color(118, 242, 156));
            if (craftable)
                return new(true, false, true, false, owned, req, WikiUi.T("✦ 目标材料齐", "✦ Materials ready"), VanillaWikiTheme.AccentGold);
            var scope=KnownMaterialCounts.Scope(inventory);
            if(scope!=ChestCoverage.Complete)return new(true,false,false,false,owned,req,WikiUi.T($"已核实 {owned}/{req} · {KnownMaterialCounts.Label(scope)}",$"Verified {owned}/{req}"),Color.Khaki);
            return new(true, false, false, false, owned, req, node.MaterialRequirement != null ? WikiUi.Format("还缺 {0}（{1}/{2}）","Need {0} ({1}/{2})",req-owned,owned,req) : WikiUi.Format("库存 {0}/{1}","Stock {0}/{1}",owned,req), VanillaWikiTheme.TextMuted,Math.Max(0,req-owned-(allocation?.FromPlanned??0)));
        }

        if (node.NpcId is int npcId && npcId > 0 && node.Icon?.ModFullName is null)
        {
            bool defeated = GetCachedProgress()?.Defeated(npcId) == true;
            if (defeated)
                return new(true, false, false, true, 0, 1, WikiUi.T("✦ 世界已击败", "✦ Defeated"), VanillaWikiTheme.AccentGold);
        }

        return default;
    }

    private HashSet<string> ComputeActionableFrontier(PlannerBoard board, Dictionary<string, NodeLiveStatus> liveMap)
    {
        var upstreamByTarget = new Dictionary<string, List<string>>();
        foreach (PlannerEdge e in board.Edges)
        {
            if (e.Style != PlannerEdgeStyle.Arrow) continue;
            if (!upstreamByTarget.TryGetValue(e.ToNodeId, out var list))
                upstreamByTarget[e.ToNodeId] = list = [];
            list.Add(e.FromNodeId);
        }

        var nodeById = board.Nodes.ToDictionary(n => n.Id);
        var frontier = new HashSet<string>();
        foreach (PlannerNode node in board.Nodes)
        {
            if (node.Status == PlannerNodeStatus.Done)
                continue;
            NodeLiveStatus live = liveMap.GetValueOrDefault(node.Id);
            if (live.Craftable || live.OwnedEnough || live.BossDefeated)
            {
                frontier.Add(node.Id);
                continue;
            }
            if (!upstreamByTarget.TryGetValue(node.Id, out var prereqs) || prereqs.Count == 0)
            {
                frontier.Add(node.Id);
                continue;
            }
            bool allPrereqsReady = true;
            foreach (string pid in prereqs)
            {
                if (!nodeById.TryGetValue(pid, out var pNode)) continue;
                NodeLiveStatus pLive = liveMap.GetValueOrDefault(pid);
                if (pNode.Status != PlannerNodeStatus.Done && !pLive.OwnedEnough && !pLive.BossDefeated)
                {
                    allPrereqsReady = false;
                    break;
                }
            }
            if (allPrereqsReady)
                frontier.Add(node.Id);
        }
        return frontier;
    }

    private bool IsInlineEditingText => inlineEditFreeTextId is not null || inlineEditNoteNodeId is not null;

    protected override Rectangle CandidateAnchor=>inlineLastRect.Width>0?inlineLastRect:GetDimensions().ToRectangle();
    public override void Blur()
    {
        if(IsInlineEditingText)CommitInlineTextEdit();
        else base.Blur();
    }
    internal override void DeliverSubmit(){if(inlineSavePending)CommitInlineTextEdit();}

    private void BeginInlineEdit(string? freeTextId, string? noteNodeId, string initial)
    {
        CommitInlineTextEdit();
        BeginInput();
        inlineBoardId=facade?.Planner.ActiveBoardId;
        inlineEditFreeTextId = freeTextId;
        inlineEditNoteNodeId = noteNodeId;
        inlineBuffer = (initial ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\r\n", "\n").Replace('\r', '\n');
        inlineCaret = inlineBuffer.Length;
        inlineBlink = 0;
        inlineHeldKey = Keys.None;
        inlinePrevEnter = Keyboard.GetState().IsKeyDown(Keys.Enter);

        onStatusMessage(WikiUi.T("按 Enter 换行，按 Esc 或 Ctrl+Enter 保存便签。","Enter adds a line. Esc or Ctrl+Enter saves the note."));
    }

    private void CommitInlineTextEdit()
    {
        if (!IsInlineEditingText) return;
        string? freeId = inlineEditFreeTextId;
        string? noteId = inlineEditNoteNodeId;
        string finalText = inlineBuffer.TrimEnd();

        var fresh=draftText;
        var boardId=inlineBoardId;
        draftText=null;
        inlineBoardId=null;
        inlineEditFreeTextId = null;
        inlineEditNoteNodeId = null;
        inlineBuffer = "";
        inlineSavePending=false;base.Blur();

        if (facade is null || boardId!=facade.Planner.ActiveBoardId) return;
        bool changed=false;
        bool remove=string.IsNullOrWhiteSpace(finalText);
        if(fresh!=null)
        {
            // A blank draft must leave the undo and redo stacks alone.
            if(!remove)
            {
                facade.Planner.AddText(finalText,fresh.X,fresh.Y,fresh.BoundNodeId,fresh.ColorHex,fresh.Scale);
                changed=true;
            }
        }
        else if(freeId!=null)
            changed=remove ? facade.Planner.RemoveText(freeId) : facade.Planner.UpdateText(freeId,text:finalText);
        else if(noteId!=null)
            changed=facade.Planner.UpdateNode(noteId,note:remove?"":finalText);

        onStatusMessage(!changed ? WikiUi.T("没有改动。","No changes.") :
            remove ? WikiUi.T("便签已移除，按 Ctrl+Z 撤销。","Note removed. Ctrl+Z to undo.") :
            WikiUi.T("便签已保存，按 Ctrl+Z 撤销。","Note saved. Ctrl+Z to undo."));
    }

    private void OpenFreeTextEditor(PlannerTextAnnotation item) => BeginInlineEdit(item.Id, null, item.Text);
    private void OpenNodeNoteMultilineEditor(PlannerNode node) => BeginInlineEdit(null, node.Id, node.Note);

    private void CreateFreeTextAt(Vector2 worldPos, string? boundNodeId = null)
    {
        if (facade is null) return;
        float x = worldPos.X;
        float y = worldPos.Y;
        if (boundNodeId is not null)
        {
            var b = GetCachedBoard(out var nm);
            if (nm.TryGetValue(boundNodeId, out var owner))
            {
                x = worldPos.X - owner.X;
                y = worldPos.Y - owner.Y;
            }
        }
        var created=new PlannerTextAnnotation{X=x,Y=y,BoundNodeId=boundNodeId};
        toolMode = CanvasToolMode.Select;
        BeginInlineEdit(created.Id, null, "");
        draftText=created;
    }

    private void MoveInlineCaretVertical(int dir)
    {
        int lineStart = inlineCaret==0?-1:inlineBuffer.LastIndexOf('\n',inlineCaret-1);
        int col = lineStart < 0 ? inlineCaret : inlineCaret - (lineStart + 1);
        if (dir < 0)
        {
            if (lineStart < 0) { inlineCaret = 0; return; }
            int prevEnd = lineStart;
            int prevStart = prevEnd > 0 ? inlineBuffer.LastIndexOf('\n', prevEnd - 1) : -1;
            int prevLen = prevEnd - (prevStart + 1);
            inlineCaret = (prevStart + 1) + Math.Min(col, prevLen);
        }
        else
        {
            int nextNl = inlineBuffer.IndexOf('\n', inlineCaret);
            if (nextNl < 0) { inlineCaret = inlineBuffer.Length; return; }
            int nextStart = nextNl + 1;
            int nextEnd = inlineBuffer.IndexOf('\n', nextStart);
            if (nextEnd < 0) nextEnd = inlineBuffer.Length;
            inlineCaret = nextStart + Math.Min(col, nextEnd - nextStart);
        }
    }

    private void ApplyInlineNavKey(Keys key)
    {
        inlineBlink = 0;
        switch (key)
        {
            case Keys.Left: if (inlineCaret > 0) inlineCaret--; break;
            case Keys.Right: if (inlineCaret < inlineBuffer.Length) inlineCaret++; break;
            case Keys.Up: MoveInlineCaretVertical(-1); break;
            case Keys.Down: MoveInlineCaretVertical(1); break;
            case Keys.Home:
                {
                    int ls = inlineCaret==0?-1:inlineBuffer.LastIndexOf('\n',inlineCaret-1);
                    inlineCaret = ls < 0 ? 0 : ls + 1;
                    break;
                }
            case Keys.End:
                {
                    int le = inlineBuffer.IndexOf('\n', inlineCaret);
                    inlineCaret = le < 0 ? inlineBuffer.Length : le;
                    break;
                }
            case Keys.Delete:
                if (inlineCaret < inlineBuffer.Length) inlineBuffer = inlineBuffer.Remove(inlineCaret, 1);
                break;
        }
    }

    private void UpdateInlineTextInput(GameTime gameTime, bool leftPressed, bool rightPressed, Point mouse)
    {
        if (!IsInlineEditingText) return;
        inlineBlink++;
        ClaimTextInput();

        // Click outside active text area commits and exits cleanly
        if ((leftPressed || rightPressed) && !inlineLastRect.Contains(mouse))
        {
            CommitInlineTextEdit();
            return;
        }

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        KeyboardState kb = Keyboard.GetState();
        if (!ImeOwnsKeys)
        {
            Keys nav = Keys.None;
            if (kb.IsKeyDown(Keys.Left)) nav = Keys.Left;
            else if (kb.IsKeyDown(Keys.Right)) nav = Keys.Right;
            else if (kb.IsKeyDown(Keys.Up)) nav = Keys.Up;
            else if (kb.IsKeyDown(Keys.Down)) nav = Keys.Down;
            else if (kb.IsKeyDown(Keys.Home)) nav = Keys.Home;
            else if (kb.IsKeyDown(Keys.End)) nav = Keys.End;
            else if (kb.IsKeyDown(Keys.Delete)) nav = Keys.Delete;

            if (nav != Keys.None)
            {
                if (nav != inlineHeldKey)
                {
                    inlineHeldKey = nav;
                    inlineRepeatTimer = 0.35f;
                    ApplyInlineNavKey(nav);
                }
                else
                {
                    inlineRepeatTimer -= dt;
                    if (inlineRepeatTimer <= 0f)
                    {
                        inlineRepeatTimer = 0.045f;
                        ApplyInlineNavKey(nav);
                    }
                }
            }
            else inlineHeldKey = Keys.None;
        }
    }

    private void PollInlineImeInDraw()
    {
        if (!IsInlineEditingText) return;
        ClaimTextInput();
        inlineCaret=Math.Clamp(inlineCaret,0,inlineBuffer.Length);
        var keys=Keyboard.GetState();
        bool composing=Editing,enter=keys.IsKeyDown(Keys.Enter);
        bool ctrl=keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        string prefix=inlineBuffer[..inlineCaret],suffix=inlineBuffer[inlineCaret..];
        string next=Main.GetInputText(prefix,allowMultiLine:true).Replace("\r\n","\n").Replace('\r','\n');
        if(next!=prefix && !((composing || ImeOwnsKeys) && next.Length<prefix.Length && keys.IsKeyDown(Keys.Back)))
        {
            inlineBuffer=next+suffix;inlineCaret=next.Length;inlineBlink=0;
        }
        if(imeState.Consume(composing || Editing,Main.inputTextEnter || ctrl && enter && !inlinePrevEnter,
            enter,ImeTextEntryState.CommittedNonAscii(prefix,next)))
        {
            if(ctrl)inlineSavePending=true;
            else{inlineBuffer=inlineBuffer.Insert(inlineCaret,"\n");inlineCaret++;inlineBlink=0;}
        }
        inlinePrevEnter=enter;
    }

    private Vector2 GetTextWorldPos(PlannerTextAnnotation item, Dictionary<string, PlannerNode> nodeMap)
    {
        Vector2 raw = draggingTextId == item.Id ? dragTextPreviewPos : new Vector2(item.X, item.Y);
        if (item.BoundNodeId is not null && nodeMap.TryGetValue(item.BoundNodeId, out PlannerNode? owner))
            return GetNodeEffectiveWorldPos(owner) + raw;
        return raw;
    }

    private Rectangle GetTextScreenBounds(PlannerTextAnnotation item, Dictionary<string, PlannerNode> nodeMap, Rectangle canvas, out string[] lines, out float fontScale)
    {
        fontScale = Math.Clamp(0.76f * item.Scale * viewZoom, 0.44f, 1.80f);
        bool editingThis = inlineEditFreeTextId == item.Id;
        string raw = editingThis ? inlineBuffer : item.Text;
        string preedit = editingThis ? (Ime.CompositionString ?? "") : "";
        if (editingThis)
        {
            int c = Math.Clamp(inlineCaret, 0, raw.Length);
            raw = raw[..c] + preedit + raw[c..];
        }
        string content = string.IsNullOrEmpty(raw)
            ? (editingThis ? " " : " ")
            : raw.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\r\n", "\n").Replace('\r', '\n');
        lines = content.Split('\n');
        float maxW = editingThis ? 60f : 24f;
        foreach (string line in lines)
        {
            float w = VanillaWikiTheme.MeasureText(line, fontScale).X;
            if (w > maxW) maxW = w;
        }
        float lineH = Math.Max(14f, VanillaWikiTheme.MeasureText("测A", fontScale).Y + 2f);
        float totalH = Math.Max(lineH, lines.Length * lineH);
        Vector2 screen = WorldToScreen(GetTextWorldPos(item, nodeMap), canvas);
        return new Rectangle((int)Math.Round(screen.X - 4), (int)Math.Round(screen.Y - 3), (int)Math.Ceiling(maxW + 14), (int)Math.Ceiling(totalH + 6));
    }

    private Rectangle GetPureNoteScreenBounds(PlannerNode node, Rectangle canvas, out string[] lines, out float fontScale)
    {
        fontScale = Math.Clamp(0.70f * viewZoom, 0.42f, 1.30f);
        bool editingThis = inlineEditNoteNodeId == node.Id;
        var (cw, _, _, _) = GetCardMetrics();
        float wrapW = Math.Max(90f, (cw * GetSafeNodeScale(node) - 8f) * viewZoom);
        string raw = editingThis ? inlineBuffer : (node.Note ?? "");
        if (editingThis)
        {
            string preedit = Ime.CompositionString ?? "";
            int c = Math.Clamp(inlineCaret, 0, raw.Length);
            raw = raw[..c] + preedit + raw[c..];
        }
        string normalized = raw.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\r\n", "\n").Replace('\r', '\n');
        if (editingThis)
        {
            lines = normalized.Split('\n');
        }
        else
        {
            List<string> wrapped = [];
            foreach (string para in normalized.Split('\n'))
            {
                if (string.IsNullOrEmpty(para)) wrapped.Add("");
                else wrapped.AddRange(AdventureLayout.WrapWords(para, wrapW, fontScale));
            }
            lines = wrapped.Count > 0 ? wrapped.ToArray() : [""];
        }
        float maxW = editingThis ? 60f : 24f;
        foreach (string line in lines)
        {
            float w = VanillaWikiTheme.MeasureText(line, fontScale).X;
            if (w > maxW) maxW = w;
        }
        float lineH = Math.Max(13f, VanillaWikiTheme.MeasureText("测A", fontScale).Y + 2f);
        float totalH = Math.Max(lineH, lines.Length * lineH);
        Vector2 nodeWorld = GetNodeEffectiveWorldPos(node);
        Vector2 offset = draggingNoteNodeId == node.Id ? dragNotePreviewOffset : NoteOffset(node);
        Vector2 screen = WorldToScreen(nodeWorld + offset, canvas);
        return new Rectangle((int)Math.Round(screen.X - 3), (int)Math.Round(screen.Y - 2), (int)Math.Ceiling(maxW + 12), (int)Math.Ceiling(totalH + 4));
    }

    private void DrawInlineCaretInLines(SpriteBatch sb, Rectangle bounds, string[] lines, float fontScale, float lineH, int padX, int padY)
    {
        if ((inlineBlink / 26) % 2 != 0) return;
        int caretWithPreedit = Math.Clamp(inlineCaret, 0, inlineBuffer.Length) + (Ime.CompositionString?.Length ?? 0);
        int cursor = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int end = cursor + lines[i].Length;
            if (caretWithPreedit >= cursor && caretWithPreedit <= end)
            {
                int col = Math.Clamp(caretWithPreedit - cursor, 0, lines[i].Length);
                float cx = bounds.X + padX + VanillaWikiTheme.MeasureText(lines[i][..col], fontScale).X;
                float cy = bounds.Y + padY + i * lineH;
                sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)Math.Round(cx), (int)Math.Round(cy), 2, Math.Max(12, (int)lineH - 2)), VanillaWikiTheme.AccentGold);
                return;
            }
            cursor = end + 1;
        }
    }

    private PlannerTextAnnotation? FindHitFreeText(PlannerBoard board, Dictionary<string, PlannerNode> nodeMap, Rectangle canvas, Point mouse)
    {
        var texts = board.Texts;
        if (texts is null || texts.Count == 0) return null;
        for (int i = texts.Count - 1; i >= 0; i--)
        {
            if (GetTextScreenBounds(texts[i], nodeMap, canvas, out _, out _).Contains(mouse))
                return texts[i];
        }
        return null;
    }

    private void HandleToolModeHotkeys()
    {
        KeyboardState kb = Keyboard.GetState();
        bool ctrl = kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl);
        bool kV = kb.IsKeyDown(Keys.V);
        bool kP = kb.IsKeyDown(Keys.P);
        bool kE = kb.IsKeyDown(Keys.E);
        bool kT = kb.IsKeyDown(Keys.T);
        bool kF = kb.IsKeyDown(Keys.F);

        if (!IsAnyInputFocused && !contextMenuOpen && !ctrl)
        {
            if (kV && !prevV) { toolMode = CanvasToolMode.Select; activeStrokePoints = null; SoundEngine.PlaySound(SoundID.MenuTick); onStatusMessage(WikiUi.T("切换工具：选择 / 拖拽 (V)","Select / move (V)")); }
            else if (kP && !prevP) { toolMode = CanvasToolMode.Pen; SoundEngine.PlaySound(SoundID.MenuTick); onStatusMessage(WikiUi.T("切换工具：画笔 (P) · 左键绘画，右键或 V 返回选择","Draw (P) · Right-click or V to select")); }
            else if (kE && !prevE) { toolMode = CanvasToolMode.Eraser; activeStrokePoints = null; SoundEngine.PlaySound(SoundID.MenuTick); onStatusMessage(WikiUi.T("切换工具：橡皮擦 (E) · 支持整线/圆形区域擦除","Erase (E) · Stroke or circle")); }
            else if (kT && !prevT) { toolMode = CanvasToolMode.Text; activeStrokePoints = null; SoundEngine.PlaySound(SoundID.MenuTick); onStatusMessage(WikiUi.T("切换工具：原地插入文本 (T) · 点击画布任意位置直接打字","Text (T) · Click to type")); }
            else if (kF && !prevF) { highlightFrontier = !highlightFrontier; SoundEngine.PlaySound(SoundID.MenuTick); onStatusMessage(highlightFrontier ? WikiUi.T("已开启「高亮可推进前沿」：脉动金框标出当前可立即执行的节点！","Gold borders highlight available actions.") : WikiUi.T("已关闭前沿高亮。","Next actions hidden.")); }
        }

        prevV = kV; prevP = kP; prevE = kE; prevT = kT; prevF = kF;
    }

    private bool HandleToolDockAndCanvasTools(
        GameTime gameTime,
        PlannerBoard board,
        Dictionary<string, PlannerNode> nodeMap,
        Rectangle canvas,
        Point mouse,
        bool inCanvas,
        bool leftDown, bool leftPressed, bool leftReleased,
        bool rightPressed)
    {
        if (facade is null) return false;

        if (IsInlineEditingText)
        {
            UpdateInlineTextInput(gameTime, leftPressed, rightPressed, mouse);
            return true;
        }

        // 1. Click inside floating tool dock
        if (leftPressed && OverToolDock(mouse))
        {
            for (int i = toolDockZones.Count - 1; i >= 0; i--)
            {
                if (toolDockZones[i].Rect.Contains(mouse))
                {
                    toolDockZones[i].OnClick();
                    return true;
                }
            }
            return true;
        }
        if (OverToolDock(mouse) && !(leftReleased && (activeStrokePoints!=null || erasingDrag || draggingTextId!=null)))
            return false;

        // 2. Active Text tool: click anywhere in canvas to start direct in-place typing (no popup box!)
        if (toolMode == CanvasToolMode.Text)
        {
            if (rightPressed) { toolMode = CanvasToolMode.Select; onStatusMessage(WikiUi.T("已切回选择模式。","Selection mode.")); return true; }
            if (leftPressed && inCanvas)
            {
                PlannerNode? hitNode = FindHitNode(board, canvas, mouse);
                CreateFreeTextAt(ScreenToWorld(Main.MouseScreen, canvas), hitNode?.Id);
                return true;
            }
            return inCanvas && (leftDown || leftPressed);
        }

        // 3. Active Pen tool
        if (toolMode == CanvasToolMode.Pen)
        {
            if (rightPressed) { activeStrokePoints = null; toolMode = CanvasToolMode.Select; onStatusMessage(WikiUi.T("已切回选择模式。","Selection mode.")); return true; }
            if (leftPressed && inCanvas)
            {
                Vector2 wp = ScreenToWorld(Main.MouseScreen, canvas);
                activeStrokePoints = [new PlannerStrokePoint(wp.X, wp.Y), new PlannerStrokePoint(wp.X, wp.Y)];
                return true;
            }
            if (activeStrokePoints is not null && leftDown)
            {
                Vector2 wp = ScreenToWorld(Main.MouseScreen, canvas);
                if (penStyle == PlannerStrokeStyle.Freehand)
                {
                    var last = activeStrokePoints[^1];
                    if (Vector2.DistanceSquared(new Vector2(last.X, last.Y), wp) >= 9f)
                        activeStrokePoints.Add(new PlannerStrokePoint(wp.X, wp.Y));
                }
                else
                {
                    activeStrokePoints[^1] = new PlannerStrokePoint(wp.X, wp.Y);
                }
                return true;
            }
            if (activeStrokePoints is not null && leftReleased)
            {
                if (activeStrokePoints.Count >= 2 &&
                    activeStrokePoints.Any(point=>point!=activeStrokePoints[0]))
                {
                    facade.Planner.AddStroke(new PlannerStroke
                    {
                        Style = penStyle,
                        ColorHex = penColorHex,
                        Thickness = penThickness,
                        Points = activeStrokePoints
                    });
                }
                activeStrokePoints = null;
                return true;
            }
            return false;
        }

        // 4. Active Eraser tool (Whole-Stroke OR Circular Area erase)
        if (toolMode == CanvasToolMode.Eraser)
        {
            if (rightPressed) { erasingDrag = false; toolMode = CanvasToolMode.Select; onStatusMessage(WikiUi.T("已切回选择模式。","Selection mode.")); return true; }
            if (leftPressed && inCanvas) { erasingDrag = true; erasedAnyInDrag = false; }
            if (erasingDrag && leftDown && inCanvas)
            {
                ApplyEraserAt(board, ScreenToWorld(Main.MouseScreen, canvas));
                return true;
            }
            if (erasingDrag && leftReleased)
            {
                erasingDrag = false;
                if (erasedAnyInDrag) SoundEngine.PlaySound(SoundID.MenuTick);
                return true;
            }
            return false;
        }

        // 5. Select mode: dragging / double-clicking free text annotations
        if (draggingTextId is not null)
        {
            if (leftDown)
            {
                Vector2 curW = ScreenToWorld(Main.MouseScreen, canvas);
                dragTextPreviewPos = dragTextInitialPos + (curW - dragTextStartMouseWorld);
                return true;
            }
            if (leftReleased)
            {
                string id = draggingTextId;
                draggingTextId = null;
                facade.Planner.UpdateText(id, x: dragTextPreviewPos.X, y: dragTextPreviewPos.Y);
                return true;
            }
        }

        if (leftPressed && inCanvas && linkingFromNodeId is null && pasteNodes is null && draggingMaterialBlock is null)
        {
            if (FindHitFreeText(board, nodeMap, canvas, mouse) is { } hitText)
            {
                double now = gameTime.TotalGameTime.TotalSeconds;
                if (lastClickedTextId == hitText.Id && now - lastTextClickTime < 0.35)
                {
                    lastClickedTextId = null;
                    OpenFreeTextEditor(hitText);
                    return true;
                }
                lastClickedTextId = hitText.Id;
                lastTextClickTime = now;
                draggingTextId = hitText.Id;
                dragTextStartMouseWorld = ScreenToWorld(Main.MouseScreen, canvas);
                dragTextInitialPos = new Vector2(hitText.X, hitText.Y);
                dragTextPreviewPos = dragTextInitialPos;
                return true;
            }
        }

        if (rightPressed && inCanvas && linkingFromNodeId is null && pasteNodes is null && draggingMaterialBlock is null)
        {
            if (FindHitFreeText(board, nodeMap, canvas, mouse) is { } hitText)
            {
                OpenFreeTextContextMenu(hitText, board, nodeMap, Main.MouseScreen);
                SoundEngine.PlaySound(SoundID.MenuTick);
                return true;
            }
        }

        return false;
    }

    private void ApplyEraserAt(PlannerBoard board, Vector2 worldPt)
    {
        if (facade is null || board.Strokes is null || board.Strokes.Count == 0)
            return;
        float r = eraserMode == EraserMode.WholeStroke ? Math.Max(12f, 14f / Math.Max(0.25f, viewZoom)) : eraserRadiusWorld;

        if (eraserMode == EraserMode.WholeStroke)
        {
            foreach (PlannerStroke s in board.Strokes)
            {
                for (int i = 0; i < s.Points.Count - 1; i++)
                {
                    Vector2 a = new(s.Points[i].X, s.Points[i].Y);
                    Vector2 b = new(s.Points[i + 1].X, s.Points[i + 1].Y);
                    if (DistanceToSegment(worldPt, a, b) <= r)
                    {
                        facade.Planner.RemoveStroke(s.Id);
                        erasedAnyInDrag = true;
                        return;
                    }
                }
            }
        }
        else
        {
            float rSq = r * r;
            bool changed = false;
            var nextStrokes = new List<PlannerStroke>(board.Strokes.Count);
            foreach (PlannerStroke s in board.Strokes)
            {
                if (s.Style != PlannerStrokeStyle.Freehand || s.Points.Count <= 2)
                {
                    bool hit = false;
                    for (int i = 0; i < s.Points.Count - 1; i++)
                    {
                        if (DistanceToSegment(worldPt, new Vector2(s.Points[i].X, s.Points[i].Y), new Vector2(s.Points[i + 1].X, s.Points[i + 1].Y)) <= r)
                        {
                            hit = true;
                            break;
                        }
                    }
                    if (hit) changed = true;
                    else nextStrokes.Add(s);
                }
                else
                {
                    List<PlannerStrokePoint> curRun = [];
                    bool touched = false;
                    foreach (var pt in s.Points)
                    {
                        if (Vector2.DistanceSquared(new Vector2(pt.X, pt.Y), worldPt) <= rSq)
                        {
                            touched = true;
                            if (curRun.Count >= 2)
                                nextStrokes.Add(new PlannerStroke { Style = s.Style, ColorHex = s.ColorHex, Thickness = s.Thickness, Points = curRun });
                            curRun = [];
                        }
                        else
                        {
                            curRun.Add(pt);
                        }
                    }
                    if (!touched) nextStrokes.Add(s);
                    else
                    {
                        changed = true;
                        if (curRun.Count >= 2)
                            nextStrokes.Add(new PlannerStroke { Style = s.Style, ColorHex = s.ColorHex, Thickness = s.Thickness, Points = curRun });
                    }
                }
            }
            if (changed)
            {
                facade.Planner.ReplaceStrokes(nextStrokes);
                erasedAnyInDrag = true;
            }
        }
    }

    private void DrawStrokesAndFreeTexts(SpriteBatch sb, Texture2D px, PlannerBoard board, Dictionary<string, PlannerNode> nodeMap, Rectangle canvas, Point mouse)
    {
        PollInlineImeInDraw();

        // 1. Saved strokes + active live stroke
        if (board.Strokes is not null)
        {
            foreach (PlannerStroke s in board.Strokes)
                DrawStroke(sb, px, s.Points, s.Style, VanillaWikiTheme.ParseHexColor(s.ColorHex, VanillaWikiTheme.AccentGold), s.Thickness, canvas);
        }
        if (activeStrokePoints is not null && activeStrokePoints.Count >= 2)
            DrawStroke(sb, px, activeStrokePoints, penStyle, VanillaWikiTheme.ParseHexColor(penColorHex, VanillaWikiTheme.AccentGold), penThickness, canvas);

        // 2. Pure borderless free text annotations (with direct in-place caret when editing!)
        if (board.Texts is not null)
        {
            int saved=board.Texts.Count;
            int count=saved+(draftText!=null && board.Id==inlineBoardId?1:0);
            for(int index=0;index<count;index++)
            {
                var item=index<saved?board.Texts[index]:draftText!;
                bool editingThis = inlineEditFreeTextId == item.Id;
                if(!editingThis && viewZoom < LodZoomThreshold * 0.8f)continue;
                Rectangle tr = GetTextScreenBounds(item, nodeMap, canvas, out string[] lines, out float fs);
                if (editingThis) inlineLastRect = tr;
                if (!tr.Intersects(canvas))
                    continue;
                bool hover = !IsInlineEditingText && toolMode == CanvasToolMode.Select && canvas.Contains(mouse) && tr.Contains(mouse) && !contextMenuOpen;
                if (hover || draggingTextId == item.Id)
                    VanillaWikiTheme.DrawVanillaBox(sb, tr, new Color(24, 34, 68) * 0.30f, VanillaWikiTheme.AccentGold * 0.55f);

                Color col = VanillaWikiTheme.ParseHexColor(item.ColorHex, VanillaWikiTheme.TextPrimary);
                float lineH = Math.Max(14f, VanillaWikiTheme.MeasureText("测A", fs).Y + 2f);
                for (int i = 0; i < lines.Length; i++)
                    VanillaWikiTheme.DrawBorderedText(sb, lines[i], new Vector2(tr.X + 4, tr.Y + 3 + i * lineH), col, fs);

                if (editingThis)
                    DrawInlineCaretInLines(sb, tr, lines, fs, lineH, 4, 3);
            }
        }

        // 3. Eraser circular preview cursor
        if (toolMode == CanvasToolMode.Eraser && eraserMode == EraserMode.CircleArea && canvas.Contains(mouse))
        {
            float sr = Math.Max(6f, eraserRadiusWorld * viewZoom);
            int segs = 24;
            Vector2 center = new(mouse.X, mouse.Y);
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * MathHelper.TwoPi / segs;
                float a1 = (i + 1) * MathHelper.TwoPi / segs;
                Vector2 p0 = center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * sr;
                Vector2 p1 = center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * sr;
                DrawConnection(sb, px, p0, p1, new Color(255, 130, 130) * 0.85f, 1.5f, arrow: false);
            }
        }
    }

    private void DrawStroke(SpriteBatch sb, Texture2D px, IReadOnlyList<PlannerStrokePoint> pts, PlannerStrokeStyle style, Color col, float thickness, Rectangle canvas)
    {
        if (pts.Count < 2) return;
        float thick = Math.Clamp(thickness * Math.Max(0.6f, viewZoom), 1.4f, 8f);
        if (style == PlannerStrokeStyle.Freehand)
        {
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 a = WorldToScreen(new Vector2(pts[i].X, pts[i].Y), canvas);
                Vector2 b = WorldToScreen(new Vector2(pts[i + 1].X, pts[i + 1].Y), canvas);
                DrawConnection(sb, px, a, b, col, thick, arrow: false);
            }
            return;
        }

        Vector2 start = WorldToScreen(new Vector2(pts[0].X, pts[0].Y), canvas);
        Vector2 end = WorldToScreen(new Vector2(pts[^1].X, pts[^1].Y), canvas);
        if (style is PlannerStrokeStyle.Line or PlannerStrokeStyle.Arrow)
        {
            DrawConnection(sb, px, start, end, col, thick, arrow: style == PlannerStrokeStyle.Arrow);
            return;
        }

        Vector2 diff = end - start;
        float len = diff.Length();
        if (len < 2f) return;
        Vector2 dir = diff / len;
        float dashLen = style == PlannerStrokeStyle.Dashed ? Math.Max(8f, 12f * viewZoom) : Math.Max(2.5f, 3.5f * viewZoom);
        float gapLen = style == PlannerStrokeStyle.Dashed ? Math.Max(5f, 7f * viewZoom) : Math.Max(5f, 7f * viewZoom);
        for (float d = 0f; d < len; d += dashLen + gapLen)
        {
            float dEnd = Math.Min(len, d + dashLen);
            DrawConnection(sb, px, start + dir * d, start + dir * dEnd, col, thick, arrow: false);
        }
    }

    private Rectangle DisclosureRect(PlannerNode node,Rectangle card)
    {
        if(viewZoom<0.16f || missingOnly || !(folds.IsFolded(node.Id) || smart && folds.IsReady(node.Id)))return Rectangle.Empty;
        bool full=card.Width>=154 && card.Height>=51;
        int h=full?22:Math.Clamp(card.Height/2,10,17);
        int w=full?(WikiUi.Chinese?48:60):h;
        return new Rectangle(card.Right-w-(full?5:1),card.Bottom-h-(full?5:1),w,h);
    }

    private void DrawDisclosure(SpriteBatch sb,PlannerNode node,Rectangle button,Point mouse)
    {
        bool closed=folds.IsFolded(node.Id),hover=button.Contains(mouse) && !contextMenuOpen;
        VanillaWikiTheme.DrawVanillaBox(sb,button,hover?VanillaWikiTheme.ButtonHover:VanillaWikiTheme.HeaderBg,
            hover?VanillaWikiTheme.AccentGold:VanillaWikiTheme.LinkColor);
        var ink=hover?VanillaWikiTheme.AccentGold:VanillaWikiTheme.LinkColor;
        if(button.Width>button.Height)
        {
            if(WikiUi.Chinese)button.Y+=3;
            VanillaWikiTheme.DrawCenteredButtonText(sb,closed?WikiUi.T("展开","Expand"):WikiUi.T("收起","Fold"),button,ink,0.68f);
        }
        else
        {
            var px=TextureAssets.MagicPixel.Value;
            var p=button.Center;
            sb.Draw(px,new Rectangle(p.X-3,p.Y-1,7,2),ink);
            if(closed)sb.Draw(px,new Rectangle(p.X-1,p.Y-3,2,7),ink);
        }
    }

    private bool TreeExpanded(string id)=>folds.HasInputs(id) && !folds.IsFolded(id)
        && !(missingOnly && folds.IsReady(id)) && !(firstLevelOnly && firstLevel.IsDirect(id));

    private void ToggleSelectedRecipeTree(string nodeId)
    {
        if(facade?.Planner is not PlannerService ps)return;
        GetCachedBoard(out var nodes);
        if(!nodes.TryGetValue(nodeId,out var node))return;
        bool expand=!TreeExpanded(nodeId);
        if(expand && firstLevelOnly && firstLevel.IsDirect(nodeId))
        {
            SetRecipeMode(RecipeView.All);
            // This subtree was hidden by the depth filter alone. Do not
            // accidentally toggle its saved recipe fold in the opposite direction.
            if(TreeExpanded(nodeId))return;
        }
        if(expand && missingOnly)ToggleMissing();
        string msg;
        if(expand && !folds.HasInputs(nodeId) && ps.HasRecipe(node))
        {
            Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().ExpandRecipeNode(nodeId);
            return;
        }
        if(smart && (folds.IsReady(nodeId) && !node.RecipeCollapsed || folds.IsRevealed(nodeId) && node.RecipeCollapsed))
        {
            msg=expand?WikiUi.T("已展开材料。","Materials expanded."):WikiUi.T("已收起材料。","Materials folded.");
        }
        else
        {
            var result=ps.ToggleNodeRecipeTree(nodeId);
            msg=result.Message;
            expand=result.Expanded;
        }
        folds.Show(nodeId,expand);
        cachedBoard=null;
        GetCachedBoard(out var visible);
        PruneHiddenSelection(visible);
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(msg);
    }

    private readonly record struct DockButton(string Label,int Width,bool Active,Action Click,
        string Tip,Color? Swatch=null,bool Enabled=true);
    private readonly List<DockButton> dockItems=[];
    private void TravelHistory(bool redo)
    {
        if(facade==null || !(redo?facade.Planner.Redo():facade.Planner.Undo()))return;
        SoundEngine.PlaySound(SoundID.MenuTick);
        onStatusMessage(redo?WikiUi.T("已重做画板操作 (Ctrl+Y)。","Redone (Ctrl+Y)."):
            WikiUi.T("已撤销上一步画板操作 (Ctrl+Z)。","Undone (Ctrl+Z)."));
    }

    private Rectangle DrawDockRow(SpriteBatch sb,Rectangle canvas,Point mouse,int start,int end,int bottom)
    {
        if(end<=start)return Rectangle.Empty;
        const int padding=5,gap=3,height=24;
        int required=0;
        for(int i=start;i<end;i++)required+=dockItems[i].Width;
        int extra=2*padding+(end-start-1)*gap;
        int width=Math.Min(canvas.Width-20,required+extra);
        if(width<=extra)return Rectangle.Empty;
        var row=new Rectangle(canvas.X+10,bottom-height-2*padding,width,height+2*padding);
        VanillaWikiTheme.DrawShadow(sb,row,spread:3,alpha:.28f);
        VanillaWikiTheme.DrawVanillaBox(sb,row,VanillaWikiTheme.HeaderBg*.96f,
            VanillaWikiTheme.WindowBorder,VanillaWikiTheme.WindowInnerBorder);
        int x=row.X+padding,used=0;
        // Distribute rounding error over the row. No trailing tools disappear
        // with a long translation or an extra multiplayer action.
        for(int i=start;i<end;i++)
        {
            var item=dockItems[i];
            used+=item.Width;
            int right=row.X+padding+used*(width-extra)/required+(i-start)*gap;
            var r=new Rectangle(x,row.Y+padding,right-x,height);
            x=right+gap;
            bool hot=item.Enabled && r.Contains(mouse);
            Color border=item.Active?VanillaWikiTheme.AccentGold:VanillaWikiTheme.WindowBorder;
            if(item.Swatch is {} color)
            {
                var chip=r;
                chip.Inflate(-1,-2);
                VanillaWikiTheme.DrawVanillaBox(sb,chip,color,border);
            }
            else
            {
                Color fill=item.Active?VanillaWikiTheme.CardSelected:hot?VanillaWikiTheme.ButtonHover:VanillaWikiTheme.ButtonBg;
                VanillaWikiTheme.DrawVanillaBox(sb,r,fill,border);
                Color text=!item.Enabled?new Color(142,157,188):item.Active||hot?VanillaWikiTheme.AccentGold:VanillaWikiTheme.TextPrimary;
                VanillaWikiTheme.DrawCenteredButtonText(sb,item.Label,r,text,.68f);
            }
            toolDockZones.Add((r,item.Enabled?item.Click:static ()=>{},item.Tip));
        }
        return row;
    }

    private void DrawFloatingToolDock(SpriteBatch sb, Rectangle canvas, Point mouse)
    {
        toolDockZones.Clear();
        dockItems.Clear();
        void AddToolBtn(string label,int w,bool active,Action onClick,string tip,bool enabled=true)
        {
            int ideal=(int)Math.Ceiling(VanillaWikiTheme.MeasureText(label,.68f).X)+15;
            dockItems.Add(new(label,Math.Max(ideal,w),active,onClick,tip,Enabled:enabled));
        }

        AddToolBtn(WikiUi.T("V 选择", "V Select"), 52, toolMode == CanvasToolMode.Select, () => { toolMode = CanvasToolMode.Select; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("选择 / 拖拽画布与节点 (快捷键 V)", "Select / pan canvas & nodes (V)"));
        AddToolBtn(WikiUi.T("P 画笔", "P Pen"), 52, toolMode == CanvasToolMode.Pen, () => { toolMode = CanvasToolMode.Pen; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("自由绘画 / 虚线 / 箭头 (快捷键 P)", "Freehand / dashed / arrow pen (P)"));
        AddToolBtn(WikiUi.T("E 橡皮", "E Eraser"), 52, toolMode == CanvasToolMode.Eraser, () => { toolMode = CanvasToolMode.Eraser; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("擦除笔迹：支持整线与圆形区域 (快捷键 E)", "Erase strokes: whole or circular area (E)"));
        AddToolBtn(WikiUi.T("T 文字", "T Text"), 52, toolMode == CanvasToolMode.Text, () => { toolMode = CanvasToolMode.Text; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("点击画板写字，Ctrl+Enter 完成，右键退出", "Click to type. Ctrl+Enter to save, right-click to leave the tool."));
        AddToolBtn(WikiUi.T("F 可做", "F Ready"), 58, highlightFrontier, () =>
        {
            highlightFrontier = !highlightFrontier;
            SoundEngine.PlaySound(SoundID.MenuTick);
            onStatusMessage(highlightFrontier
                ? WikiUi.T("金框标出现在可以做的物品。", "Gold borders highlight available actions.")
                : WikiUi.T("已关闭前沿高亮。", "Frontier highlight OFF."));
        }, WikiUi.T("标出材料齐备或前置已完成的物品（F）", "Highlight available actions (F)"));
        bool treeExpanded = selectedNodeId != null && TreeExpanded(selectedNodeId);
        AddToolBtn(treeExpanded ? WikiUi.T("▾ 收起", "▾ Fold") : WikiUi.T("▸ 展开", "▸ Expand"), 66, treeExpanded, () =>
        {
            if (selectedNodeId == null)
            {
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(WikiUi.T("请先单击选中画板上的物品节点，再点击开关展开/收起合成树。", "Select an item node first to toggle its crafting tree."));
                return;
            }
            ToggleSelectedRecipeTree(selectedNodeId);
        }, WikiUi.T("一键开关选中节点的真实合成树（原地展开/收起，无需召唤 AI）", "Toggle crafting tree for selected node in place (expand/collapse)"));
        if (WikiMultiplayerSync.CanOfferShare)
        {
            AddToolBtn(WikiUi.T("⇄同步", "⇄Sync"), 58, false, () =>
            {
                if (facade is null) return;
                string result = WikiMultiplayerSync.BroadcastBoard(PlannerService.VisibleBoard(facade.Planner.CurrentBoard));
                SoundEngine.PlaySound(SoundID.MenuTick);
                onStatusMessage(result);
            }, WikiUi.T("联机专属：将当前规划板分享给同队队友（需加入同色队伍，单人不显示）", "Multiplayer only: share current board with teammates on the same team"));
        }
        AddToolBtn(WikiUi.T("撤销","Undo"),52,false,()=>TravelHistory(false),
            WikiUi.T("撤销上一步 (Ctrl+Z)","Undo last change (Ctrl+Z)"),facade?.Planner.CanUndo==true);
        AddToolBtn(WikiUi.T("重做","Redo"),52,false,()=>TravelHistory(true),
            WikiUi.T("重做 (Ctrl+Y)","Redo (Ctrl+Y)"),facade?.Planner.CanRedo==true);
        int mainCount=dockItems.Count;

        if (toolMode == CanvasToolMode.Pen)
        {
            AddToolBtn(WikiUi.T("自由", "Free"), 36, penStyle == PlannerStrokeStyle.Freehand, () => { penStyle = PlannerStrokeStyle.Freehand; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("自由手绘", "Freehand"));
            AddToolBtn(WikiUi.T("直线", "Line"), 36, penStyle == PlannerStrokeStyle.Line, () => { penStyle = PlannerStrokeStyle.Line; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("直线预设", "Line"));
            AddToolBtn(WikiUi.T("箭头", "Arrow"), 36, penStyle == PlannerStrokeStyle.Arrow, () => { penStyle = PlannerStrokeStyle.Arrow; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("箭头预设", "Arrow"));
            AddToolBtn(WikiUi.T("虚线", "Dash"), 36, penStyle == PlannerStrokeStyle.Dashed, () => { penStyle = PlannerStrokeStyle.Dashed; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("虚线预设", "Dashed"));
            AddToolBtn(WikiUi.T("点线", "Dot"), 36, penStyle == PlannerStrokeStyle.Dotted, () => { penStyle = PlannerStrokeStyle.Dotted; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("点线预设", "Dotted"));
            foreach (var (hex, col) in PenPalette)
            {
                bool selected=string.Equals(penColorHex,hex,StringComparison.OrdinalIgnoreCase);
                dockItems.Add(new("",22,selected,()=>{penColorHex=hex;SoundEngine.PlaySound(SoundID.MenuTick);},
                    WikiUi.T("切换画笔颜色","Pen color"),col));
            }
            AddToolBtn(penThickness <= 2f ? WikiUi.T("细","Thin") : penThickness <= 3.2f ? WikiUi.T("中","Mid") : WikiUi.T("粗","Bold"), 26, false, () =>
            {
                penThickness = penThickness <= 2f ? 2.8f : (penThickness <= 3.2f ? 4.4f : 1.6f);
                SoundEngine.PlaySound(SoundID.MenuTick);
            }, WikiUi.T("切换画笔粗细（细 / 中 / 粗）","Pen width"));
        }
        else if (toolMode == CanvasToolMode.Eraser)
        {
            AddToolBtn(WikiUi.T("整线擦","Stroke"), 54, eraserMode == EraserMode.WholeStroke, () => { eraserMode = EraserMode.WholeStroke; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("点击或划过即整条删除笔迹","Erase entire strokes"));
            AddToolBtn(WikiUi.T("圆形擦","Circle"), 54, eraserMode == EraserMode.CircleArea, () => { eraserMode = EraserMode.CircleArea; SoundEngine.PlaySound(SoundID.MenuTick); }, WikiUi.T("按圆形范围精确擦断/清除笔迹","Erase inside the circle"));
            if (eraserMode == EraserMode.CircleArea)
            {
                AddToolBtn(eraserRadiusWorld <= 18f ? WikiUi.T("小","S") : eraserRadiusWorld <= 30f ? WikiUi.T("中","Mid") : WikiUi.T("大","L"), 28, false, () =>
                {
                    eraserRadiusWorld = eraserRadiusWorld <= 18f ? 26f : (eraserRadiusWorld <= 30f ? 44f : 14f);
                    SoundEngine.PlaySound(SoundID.MenuTick);
                }, WikiUi.T("切换圆形橡皮半径（小 / 中 / 大）","Eraser radius"));
            }
        }

        toolDockRect=DrawDockRow(sb,canvas,mouse,0,mainCount,canvas.Bottom-10);
        styleDockRect=DrawDockRow(sb,canvas,mouse,mainCount,dockItems.Count,toolDockRect.Top-3);
        if (OverToolDock(mouse))
        {
            for (int i = toolDockZones.Count - 1; i >= 0; i--)
            {
                if (toolDockZones[i].Rect.Contains(mouse) && !string.IsNullOrEmpty(toolDockZones[i].Tip))
                {
                    WikiHover.Offer(this, null, toolDockZones[i].Tip);
                    break;
                }
            }
        }
    }
}
