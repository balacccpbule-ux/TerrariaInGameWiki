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
        string label=extraRole==null?GetRoleName(selectedClass):extra.First(x=>x.Role==role).Label;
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
            var tabs=AdventureLayout.Row(32);
            int tab=0;
            foreach(var x in sources)
            {
                var btn=new OutfitSourceTab(x.Id,x.Title,source==x.Id && sourceIndex==0,()=>{
                    if(source==x.Id && sourceIndex==0)return;
                    if(source!=x.Id)extraRole=null;
                    chosenSource=x.Id;manualClass=true;sourceIndex=0;RedrawOutfit(true);
                });
                btn.Left.Set(0,tab++/(float)sources.Length);
                btn.Width.Set(-3,1f/sources.Length);btn.Height.Set(31,0);tabs.Append(btn);
            }
            contentList.Add(tabs);
        }
        var roles=Enum.GetValues<PlayerClassRole>().Select(r=>(GetRoleName(r),extraRole==null && selectedClass==r,
            (Action)(()=>ChangeClass(r)))).ToList();
        if(!singles)
            foreach(var x in extra)
                roles.Add((x.Label,role==x.Role,()=>{
                    chosenSource=source;manualClass=true;extraRole=x.Role;sourceIndex=0;RedrawOutfit(true);
                }));
        roles.Add((singles?"返回整套":"单件比较",singles,()=>{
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
        string[] guides=["轻度提示","常规推荐","完整攻略"],styles=["均衡","省事优先","进阶目标"];
        var controls=new List<(string,bool,Action)>();
        if(options.Count>1)controls.Add(((sourceIndex==0?"本地方案":preset.Name)+" ›",false,()=>{sourceIndex=(sourceIndex+1)%options.Count;RedrawOutfit(true);}));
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
                OutfitSlot.Head or OutfitSlot.Body or OutfitSlot.Legs=>"先看看能否凑齐防具套装。",
                OutfitSlot.Accessory=>"先检查机动和防护饰品。",OutfitSlot.Main or OutfitSlot.Backup=>"试试补足主手或备用武器。",
                _=>outfit.Skipped>0?"当前没有更多可显示的部位。":"已备齐，可以按自己的节奏探索。"};
            Note($"{label}  ·  {hint} 切到常规推荐查看目标。");
            contentList.Add(Bar([("刷新库存",false,RefreshStock),(ready?"询问 AI":"配置 AI",false,Ask)]));
        }
        else
        {
            var part=outfit.Parts[slotIndex];
            void Next(){
                alternatives[part.Group]=(alternatives.GetValueOrDefault(part.Group)+1)%part.Alternatives;
                RedrawOutfit();
            }
            void Plan(){
                if(awaitingStock){onStatusMessage("库存正在更新，请稍候再加入规划板。");return;}
                int count=outfit.AddMissing(f.Planner);
                if(count>0)onSwitchToPlanner();
                onStatusMessage(count>0?$"已添加 {count} 个配装目标。":"没有新目标，已持有或已在画板上。");
            }
            void Track(){
                if(part.Choice.Recipe is {} recipe)f.TrackRecipe(recipe);
                else f.Todos.AddItemTask(part.Id,pinToHud:true);
                onStatusMessage("已追踪 "+part.Choice.Entry.Title);
            }
            contentList.Add(new OutfitPanel(outfit,label,slotIndex,detail,awaitingStock,stock.Scope!=ChestCoverage.Complete,
                i=>{slotIndex=i;RedrawOutfit();},i=>onNavigateToWiki(outfit.Parts[i].Target)));
            var actions=new List<(string,bool,Action)>{("查百科",false,()=>onNavigateToWiki(part.Target))};
            if(part.Alternatives>1)actions.Add((part.Slot is OutfitSlot.Head or OutfitSlot.Body or OutfitSlot.Legs?"换整套防具":"换替代品",false,Next));
            actions.Add(("追踪此件",false,Track));
            actions.Add(("缺件入板",true,Plan));
            actions.Add(("刷新库存",false,RefreshStock));
            if(ready)actions.Add(("询问 AI",false,Ask));
            contentList.Add(Bar(actions.ToArray()));
            if((detail==OutfitMode.Full || preset.Mod!="Terraria") && preset.Advice.Length>0 && !guard.Mentions(preset.Advice))
                Note(preset.Advice);
            if(detail==OutfitMode.Full)
            {
                if(outfit.Priority is {} first)Note($"建议先看「{first.Choice.Entry.Title}」 · {first.State}。材料按单件核算，共用材料可能需要补充。");
                if(part.Choice.Recipe is {} recipe)
                {
                    string stations=string.Join("、",recipe.Stations.Select(f.TileDisplayName).Where(n=>!guard.Mentions(n)));
                    Note((stations.Length>0?"制作站 · "+stations+(part.Choice.StationFound?"":"（附近未检出）"):"可徒手合成")+
                        (recipe.Conditions.Count>0?" · 另有条件，请查看配方。":""));
                }
                else if(part.Choice.DropNpc is int npc && f.Repository.ResolveLink(new(NpcId:npc)) is {} enemy&&!guard.Blocks(enemy))
                    Note("可查掉落 · "+enemy.Title+"（还需核对掉落条件）");
            }
        }
        if(!AiPlannerService.IsConfigured(AdventureChat.Settings))contentList.Add(new AiSetupHint(()=>AskOutfit?.Invoke("")));
        else if(!ready)contentList.Add(Bar([("AI 已关闭 · 前往配置",false,Ask)]));
        if(invalidFiles>0)Note($"有 {invalidFiles} 份自定义配装无法读取，已跳过。");
        return true;
    }
}
