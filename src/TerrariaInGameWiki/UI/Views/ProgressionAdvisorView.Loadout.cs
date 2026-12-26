using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.Audio;
using Terraria.ID;

namespace TerrariaInGameWiki.UI;

internal sealed partial class ProgressionAdvisorView
{
    private int pick;
    private bool manualClass,infer,compare,inspectStock,forceStock;
    private bool easy=true;
    private bool awaitingStock;

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if(facade==null || Main.gameMenu || selectedStage!=progress?.CurrentStage || Parent==null)return;
        if(!awaitingStock)
        {
            if(!singles && Environment.TickCount64>=nextStockCheck)
            {
                // GuideStock reuses the gameplay cache and only launches a background scan if due.
                nextStockCheck=Environment.TickCount64+1500;
                var next=facade.GuideStock(false);
                awaitingStock=facade.GuideScanPending;
                if(StockChanged(lastStock,next)||!GetEquipped(Main.LocalPlayer).SetEquals(lastEquipped))
                    RebuildStageContent(false);
            }
            return;
        }
        // A combined scan can span several frames. Another view may already have consumed it.
        if(facade.GuideScanReady || !facade.GuideScanPending)
        {
            awaitingStock=false;
            RebuildStageContent(false);
        }
    }

    private void ChangeClass(PlayerClassRole role)
    {
        if(manualClass && extraRole==null && selectedClass==role)return;
        extraRole=null;sourceIndex=0;ResetOutfit();
        selectedClass=role;manualClass=true;pick=0;
        RebuildStageContent(false);
        SoundEngine.PlaySound(SoundID.MenuTick);
    }

    private static bool StockChanged(WorkstationStorage? old,WorkstationStorage next)
    {
        if(ReferenceEquals(old,next))return false;
        if(old==null || !old.SameOrigins(next) || old.Scope!=next.Scope || old.Items.Count!=next.Items.Count ||
           old.PersonalAtCapture?.Count!=next.PersonalAtCapture?.Count || old.Stations.Count!=next.Stations.Count)return true;
        return next.PersonalAtCapture?.Any(k=>old.PersonalAtCapture?.GetValueOrDefault(k.Key)!=k.Value)==true ||
               next.Items.Any(k=>old.Items.GetValueOrDefault(k.Key)?.Count!=k.Value.Count) ||
               !old.Stations.Select(s=>s.Type).SequenceEqual(next.Stations.Select(s=>s.Type));
    }
    private WorkstationStorage? lastStock;
    private HashSet<int> lastEquipped=[];
    private static HashSet<int> GetEquipped(Player player)=>
        Enumerable.Range(0,10).Where(i=>i<3 || player.IsItemSlotUnlockedAndUsable(i))
            .Select(i=>player.armor[i]).Append(player.HeldItem).Where(i=>!i.IsAir).Select(i=>i.type).ToHashSet();

    private void AddLoadout(StageRecommendation rec,Func<StageGoalItem,StageGoalRow> render)
    {
        var f=facade!;
        var snapshot=progress!;
        var player=Main.LocalPlayer;
        var stage=AiPromptCatalog.StageFor(snapshot);
        var guard=f.ChatService.StageGuard(stage,AdventureChat.Settings.StoryPlayMode && stage!=AdventureStage.PostMoonLord);
        var area=f.GuideStock(forceStock);forceStock=false;
        awaitingStock=f.GuideScanPending;
        bool canInfer=ModContent.GetInstance<WikiClientConfig>().ShowModContent;
        if(!canInfer)infer=false;
        var equipped=GetEquipped(player);
        lastEquipped=equipped;lastStock=area;nextStockCheck=Environment.TickCount64+1500;
        if(PresentOutfit(rec,area,guard,equipped,canInfer))return;
        // The single-item comparison also supports mods without a built-in preset.
        canInfer=canInfer && ModContent.GetContent<ModItem>().Any(m=>
            m.Mod.Name!="ModLoader" && (Fits(m.Item,OutfitSlot.Main) || m.Item.accessory ||
                m.Item.headSlot>=0 || m.Item.bodySlot>=0 || m.Item.legSlot>=0));
        if(!canInfer)infer=false;
        PresentLoadout(rec,render,area,guard,equipped,canInfer);
    }

    private void PresentLoadout(StageRecommendation rec,Func<StageGoalItem,StageGoalRow> render,
        WorkstationStorage area,AgentSpoilers guard,IReadOnlySet<int> equipped,bool canInfer)
    {
        var f=facade!;
        var snapshot=progress!;
        IEnumerable<WikiEntry> Table(PlayerClassRole role)=>rec.ClassTables[role].OfType<TableBlock>()
            .SelectMany(t=>t.Rows).SelectMany(r=>r.Skip(1)).SelectMany(c=>c).OfType<LinkInline>()
            .Select(l=>f.Repository.ResolveLink(l.Target)).OfType<WikiEntry>();
        var pool=infer?f.Repository.GetAllSummaries().Where(e=>e.SourceMod!="Terraria" && e.RuntimeData?.Item!=null)
            :Table(selectedClass);
        var picks=LoadoutAdvisor.Suggest(pool,infer,selectedClass,snapshot,equipped,area,easy)
            .Where(c=>!guard.Blocks(c.Entry)).ToArray();
        if(pick>=picks.Length)pick=0;

        void Text(string text,string color="#AAC5EF")=>contentList.Add(new InlineFlowElement(
            [new TextInline(text,HexColor:color)],onNavigateToWiki,.76f));
        void Refresh(bool reset=true)
        {
            if(reset)pick=0;
            RebuildStageContent(false);
        }
        var row=AdventureLayout.Row(30);
        int columns=canInfer?6:5;
        void Button(int column,string label,bool active,Action action)
        {
            var btn=new AdventureButton(label,action){Selected=active};
            btn.Left.Set(0,(float)column/columns);btn.Width.Set(-4,1f/columns);btn.Height.Set(27,0);row.Append(btn);
        }

        Button(0,WikiUi.T("原版推荐","Vanilla picks"),!infer,()=>{infer=false;Refresh();});
        if(canInfer)Button(1,WikiUi.T("模组推断","Mod estimates"),infer,()=>{infer=true;Refresh();});
        Button(columns-4,easy?WikiUi.T("省事优先","Easy first"):WikiUi.T("默认顺序","Default order"),easy,()=>{easy=!easy;Refresh();});
        Button(columns-3,compare?WikiUi.T("只看一件","Single"):WikiUi.T("比较两件","Compare"),compare,()=>{compare=!compare;Refresh(false);});
        Button(columns-2,WikiUi.T("换一批","More"),false,()=>{pick=picks.Length==0?0:(pick+(compare && picks.Length>2?2:1))%picks.Length;Refresh(false);});
        Button(columns-1,inspectStock?WikiUi.T("收起库存","Hide stock"):WikiUi.T("查看库存","View stock"),inspectStock,()=>{inspectStock=!inspectStock;forceStock=inspectStock;Refresh(false);});
        contentList.Add(row);
        if(awaitingStock)Text(WikiUi.T("正在汇总工作区库存，扫描完成后会自动更新。","Scanning workshop inventory. Results will refresh automatically."));
        if(inspectStock)
        {
            string scope=area.Scope==ChestCoverage.Complete?"":WikiUi.T(" · 部分库存未知"," · Stock incomplete");
            Text($"工作区库存 · {area.ChestCount} 处 · {area.Items.Count} 种{scope}","#94E7C1");
            Text(area.RangeLabel(Terraria.ModLoader.ModContent.GetInstance<WikiClientConfig>().CombineWorldWorkstations,Main.netMode==Terraria.ID.NetmodeID.MultiplayerClient));
            if(area.Table is {} table)Text(!table.Synced?WikiUi.T("转化桌未同步","Table not synced"):
                WikiUi.T($"转化桌 · 已学 {table.Prices.Count} 种 · {table.Balance} 能量 · 兑换前不计入库存",
                    $"Table · {table.Prices.Count} learned · {table.Balance} energy · Only stored items count."));
            foreach(var (source,counts) in area.ModStock)
            {
                string name=source=="MagicStorage"?WikiUi.T("魔法存储","Magic Storage"):f.SearchIndex.Source(source)?.Name??source;
                var items=counts.OrderByDescending(x=>x.Value).Where(x=>!guard.Blocks(f.Repository.ResolveLink(new(ItemId:x.Key))) &&
                    !guard.Mentions(area.Items[x.Key].Name)).Take(4).Select(x=>$"{area.Items[x.Key].Name} ×{x.Value}");
                Text($"{name}   ·   "+(items.Any()?string.Join("   ",items):WikiUi.T("未检测到可展示的物品","No items detected")),"#FFE09A");
            }
            if(area.ChestCount==0 && !awaitingStock)Text(WikiUi.T("靠近储存核心或打开可访问的网络，再点击左侧刷新。","Stand by a storage heart or open an accessible network and refresh."));
        }
        string heading=infer?WikiUi.T("模组候选 · 仅按持有、已击败首领掉落或材料推断，强度请自行比较","Mod suggestions use your inventory, defeated bosses and materials. Compare stats before choosing."):WikiUi.T("这身先换哪件？  ·  原版职业装备表","What to upgrade · Vanilla class setups");
        if(picks.Length>0)heading+=$"    {pick+1} / {picks.Length}";
        Text(heading,"#FFE28D");
        if(picks.Length==0)
            Text(infer?WikiUi.T("暂未找到有库存或掉落依据的装备，可以试试混合职业。","No accessible upgrades found. Try Mixed."):WikiUi.T("当前没有可展示的装备，请切换职业或查看下方装备表。","No gear to display. Try a different class or see the list below."));
        for(int n=0;n<Math.Min(compare?2:1,picks.Length);n++)
        {
            var choice=picks[(pick+n)%picks.Length];
            var item=choice.Entry.RuntimeData!.Item!;
            var source=area.SourcesFor(item.ItemId);
            int magic=source.GetValueOrDefault("MagicStorage");
            string status=choice.Equipped?WikiUi.T("已装备或手持","Equipped"):choice.Personal>0?WikiUi.Format("个人持有 ×{0}","Carried ×{0}",choice.Personal):
                choice.Stored>0?WikiUi.Format("附近库存 ×{0}","Nearby ×{0}",choice.Stored)+(magic>0?WikiUi.Format("（含魔法存储 ×{0}）"," (Magic Storage ×{0})",magic):""):
                choice.IngredientsReady?WikiUi.T("材料已够","Materials ready"):choice.DropNpc.HasValue?WikiUi.T("已击败掉落来源","Boss defeated"):
                choice.Missing.HasValue && !choice.Partial?WikiUi.Format("单步配方还缺 {0} 件材料","Need {0} more ingredients",choice.Missing.Value):
                choice.Partial?WikiUi.T("库存尚未核实","Stock unknown"):WikiUi.T("查看来源","Sources");
            if(area.Table?.Hint(item.ItemId) is {Length:>0} quote)status+=" · "+quote;
            string basis=choice.Entry.SourceMod=="Terraria"?StageName(rec.Stage)+" · "+GetRoleName(selectedClass):
                f.SearchIndex.Source(choice.Entry.SourceMod)?.Name??choice.Entry.SourceMod;
            if(choice.Personal==0 && choice.Stored==0 && !choice.Equipped)
            {
                if(choice.DropNpc is int npc && !choice.IngredientsReady)
                {
                    var enemy=f.Repository.ResolveLink(new(NpcId:npc));
                    if(enemy!=null && !guard.Blocks(enemy))basis+=" · "+enemy.Title+WikiUi.T("（需核对掉落条件）","(Check drop conditions)");
                }
                else if(choice.Recipe is {} recipe)
                {
                    var stations=recipe.Stations.Select(f.TileDisplayName).Where(s=>!guard.Mentions(s));
                    if(stations.Any())basis+=" · "+string.Join("、",stations)+(choice.StationFound?"":WikiUi.T("（附近未检出）","(Not detected nearby)"));
                    if(recipe.Conditions.Count>0)basis+=WikiUi.T(" · 另有制作条件"," · Extra conditions");
                }
            }
            var goal=new StageGoalItem(choice.Entry.Title,status+"  ·  "+basis,
                new(EntryId:choice.Entry.Id,ItemId:item.ItemId),choice.Entry.PrimaryIcon);
            if(choice.Recipe is not {} route)
            {
                contentList.Add(render(goal));
                continue;
            }
            contentList.Add(new StageGoalRow(goal,()=>onNavigateToWiki(goal.TargetLink!),()=>{
                bool added=f.TrackRecommendation(route.ResultId,route);
                onStatusMessage(added?WikiUi.T("已追踪 ","Tracking ")+goal.Title:
                    WikiUi.Format("已在追踪「{0}」，可前往待办查看。","Already tracking {0}. See Todo for progress.",goal.Title));
            },()=>{
                Terraria.ModLoader.ModContent.GetInstance<WikiUISystem>().ChooseRecipe(route,false);
            },true));
        }
    }
}
