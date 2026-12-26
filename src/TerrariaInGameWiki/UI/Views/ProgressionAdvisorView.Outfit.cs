using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class ProgressionAdvisorView
{
    internal Action<string>? AskOutfit;
    private List<OutfitPreset> imported=[];
    private readonly Dictionary<int,int> alternatives=[];
    private int sourceIndex,slotIndex,invalidFiles;
    private string? extraRole,chosenSource;
    private bool singles;
    private long nextStockCheck;
    private OutfitMode detail=OutfitMode.Overview;
    private OutfitStyle style;
    private string? lastPresetKey;
    private void ReadOutfits()
    {
        invalidFiles=0;
        imported=OutfitPreset.ReadFolder(Path.Combine(Main.SavePath,"TerrariaInGameWiki","Loadouts"),_=>invalidFiles++);
    }
    private void ResetOutfit(){alternatives.Clear();slotIndex=0;}
    private void RedrawOutfit(bool reset=false)
    {
        if(reset)ResetOutfit();
        RebuildStageContent(false);
    }
    private static bool Fits(Item item,OutfitSlot slot)=>slot switch {
        OutfitSlot.Head=>item.headSlot>=0,OutfitSlot.Body=>item.bodySlot>=0,OutfitSlot.Legs=>item.legSlot>=0,
        OutfitSlot.Accessory=>item.accessory,
        OutfitSlot.Backup when item.ModItem?.Mod.Name==OutfitCatalog.ThoriumId && item.DamageType.Name=="HealerTool"=>true,
        _=>item.damage>0 && !item.accessory && item.ammo==0 && item.pick==0 && item.axe==0 && item.hammer==0
    };
    private bool PresentOutfit(StageRecommendation rec,WorkstationStorage stock,AgentSpoilers guard,
        IReadOnlySet<int> equipped,bool allowMods)
    {
        var f=facade!;
        var world=progress!;
        var sources=OutfitCatalog.LoadedSources(allowMods,ModLoader.HasMod);
        string source=sources.Any(x=>x.Id==chosenSource)?chosenSource!:sources[0].Id;
        var extra=OutfitCatalog.ExtraRoles.Where(x=>x.Mod==source).ToArray();
        if(singles || !extra.Any(x=>x.Role==extraRole))extraRole=null;
        string role=extraRole??selectedClass.ToString();
        string label=extraRole==null?GetRoleName(selectedClass):WikiUi.Chinese?extra.First(x=>x.Role==role).Label:role=="HeavyMelee"?"Heavy Melee":role;
        bool Downed(string key)
        {
            if(source=="Terraria" || !ModLoader.TryGetMod(source,out var mod))return false;
            try
            {
                return source switch {
                    OutfitCatalog.Cal=>mod.Call("Downed",key) is true,
                    OutfitCatalog.ThoriumId=>mod.Call("GetDownedBoss",key) is true,
                    OutfitCatalog.Souls when key is "TrojanSquirrel" or "Lifelight" or "CursedCoffin" or "BanishedBaron"
                        =>mod.Call("DownedChamp",key) is true,
                    OutfitCatalog.Souls=>mod.Call(key) is true,
                    _=>false
                };
            }
            catch(Exception){return false;} // Older APIs may not expose this milestone.
        }
        UIElement Bar((string Title,bool Chosen,Action Click)[] buttons)
        {
            var row=AdventureLayout.Row(30);
            int i=0;
            foreach(var b in buttons)
            {
                var btn=new AdventureButton(b.Title,b.Click){Selected=b.Chosen};
                btn.Left.Set(0,i++/(float)buttons.Length);btn.Width.Set(-4,1f/buttons.Length);
                btn.Height.Set(29,0);row.Append(btn);
            }
            return row;
        }
        if(!singles && sources.Length>1)
        {
            int columns=sources.Length>5?(sources.Length+1)/2:sources.Length;
            var tabs=AdventureLayout.Row(32*((sources.Length+columns-1)/columns));
            int tab=0;
            foreach(var x in sources)
            {
                var btn=new OutfitSourceTab(x.Id,WikiUi.Chinese?x.Title:GuideText.ModName(x.Id),source==x.Id && sourceIndex==0,()=>{
                    if(source==x.Id && sourceIndex==0)return;
                    if(source!=x.Id)extraRole=null;
                    chosenSource=x.Id;manualClass=true;sourceIndex=0;RedrawOutfit(true);
                });
                btn.Left.Set(0,(tab%columns)/(float)columns);btn.Top.Set(32*(tab/columns),0);tab++;
                btn.Width.Set(-3,1f/columns);btn.Height.Set(31,0);tabs.Append(btn);
            }
            contentList.Add(tabs);
        }
        var roles=Enum.GetValues<PlayerClassRole>().Select(r=>(GetRoleName(r),extraRole==null && selectedClass==r,
            (Action)(()=>ChangeClass(r)))).ToList();
        if(!singles)
            foreach(var x in extra)
                roles.Add((WikiUi.Chinese?x.Label:x.Role=="HeavyMelee"?"Heavy Melee":x.Role,role==x.Role,()=>{
                    chosenSource=source;manualClass=true;extraRole=x.Role;sourceIndex=0;RedrawOutfit(true);
                }));
        roles.Add((singles?WikiUi.T("返回整套","Full set"):WikiUi.T("单件比较","Compare items"),singles,()=>{
            singles=!singles;
            if(singles && extraRole!=null){extraRole=null;selectedClass=PlayerClassRole.Mixed;}
            RedrawOutfit();
        }));
        contentList.Add(Bar(roles.ToArray()));
        if(singles)return false;
        var options=new List<OutfitPreset>{OutfitCatalog.ForSource(source,world,role,Downed,Main.expertMode)};
        string difficulty=Main.GameMode switch {1=>"Expert",2=>"Master",3=>"Journey",_=>"Classic"};
        options.AddRange(imported.Where(o=>o.Matches(world.CurrentStage,role,difficulty,
            name=>allowMods && ModLoader.TryGetMod(name,out var m)?m.Version:null)));
        if(sourceIndex>=options.Count)sourceIndex=0;
        var preset=options[sourceIndex];
        string key=$"{world.CurrentStage}/{source}/{sourceIndex}/{role}/{preset.Name}/{Main.ActiveWorldFileData?.UniqueId}";
        if(key!=lastPresetKey){lastPresetKey=key;ResetOutfit();}
        string[] guides=[WikiUi.T("轻度提示","Hints"),WikiUi.T("常规推荐","Standard"),WikiUi.T("完整攻略","Full guide")],styles=[WikiUi.T("均衡","Balanced"),WikiUi.T("省事优先","Easy first"),WikiUi.T("进阶目标","Upgrades")];
        var controls=new List<(string,bool,Action)>();
        if(options.Count>1)controls.Add(((sourceIndex==0?WikiUi.T("本地方案","Local picks"):preset.Name)+" ›",false,()=>{sourceIndex=(sourceIndex+1)%options.Count;RedrawOutfit(true);}));
        controls.Add((styles[(int)style]+" ›",false,()=>{style=(OutfitStyle)(((int)style+1)%3);RedrawOutfit(true);}));
        for(int i=0;i<guides.Length;i++)
        {
            int k=i;controls.Add((guides[k],(int)detail==k,()=>{detail=(OutfitMode)k;RedrawOutfit();}));
        }
        contentList.Add(Bar(controls.ToArray()));
        WikiEntry? Resolve(string key,OutfitSlot slot)
        {
            int id;
            if(key.StartsWith("Terraria/",StringComparison.Ordinal))
            {
                if(!ItemID.Search.TryGetId(key[9..],out id)||id<=0||id>=ItemID.Count)return null;
            }
            else if(allowMods && ModContent.TryFind<ModItem>(key,out var modItem))id=modItem.Type;
            else return null;
            if(!ContentSamples.ItemsByType.TryGetValue(id,out var sample)||!Fits(sample,slot))return null;
            var e=f.Repository.ResolveLink(new(ItemId:id));
            return e?.RuntimeData?.Item?.ItemId==id && !guard.Blocks(e)?e:null;
        }
        var outfit=Outfit.Build(preset,style,alternatives,Resolve,world,equipped,stock);
        bool ready=AdventureChat.Settings.AiEnabled&&AiPlannerService.IsConfigured(AdventureChat.Settings);
        void Ask()=>AskOutfit?.Invoke(outfit.Ask(rec.Heading,label,detail));
        void Note(string text)=>contentList.Add(new InlineFlowElement([new TextInline(text,HexColor:"#B4CCE9")],onNavigateToWiki,.76f));
        if(slotIndex>=outfit.Parts.Length)slotIndex=0;
        void RefreshStock(){forceStock=true;RedrawOutfit();}
        if(detail==OutfitMode.Hint || outfit.Parts.Length==0)
        {
            string hint=outfit.Priority?.Slot switch{
                OutfitSlot.Head or OutfitSlot.Body or OutfitSlot.Legs=>WikiUi.T("先看看能否凑齐防具套装。","Check for a complete armor set."),
                OutfitSlot.Accessory=>WikiUi.T("先检查机动和防护饰品。","Check mobility and defense accessories."),OutfitSlot.Main or OutfitSlot.Backup=>WikiUi.T("试试补足主手或备用武器。","Try upgrading your main or backup weapon."),
                _=>outfit.Skipped>0?WikiUi.T("当前没有更多可显示的部位。","No other slots available."):WikiUi.T("已备齐，可以按自己的节奏探索。","All set. Explore at your own pace.")};
            Note(label+"  ·  "+hint+WikiUi.T(" 切到常规推荐查看目标。"," Switch to Standard to see targets."));
            contentList.Add(Bar(ready?[(WikiUi.T("刷新库存","Refresh stock"),false,RefreshStock),(WikiUi.T("询问 AI","Ask AI"),false,Ask)]
                :[(WikiUi.T("刷新库存","Refresh stock"),false,RefreshStock)]));
        }
        else
        {
            var part=outfit.Parts[slotIndex];
            void Next(){
                alternatives[part.Group]=(alternatives.GetValueOrDefault(part.Group)+1)%part.Alternatives;
                RedrawOutfit();
            }
            void Plan(){
                if(awaitingStock){onStatusMessage(WikiUi.T("库存正在更新，请稍候再加入规划板。","Wait for inventory to refresh before adding to the board."));return;}
                int count=outfit.AddMissing(f.Planner);
                if(count>0)onSwitchToPlanner();
                onStatusMessage(count>0?WikiUi.Format("已添加 {0} 个配装目标。","Added to the board · {0}",count):WikiUi.T("没有新目标，已持有或已在画板上。","Already owned or on your board."));
            }
            void Track(){
                bool added=f.TrackRecommendation(part.Id,part.Choice.Recipe);
                onStatusMessage(added?WikiUi.T("已追踪 ","Tracking ")+part.Choice.Entry.Title:
                    WikiUi.Format("已在追踪「{0}」，可前往待办查看。","Already tracking {0}. See Todo for progress.",part.Choice.Entry.Title));
            }
            string Explain(OutfitPart pick)
            {
                var choice=pick.Choice;
                if(pick.Owned || awaitingStock)return "";
                string Name(int id)=>f.Repository.ResolveLink(new(ItemId:id)) is {} e && !guard.Blocks(e)
                    ?e.Title:WikiUi.T("未知材料","Unknown material");
                List<string> lines=[];
                if(choice.Entry.RuntimeData?.Item is {} product && stock.Describe(product.ItemId) is {Length:>0} summary)lines.Add(summary);
                if(stock.Table is {Synced:true} energy && !choice.Partial)
                {
                    var budget=new ExchangeBudget(energy);
                    var quotes=new List<string>();
                    foreach(var gap in choice.Shortages)
                    {
                        int n=budget.Reserve(gap.ItemId,gap.Stack);
                        if(n>0)quotes.Add(Name(gap.ItemId)+" ×"+n);
                    }
                    if(quotes.Count>0)lines.Add(WikiUi.T("转化桌可补 · ","Table can supply · ")+string.Join(", ",quotes)+
                        WikiUi.T($" · 共 {energy.Balance-budget.Remaining} 能量",$" · {energy.Balance-budget.Remaining} energy"));
                }
                if(!choice.Partial && choice.Shortages.Count>0)
                    lines.Add(string.Join("  ·  ",choice.Shortages.Select(i=>
                        (i.Alternatives.Count==0?Name(i.ItemId):"("+string.Join(" / ",i.Alternatives.Prepend(i.ItemId).Take(2).Select(Name))+
                            (i.Alternatives.Count>1?" …":"")+")")+" ×"+i.Stack)));
                if(choice.Recipe is {} r)
                {
                    var stations=r.Stations.Select(f.TileDisplayName).Where(s=>!guard.Mentions(s)).ToArray();
                    if(stations.Length>0)lines.Add(WikiUi.T("制作站 · ","Station · ")+string.Join(", ",stations));
                    else if(r.Stations.Count==0)lines.Add(WikiUi.T("可徒手合成","By hand"));
                    if(r.Conditions.Count>0)lines.Add(WikiUi.T("另有条件，请查看配方。","See recipe for other conditions."));
                }
                if(choice.Entry.RuntimeData?.Item is {} data)
                {
                    var sources=data.DroppedBy.Where(d=>d.Rate>0).Select(d=>f.Repository.ResolveLink(new(NpcId:d.NpcId)))
                        .Concat(data.OpenedFrom.Select(d=>f.Repository.ResolveLink(new(ItemId:d.ContainerItemId))))
                        .Concat(data.SoldBy.Select(s=>f.Repository.ResolveLink(new(NpcId:s.NpcId))))
                        .OfType<WikiEntry>().Where(e=>!guard.Blocks(e)).Select(e=>e.Title).Distinct().Take(3);
                    string names=string.Join(", ",sources);
                    if(names.Length>0)lines.Add(WikiUi.T("来源 · ","Sources · ")+names);
                    if(data.CraftedFrom.Count>1)lines.Add(WikiUi.Format("共 {0} 种配方，右键查看","{0} recipes · Right-click for options",data.CraftedFrom.Count));
                }
                return string.Join("\n",lines);
            }
            contentList.Add(new OutfitPanel(outfit,sourceIndex==0 && !WikiUi.Chinese?GuideText.ModName(source)+" · "+StageName(rec.Stage):preset.Name,label,slotIndex,detail,awaitingStock,stock.Scope!=ChestCoverage.Complete,
                outfit.Parts.Select(Explain).ToArray(),i=>{slotIndex=i;RedrawOutfit();},i=>onNavigateToWiki(outfit.Parts[i].Target)));
            var actions=new List<(string,bool,Action)>{(WikiUi.T("查百科","Wiki"),false,()=>onNavigateToWiki(part.Target))};
            if(part.Alternatives>1)actions.Add((part.Slot is OutfitSlot.Head or OutfitSlot.Body or OutfitSlot.Legs?WikiUi.T("换整套防具","Swap armor"):WikiUi.T("换替代品","Alternative"),false,Next));
            actions.Add((WikiUi.T("追踪此件","Track item"),false,Track));
            actions.Add((WikiUi.T("缺件入板","Plan missing"),true,Plan));
            actions.Add((WikiUi.T("刷新库存","Refresh stock"),false,RefreshStock));
            if(ready)actions.Add((WikiUi.T("询问 AI","Ask AI"),false,Ask));
            contentList.Add(Bar(actions.ToArray()));
            if((detail==OutfitMode.Full || preset.Mod!="Terraria") && preset.Advice.Length>0 && !guard.Mentions(preset.Advice))
                Note(sourceIndex==0?GuideText.Show(preset.Advice):preset.Advice);
            if(detail==OutfitMode.Full)
            {
                if(outfit.Priority is {} first)Note(WikiUi.Format("建议先看「{0}」 · {1}。材料按单件核算，共用材料可能需要补充。","Start with {0} · {1}. Shared materials may need to be restocked.",first.Choice.Entry.Title,GuideText.Stock(first)));
                if(part.Choice.Recipe is {} recipe)
                {
                    string stations=string.Join("、",recipe.Stations.Select(f.TileDisplayName).Where(n=>!guard.Mentions(n)));
                    Note((stations.Length>0?WikiUi.T("制作站 · ","Station · ")+stations+(part.Choice.StationFound?"":WikiUi.T("（附近未检出）","(Not detected nearby)")):WikiUi.T("可徒手合成","By hand"))+
                        (recipe.Conditions.Count>0?WikiUi.T(" · 另有条件，请查看配方。"," · See recipe for other conditions."):""));
                }
                else if(part.Choice.DropNpc is int npc && f.Repository.ResolveLink(new(NpcId:npc)) is {} enemy&&!guard.Blocks(enemy))
                    Note(WikiUi.T("可查掉落 · ","Drops · ")+enemy.Title+WikiUi.T("（还需核对掉落条件）","(Check drop conditions)"));
            }
        }
        if(invalidFiles>0)Note($"有 {invalidFiles} 份自定义配装无法读取，已跳过。");
        return true;
    }
}
