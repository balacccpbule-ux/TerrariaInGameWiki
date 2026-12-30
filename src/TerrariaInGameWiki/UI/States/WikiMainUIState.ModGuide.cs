using ReLogic.OS;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using System.Text.Json;
using static TerrariaInGameWiki.WikiUi;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiMainUIState
{
    private string? guideMod;
    private VanillaSearchInput? termName,termAliases;
    private int observedTerms;
    private bool watchedModTranslation;
    private ModTranslationPlan? confirmation;
    private ModPack? incoming;
    private bool removingPack;
    private string? editorId;
    private string? guideMessage;

    internal sealed class GuideRow : UIElement,IReflowableElement
    {
        private readonly List<AdventureButton> buttons=[];
        private readonly int preferred;
        public GuideRow(int columns,params (string text,Action click)[] choices)
        {
            preferred=columns;
            Width.Set(0,1);
            foreach(var (text,click) in choices){
                var button=new AdventureButton(text,click);
                buttons.Add(button);Append(button);
            }
            Reflow(520);
        }
        public float Reflow(float width)
        {
            int cols=Math.Max(1,Math.Min(preferred,(int)(width/105f)));
            float w=(width-6*(cols-1))/cols;
            for(int i=0;i<buttons.Count;i++){
                var b=buttons[i];b.Left.Set((i%cols)*(w+6),0);b.Top.Set((i/cols)*36,0);
                b.Width.Set(w,0);b.Height.Set(31,0);
            }
            float h=((buttons.Count+cols-1)/cols)*36;
            Height.Set(h,0);return h;
        }
    }
    private void BlurTerms(){termName?.Blur();termAliases?.Blur();}
    private void LeaveGuide()
    {
        CloseSheet();
        BlurTerms();termName=termAliases=null;
        guideMod=editorId=guideMessage=null;confirmation=null;incoming=null;removingPack=false;
    }
    private void GuideText(string text,string color="#B4D4F6",float size=.77f)
        =>detailList.Add(new InlineFlowElement([new TextInline(text,HexColor:color)],NavigateTo,size));
    private void Commands(int columns,params (string text,Action click)[] items)=>detailList.Add(new GuideRow(columns,items));
    private void GuardGuide(Action action)
    {
        try{action();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException){
            statusHint=ex is InvalidDataException?ex.Message:T("操作失败，请检查剪贴板、术语包格式或文件权限。","Check clipboard, pack format and file permissions.");
            guideMessage=statusHint;
            if(editorId==null)RebuildDetailView();
        }
    }
    private string ModeLabel()=>facade!.Terms.Mode switch{
        ModNameMode.Bilingual=>T("中英对照","Bilingual"),ModNameMode.Chinese=>T("中文优先","Chinese"),_=>T("原文优先","Original")};
    private void NextMode()=>GuardGuide(()=>{
        var t=facade!.Terms;
        t.SetMode((ModNameMode)(((int)t.Mode+1)%3));
        TermsChanged();
    });
    private void TermsChanged()
    {
        facade!.RefreshTerms();observedTerms=facade.TermRevision;
        SyncTermView();
    }
    private void SyncTermView()
    {
        if(currentEntry is {} prior && facade!.Repository.GetById(prior.Id) is {} now){
            currentEntry=prior.Sections.Count>0&&prior.Source.Origin==WikiOrigin.OnlineCache
                ?now with {Sections=prior.Sections,Summary=prior.Summary,Source=prior.Source}:now;
        }
        RefreshSearchResults();
        if(editorId==null)RebuildDetailView();
    }
    private void TickGuide()
    {
        if(facade==null||detailList==null)return;
        if(facade.Insights.Poll()!=null && currentEntry!=null && guideMod==null && sheet==Sheet.None)
            RefreshInsight();
        if(sheet!=Sheet.None){TickSheet();return;}
        RefreshDetailStock();
        if(facade.TranslatingMod){
            watchedModTranslation=true;
            var run=facade.FieldTranslator;
            statusHint=T($"翻译中  {run.Completed+run.Failed}/{run.Total}  ·  失败 {run.Failed}",$"Translating {run.Completed+run.Failed}/{run.Total} · Failed {run.Failed}");
        }
        else if(watchedModTranslation||observedTerms!=facade.TermRevision){
            watchedModTranslation=false;observedTerms=facade.TermRevision;
            if(facade.ModNotice!=null)statusHint=facade.ModNotice;
            SyncTermView();
        }
    }
    private void ShowModHome(string id)
    {
        if(facade==null||facade.SearchIndex.Source(id)==null||id!="Terraria"&&!ModContent.GetInstance<WikiClientConfig>().ShowModContent)return;
        RememberReading();navigationGeneration++;
        CancelPendingEnrich();LeaveGuide();BlurSearch();currentEntry=null;guideMod=id;LayoutWindowBar();
        if((results.Source?.Id??selectedSourceMod)!=id){
            selectedSourceMod=id;pickerQuery=pickerSource=null;
            searchInput.SetText("",false);filterMode=FilterMode.All;UpdateFilterChipHighlights();RefreshSearchResults();
        }
        statusHint=T("右键物品可收藏。修正译名与别名在词条来源下方。","Right-click an item to save it. Edit names below the entry source.");
        UpdateNavButtons();RebuildDetailView();
    }
    private void GuideFilter(string id,WikiEntry[] set,string label)
    {
        selectedSourceMod=id;pickerQuery=pickerSource=null;searchInput.Placeholder=SearchLabel;
        searchInput.SetText("",false);filterMode=FilterMode.All;UpdateFilterChipHighlights();
        var hits=set.OrderBy(x=>x.Title,StringComparer.CurrentCulture).Select(x=>new SearchHit(x.Id,x.Title,x.EnglishTitle,x.Kind,x.SourceMod,x.PrimaryIcon,1,label)).ToArray();
        results=tileGroups.Reset(new(hits,[],facade!.SearchIndex.Source(id),"",false));
        searchPage=0;RenderSearchPage();statusHint=label+"  ·  "+hits.Length;
    }
    private void ModeAndPacks(string mod)
    {
        Commands(3,(ModeLabel()+"  ↻",NextMode),(T("导入术语包","Import pack"),()=>ReadPack(mod)),
            (T("导出术语包","Export pack"),()=>WritePack(mod,false)));
        Commands(2,(T("分享译名和说明","Share translations"),()=>WritePack(mod,true)),
            (T("移除社区包","Remove pack"),()=>{removingPack=true;RebuildDetailView();}));
        GuideText(T("通过剪贴板分享 JSON。导出术语包只含人工词条，分享译名和说明另含 AI 参考译文。不会发送给其他人。",
            "JSON via clipboard. Export includes human terms. Share also includes AI suggestions. Nothing is uploaded."),"#8EAFD6",.7f);
    }
    private void WritePack(string mod,bool includeMachine)=>GuardGuide(()=>{
        var json=facade!.Terms.Export(mod,includeMachine);
        facade.Terms.Preview(json,mod);
        Platform.Get<IClipboard>().Value=json;
        guideMessage=statusHint=T("已复制到剪贴板，可保存为 JSON 文件或分享给朋友。","Copied. Save as JSON or share with friends.");
        RebuildDetailView();
    });
    private void ReadPack(string mod)=>GuardGuide(()=>{
        var raw=Platform.Get<IClipboard>().Value??"";
        var kind=ImportHints.Detect(raw);
        if(kind is PasteKind.Connection or PasteKind.Library or PasteKind.Guide or PasteKind.Plain)throw new InvalidDataException(ImportHints.Tip(kind));
        incoming=facade!.Terms.Preview(raw,mod);
        guideMessage=null;
        RebuildDetailView();
    });
    private string? productRoot;
    private int productPage;
    private long checkBagsAt;
    private WorkstationStorage? detailStock;
    private CollapsibleSectionCard? bagSection;
    private bool preserveBagFold;
    private void RefreshDetailStock()
    {
        if(activeTab!=MainTab.Wiki || guideMod!=null || editorId!=null || confirmation!=null || incoming!=null ||
            currentEntry?.RuntimeData?.Item is not {} item || detailStock==null ||
            Environment.TickCount64<checkBagsAt)return;
        checkBagsAt=Environment.TickCount64+500;
        var stock=facade!.GuideStock(false);
        if(ReferenceEquals(stock,detailStock))return;
        int id=item.ItemId;
        var old=detailStock;
        detailStock=stock;
        if(stock.MagicHearts==null && old.MagicHearts==null &&
            stock.Carried?.HasExtra(id)!=true && old.Carried?.HasExtra(id)!=true)return;
        if(stock.MagicHearts==old.MagicHearts && stock.MagicTerminal==old.MagicTerminal && stock.Scope==old.Scope &&
            stock.Describe(id)==old.Describe(id) && stock.Carried?.Available(id)==old.Carried?.Available(id))return;
        float scroll=detailScrollbar.ViewPosition;
        RememberReading();
        preserveBagFold=bagSection?.Collapsed==true;
        try{RebuildDetailView(currentSectionCards.Select(card=>card.Collapsed).ToArray());}
        finally{preserveBagFold=false;}
        ResumeReading();
        detailScrollbar.ViewPosition=scroll;
    }
    private void AddMaterialTools(WikiEntry entry)
    {
        bagSection=null;
        detailStock=null;
        if(facade==null || entry.RuntimeData?.Item is not {} item)return;
        FieldShortcuts(entry);
        if(WikiButtonsUI.Has(WikiButton.Notes)&&facade!.Library.Has(entry.Id))
            Commands(1,(T("查看社区资料","Community sources"),()=>{SwitchTab(MainTab.More);configPage.OpenLibrary(entry.Id);}));
        if(WikiButtonsUI.Has(WikiButton.StockDetails))AddStockDetails(item);
        if(item.UsedIn.Count!=0 && WikiButtonsUI.Has(WikiButton.UsesTree))AddProductTrees(entry,item);
    }
    private void AddStockDetails(ItemRuntimeInfo item)
    {
        var stock=facade!.GuideStock(false);
        if(stock.MagicHearts!=null || ModLoader.HasMod("MagicStorage") || stock.Carried?.HasExtra(item.ItemId)==true ||
            ModLoader.HasMod(CarriedStock.BigBag) || ModLoader.HasMod(CarriedStock.Satchel))
            detailStock=stock;
        string detail=stock.Describe(item.ItemId);
        if(stock.Carried is {} carried && carried.HasExtra(item.ItemId)){
            int qty=carried.Totals.GetValueOrDefault(item.ItemId);
            var available=carried.Available(item.ItemId);
            string label=available is int n?T($"随身 {qty}  ·  可直接供料 {n}",$"Carried {qty}  ·  Available for crafting {n}"):
                T($"随身 {qty}  ·  部分供料状态未知",$"Carried {qty}  ·  Crafting availability incomplete");
            var content=new List<UIElement>{new InlineFlowElement([new TextInline(detail,HexColor:"#99E2D7")],NavigateTo,.78f)};
            if(available<qty)
                content.Add(new InlineFlowElement([new TextInline(T("部分材料需要先取出、取消收藏或开启「参与合成」。",
                    "Some materials need to be withdrawn, unfavorited or enabled for crafting."),HexColor:"#FFE199")],NavigateTo,.74f));
            bagSection=new CollapsibleSectionCard(label,preserveBagFold,content,ReflowDetailList);
            detailList.Add(bagSection);
        }
        else if(detail.Length>0)GuideText(detail,"#99E2D7");
        if(stock.MagicHearts!=null || stock.Table!=null || stock.Scope!=ChestCoverage.Complete)
            GuideText(stock.RangeLabel(ModContent.GetInstance<WikiClientConfig>().CombineWorldWorkstations,Main.netMode==Terraria.ID.NetmodeID.MultiplayerClient),"#ADC7E9",.69f);
    }
    private void AddProductTrees(WikiEntry entry,ItemRuntimeInfo item)
    {
        if(facade==null)return;
        if(productRoot!=entry.Id){productRoot=entry.Id;productPage=0;}
        var outputs=ProductTree.Outputs(facade.Repository,item);
        int count=outputs.Length;
        if(count==0)return;
        int pages=(count+ProductTree.PageSize-1)/ProductTree.PageSize;
        productPage=Math.Clamp(productPage,0,pages-1);
        void Open(bool second)
        {
            var tree=ProductTree.Build(facade.Repository,entry,productPage,second,(facade.Planner as PlannerService)?.CardTier??2);
            if(tree.Edges.Count==0){statusHint=T("没有可用成品","No available products");return;}
            var board=facade.Planner.CreateBoardFromSubgraph(entry.Title+(second?T(" · 两级用途"," · Uses ×2"):T(" · 一级用途"," · Uses ×1"))+(pages>1?$" ({productPage+1}/{pages})":""),
                tree.Nodes,tree.Edges,verticalLayout:true);
            SwitchTab(MainTab.Planner);plannerView.FitAllNodes();
            statusHint=T($"用途树 · {board.Nodes.Count} 个节点 · 双击成品继续查用途",$"Uses · {board.Nodes.Count} nodes · Inspect a product for more uses");
        }
        void Next()
        {
            productPage=(productPage+1)%pages;
            float pos=detailScrollbar.ViewPosition;RebuildDetailView();detailScrollbar.ViewPosition=pos;
        }
        var one=(T("用途树 · 一级","Uses · 1 level"),(Action)(()=>Open(false)));
        var two=(T("用途树 · 两级","Uses · 2 levels"),(Action)(()=>Open(true)));
        if(pages>1)Commands(3,one,two,(T("换组 ","Next ")+$"{productPage+1}/{pages}",Next));
        else Commands(2,one,two);
        if(pages>1)
        {
            int offset=productPage*ProductTree.PageSize;
            string preview=string.Join(" · ",outputs.Skip(offset).Take(3).Select(id=>facade.Repository.ResolveLink(new(ItemId:id))?.Title).Where(n=>n!=null));
            if(preview.Length>0)GuideText($"{offset+1}–{Math.Min(count,offset+ProductTree.PageSize)}   {preview}"+
                (count-offset>3?" …":""),"#BEDBF4",.72f);
        }
        GuideText(T($"材料 → 成品 · 共 {count} 种，分组新建画板，每个成品预览至多 4 种后续用途。",
            $"Material → {count} products. New board per group, up to 4 further uses per product."),"#9BB8D9",.69f);
    }
    private void DrawModHome(string mod)
    {
        var f=facade!;
        var terms=f.Terms;
        var all=f.Repository.GetAllSummaries().Where(x=>x.SourceMod==mod).ToArray();
        var source=f.SearchIndex.Source(mod);
        string name=source?.Name??mod;
        GuideText(name,"#FFE199",1.14f);
        int recipes=all.Sum(e=>e.RuntimeData?.Item?.CraftedFrom.Count??0);
        GuideText(T($"本地已收录 {all.Length} 条  ·  {recipes} 个配方  ·  @{mod}",$"{all.Length} entries  ·  {recipes} recipes  ·  @{mod}"),"#85E4DF");
        bool preset=OutfitCatalog.Sources.Any(x=>x.Id==mod);
        int items=all.Count(x=>x.RuntimeData?.Item!=null);
        int known=all.Count(x=>x.RuntimeData?.Item is {} i && ModDossier.HasSource(i));
        string support=mod switch {
            CarriedStock.BigBag=>T("大背包已接入库存。想直接用里面的材料，请打开「参与合成」。","Big Bag is included. Enable crafting in its settings to use its contents directly."),
            CarriedStock.Satchel=>T("行囊已接入库存。收藏的材料仍计入持有量，取消收藏后才能直接供料。","Satchel items count as owned. Unfavorite materials to use them directly."),
            "MagicStorage"=>T("已适配魔法存储 · 只计可访问的实体库存，不计创造单元。","Magic Storage integration · Counts accessible physical items, excluding creative units."),
            ConversionTableBridge.ModName=>T("已适配转化桌 · 实物计入库存，能量兑换另列估算。","Conversion Table integration · Stored items count. Energy estimates are separate."),
            _ when preset=>T("有离线配装 · 打开时期推荐选择此来源","Offline loadouts · Select this source in Tier Guide"),
            _=>T("通用数据检索 · 暂无专属配装预设","Local lookup · No dedicated loadout preset")
        };
        GuideText(support,preset || mod is "MagicStorage" or ConversionTableBridge.ModName or CarriedStock.BigBag or CarriedStock.Satchel?"#94E4B7":"#FFD18A");
        GuideText(T($"可核实来源 {known}/{items} 件 · 配方、掉落、商店、开箱或微光。脚本事件可能未登记。",
            $"Known sources for {known}/{items} items. Scripted events may not be registered."),"#B4D4F6");
        if(GuidePrompts(mod)){ReflowDetailList();return;}
        if(mod=="Terraria"){ModeAndPacks(mod);ReflowDetailList();return;}
        if(mod==OfflineModGuide.Classic){
            GuideText(T("历史参考 · 灾厄 1.4.5.007（1.4.5.7），1.4 系列的最后一次修补。移植版数值以本局为准。",
                "History · 1.4.5.007 (1.4.5.7), the last 1.4 patch. The port can differ."),"#9EDDEB");
            Commands(1,(T("复制旧版更新记录链接","Copy historical patch notes link"),()=>GuardGuide(()=>{
                Platform.Get<IClipboard>().Value="https://calamitymod.wiki.gg/wiki/1.4.5.007";
                statusHint=T("已复制 1.4.5.007 更新记录链接。","Copied the 1.4.5.007 patch notes link.");
            })));
        }
        if(WikiL10n.IsChinese && terms.Mode!=ModNameMode.Original && OfflineModGuide.Start(mod) is {} intro){
            var pages=all.Where(e=>OfflineModGuide.Find(e) is {Text.Length:>0}).ToArray();
            if(pages.Length>0){
                AddOfflineGuide(intro.Title,intro.Text,intro.Links);
                Commands(1,($"浏览中文指引  ·  {pages.Length} 条",()=>GuideFilter(mod,pages,"离线中文指引")));
            }
        }
        (string,Action) Group(string label,Func<WikiEntry,bool> test){
            var set=all.Where(test).ToArray();
            return ($"{label}  {set.Length}",()=>GuideFilter(mod,set,label));
        }
        Commands(3,
            Group(T("全部","All"),_=>true),Group(T("武器","Weapons"),e=>e.RuntimeData?.Item?.Category==WikiItemCategory.Weapon),
            Group(T("防具","Armor"),e=>e.RuntimeData?.Item?.Armor==true),Group(T("饰品","Accessories"),e=>e.RuntimeData?.Item?.Accessory==true),
            Group(T("材料","Materials"),e=>e.RuntimeData?.Item is {} i&&(i.UsedIn.Count>0||i.Category==WikiItemCategory.Material)),
            Group(T("消耗品","Consumables"),e=>e.RuntimeData?.Item?.Category==WikiItemCategory.Consumable),
            Group(T("制作站","Stations"),e=>e.RuntimeData?.Item?.Station==true),
            Group("Boss",e=>e.Kind==WikiEntryKind.Boss),Group("NPC",e=>e.Kind==WikiEntryKind.Npc),
            Group(T("增益","Buffs"),e=>e.Kind==WikiEntryKind.Buff),
            Group(T("有配方","Has recipe"),e=>e.RuntimeData?.Item?.CraftedFrom.Count>0),
            Group(T("待汉化","Needs Chinese translation"),e=>terms.Missing(terms.Raw[e.Id]).Length>0));
        GuideText(T("常用操作","Explore"),"#FFE396",.86f);
        Commands(2,(T("浏览合成路线","Browse recipes"),()=>GuideFilter(mod,all.Where(e=>e.RuntimeData?.Item?.CraftedFrom.Count>0).ToArray(),
            WikiButtonsUI.Has(WikiButton.BuildTree)?T("点开词条即可生成规划图","Open a recipe to plan"):T("浏览合成路线","Browse recipes"))),
            (T("查看掉落来源","Drops"),()=>GuideFilter(mod,all.Where(e=>e.RuntimeData?.Item?.DroppedBy.Count>0||e.RuntimeData?.Npc?.Drops.Count>0).ToArray(),T("掉落来源","Drops"))));
        var unknown=all.Where(e=>e.RuntimeData?.Item is {} it && !ModDossier.HasSource(it)).ToArray();
        if(unknown.Length>0)Commands(2,(T($"来源待查 {unknown.Length}",$"Unknown sources {unknown.Length}"),()=>GuideFilter(mod,unknown,T("未登记获取方式","Acquisition not registered"))),
            (T("有后续用途","Crafting materials"),()=>GuideFilter(mod,all.Where(e=>e.RuntimeData?.Item?.UsedIn.Count>0).ToArray(),T("可继续合成","Crafting materials"))));
        var featured=all.Where(e=>e.RuntimeData?.Item?.CraftedFrom.Count>0).OrderByDescending(e=>e.RuntimeData!.Item!.UsedIn.Count).Take(3).ToList();
        foreach(var e in featured){
            if(e.RuntimeData?.Item is not {} product || RecipeRoute.Default(product) is not {} recipe)continue;
            detailList.Add(new InlineFlowElement([new LinkInline(e.Title,new(EntryId:e.Id),e.PrimaryIcon),
                new TextInline(T($"    {recipe.Ingredients.Count} 种原料  ·  {product.CraftedFrom.Count} 个配方",$"   Ingredients {recipe.Ingredients.Count} · Recipes {product.CraftedFrom.Count}"),HexColor:"#B7CEED")],NavigateTo,.78f));
        }
        if(WikiTranslateBarElement.Ready)
        {
            GuideText(T("AI 模组研究  ·  先查看提问，再自行发送","AI research · Review before sending"),"#FFE396",.84f);
            Commands(2,(T("介绍这个模组","Overview"),()=>Research(mod,0)),(T("现阶段可换的装备","Upgrades"),()=>Research(mod,1)),
                (T("规划一条制作路线","Plan crafting"),()=>Research(mod,2)),(T("Boss 和掉落","Boss drops"),()=>Research(mod,4)));
        }
        GuideText(T("汉化与个人术语","Translation and terms"),"#FFE396",.86f);
        void Saved()=>GuideFilter(mod,all.Where(e=>terms.Personal(e.Id)!=null||terms.Shared(e.Id)!=null).ToArray(),T("已配置术语","Saved terms"));
        if(WikiTranslateBarElement.Ready)
            Commands(2,(T("按模组批量翻译","Batch translate"),()=>ConfirmTranslation(all)),(T("管理已有术语","Saved terms"),Saved));
        else Commands(1,(T("管理已有术语","Saved terms"),Saved));
        ModeAndPacks(mod);ReflowDetailList();
    }
    private void Research(string mod,int mode,WikiEntry? e=null)=>AskOutfit(ModDossier.Research(mod,mode,e));
    private void ConfirmTranslation(IEnumerable<WikiEntry> set)
    {
        var f=facade!;
        if(f.TranslatingMod){statusHint=T("请等待当前批次结束。","Translation still running.");return;}
        if(!AdventureChat.Settings.AiEnabled||!AiPlannerService.IsConfigured(AdventureChat.Settings)){AskOutfit("");return;}
        var plan=f.FieldTranslator.Plan(set);
        if(plan.Entries.Length==0){guideMessage=statusHint=T("没有待翻译的实时文本。","No untranslated game text.");}
        else {confirmation=plan;CancelPendingEnrich();}
        RebuildDetailView();
    }
    private bool GuidePrompts(string mod)
    {
        var f=facade!;
        if((f.Terms.Warning??guideMessage) is {} note)GuideText(note,"#FFD18C");
        if(f.TranslatingMod){
            Commands(1,(T("停止翻译，保留已完成项","Stop and keep completed entries"),()=>f.FieldTranslator.Stop()));
            return false;
        }
        if(confirmation is {} plan){
            GuideText(T($"将发送 {plan.Entries.Length} 条的原名、说明、条件及关联术语，约 {plan.Characters} 个原文字符，预计 {plan.Requests} 次请求。已缓存项跳过。云端按服务商计费。",
                $"Send names, tooltips, conditions and matching terms for {plan.Entries.Length} entries (~{plan.Characters} source characters, {plan.Requests} requests). Cached entries skipped. Provider fees may apply."),"#FFE2A2");
            Commands(2,(T("确认翻译","Translate"),()=>{confirmation=null;guideMessage=null;f.TranslateMod(plan,AdventureChat.Settings);watchedModTranslation=true;RebuildDetailView();}),
                (T("取消","Cancel"),()=>{confirmation=null;RebuildDetailView();}));
            return true;
        }
        if(incoming!=null||removingPack){
            bool remove=removingPack;
            GuideText(remove?T("移除此模组的全部社区术语？个人修正和 AI 缓存会保留。","Remove this community pack? Personal terms and AI cache will stay."):
                T($"导入 {incoming!.Entries.Count} 条社区术语，将覆盖同 ID 的社区词条。个人修正保留。",$"Import {incoming!.Entries.Count} entries? Matching shared IDs will be replaced. Personal names are kept."),"#FFE2A2");
            if(!remove && incoming!.Entries.Values.Any(v=>v.IncludesSuggestions))
                GuideText(T("含 AI 参考译文，请核对原文后使用。","Includes AI suggestions. Check against the original."),"#FFBF8F");
            if(!remove)foreach(var p in incoming!.Entries.Take(4))GuideText(p.Key+"   →   "+p.Value.Name+" "+string.Join(" / ",p.Value.Aliases));
            Commands(2,(T("确认","Confirm"),()=>GuardGuide(()=>{
                if(remove)f.Terms.ClearShared(mod);else f.Terms.Import(incoming!);
                incoming=null;removingPack=false;guideMessage=T("术语已更新。","Terms updated.");TermsChanged();
            })),(T("取消","Cancel"),()=>{incoming=null;removingPack=false;RebuildDetailView();}));
            return true;
        }
        return false;
    }
    private void OpenTerms(WikiEntry e)
    {
        CancelPendingEnrich();LeaveGuide();BlurSearch();currentEntry=e;editorId=e.Id;
        RebuildDetailView();
    }
    private void DrawTerms(WikiEntry e)
    {
        var f=facade!;var saved=f.Terms.Personal(e.Id);
        GuideText(T("修正译名与别名","Edit names and aliases"),"#FFE39B",1f);
        GuideText(f.Terms.Raw[e.Id].Title+"   ·   "+e.Id,"#9CE4FA");
        GuideText(T("个人译名  ·  留空使用默认名称","Preferred name · Leave blank to use the default"));
        termName=new VanillaSearchInput{Placeholder=e.Title};
        termName.SetText(saved?.Name??"",false);detailList.Add(termName);
        GuideText(T("玩家俗称  ·  用逗号隔开","Aliases · Separate with commas"));
        termAliases=new VanillaSearchInput{Placeholder=T("例如  暴击手套，吸血拳套","Example: Crit glove, Drain glove")};
        termAliases.SetText(string.Join("，",saved?.Aliases??[]),false);detailList.Add(termAliases);
        void Save()=>GuardGuide(()=>{
            f.Terms.Edit(e.Id,termName.Text,termAliases.Text);LeaveGuide();TermsChanged();
            statusHint=T("已保存个人术语，搜索、规划和向导下次查询即生效。","Saved. Search and future lookups use your terms.");
        });
        termName.OnSubmitted+=_=>termAliases.Focus();termAliases.OnSubmitted+=_=>Save();
        Commands(3,(T("保存","Save"),Save),(T("清空输入","Clear"),()=>{termName.SetText("");termAliases.SetText("");}),
            (T("返回","Back"),()=>{LeaveGuide();RebuildDetailView();}));
        GuideText(T("同一俗称可以对应不同模组。两栏清空并保存可撤销个人修正。原游戏与其他玩家的名称不会改变。",
            "Aliases may overlap across mods. Clear both fields and save to reset. In-game names outside this Wiki are unchanged."));
        ReflowDetailList();
    }
    private void AddOfflineGuide(string heading,string hint,string[] links)
    {
        var content=new List<UIElement>{
            new InlineFlowElement([new TextInline(hint,HexColor:"#DFEDFF")],NavigateTo,.81f)
        };
        var nearby=new List<WikiInline>();
        foreach(string id in links){
            if(facade?.Repository.GetById(id) is not {} target)continue;
            if(nearby.Count>0)nearby.Add(new TextInline("     "));
            nearby.Add(new LinkInline(target.Title,new(EntryId:id),target.PrimaryIcon));
        }
        if(nearby.Count>0)content.Add(new InlineFlowElement(nearby,NavigateTo,.78f));
        detailList.Add(new CollapsibleSectionCard(heading,false,content,ReflowDetailList));
    }
    private void AddModTools(WikiEntry e)
    {
        if(facade==null||!facade.Terms.Raw.TryGetValue(e.Id,out var raw))return;
        if(e.SourceMod=="Terraria")return;
        if(GuidePrompts(e.SourceMod))return;
        var actions=new List<(string,Action)>();
        if(WikiButtonsUI.Has(WikiButton.ModHome))actions.Add((T("模组首页","Mod home"),()=>ShowModHome(e.SourceMod)));
        if(WikiButtonsUI.Has(WikiButton.TermsMode)){
            if(WikiTranslateBarElement.Ready && facade.Terms.Missing(raw).Length>0)
                actions.Add((T("翻译说明","Translate"),()=>ConfirmTranslation([e])));
            else actions.Add((ModeLabel()+" ↻",NextMode));
        }
        if(WikiButtonsUI.Has(WikiButton.AskGuide) && WikiTranslateBarElement.Ready)
            actions.Add((T("问向导","Ask AI"),()=>Research(e.SourceMod,3,e)));
        if(actions.Count>0)Commands(actions.Count,actions.ToArray());
        if(facade.Terms.Mode!=ModNameMode.Original && e.Names is {} n && WikiL10n.IsChinese){
            var notes=new List<string>();
            if(n.Chinese.Length>0 && n.Original!=n.Chinese && n.Origin!="内置中文")notes.Add(n.Origin+"  ·  "+n.Original+"  /  "+n.Chinese);
            if(facade.Terms.HasTranslation(raw))notes.Add(WikiUi.T("说明含 AI 参考译文","Includes AI translations"));
            else if(facade.Terms.Shared(e.Id)?.Text?.Count>0)notes.Add(WikiUi.T("说明含社区译文","Includes community translations"));
            if(notes.Count!=0)GuideText(string.Join("     ·     ",notes),"#9EDDEB",.75f);
        }
        if(e.RuntimeData!=null && WikiButtonsUI.Has(WikiButton.Insight))AddInsight(e);
        if(WikiL10n.IsChinese && facade.Terms.Mode!=ModNameMode.Original && OfflineModGuide.Guide(raw) is {} guide)
            AddOfflineGuide("离线指引",guide.Text,guide.Links);
        if(e.RuntimeData!=null && e.Sections.Count==0 && WikiButtonsUI.Has(WikiButton.StockDetails)){
            string facts=ModDossier.Facts(e,facade.Repository,facade.PlanningMaterials());
            detailList.Add(new CollapsibleSectionCard(T("本地档案  ·  游戏数据","Local dossier · Game data"),true,
                [new InlineFlowElement([new TextInline(facts,HexColor:"#BBEADA")],NavigateTo,.75f)],ReflowDetailList));
        }
    }
}
