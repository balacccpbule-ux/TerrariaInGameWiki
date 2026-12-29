using Microsoft.Xna.Framework;
using ReLogic.OS;
using System.Threading.Tasks;
using Terraria.UI;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiSettingsView
{
    private Task? libraryJob;
    private Task<CommunityIndex>? parsing;
    private CommunityIndex? candidate;
    private InstalledReference? pendingRemoval,pendingConsent;
    private CommunityHit? reading;
    private string libraryMessage="",afterJob="",typedQuery="",searchTerm="";
    private int pageOffset;
    private bool waitingForLibrary,showFormat,conflictsOnly;
    private string[]? importFiles;
    private int fileStart;
    private readonly Stack<CommunityHit> parents=new();
    private bool confirmPlan;
    internal Action<string>? VisitEntry,Question,PlanEntry;
    private CommunityLibrary Library=>AdventureChat.Facade!.Library;
    internal void OpenLibrary(string? id=null){
        Select(Section.Library);parents.Clear();confirmPlan=false;pendingConsent=pendingRemoval=null;
        if(id!=null)candidate=null;
        if(id!=null&&Library.Runtime.Entries.TryGetValue(id,out var key)){
            typedQuery=searchTerm=key;reading=Library.Search(key,1).FirstOrDefault();pageOffset=0;conflictsOnly=false;
        }
        ReloadLibrary();
    }
    private void ReloadLibrary(string message=""){
        if(reading==null){parents.Clear();confirmPlan=false;}
        libraryMessage=message;rebuild=true;scroll.ViewPosition=0;
    }
    private void WriteLibrary(Task task,string success){
        if(libraryJob!=null)return;
        pendingRemoval=pendingConsent=null;libraryJob=task;afterJob=success;
        ReloadLibrary();
    }
    private void TickLibrary(){
        if(section!=Section.Library||AdventureChat.Facade==null)return;
        if(waitingForLibrary&&Library.Loading.IsCompleted){waitingForLibrary=false;ReloadLibrary();}
        if(libraryJob is not {IsCompleted:true} job)return;
        libraryJob=null;
        if(job.IsCompletedSuccessfully){
            candidate=parsing?.Result;
            reading=null;conflictsOnly=false;pageOffset=0;
            if(parsing==null){typedQuery=searchTerm="";importFiles=null;}
            ReloadLibrary(afterJob);
        }else{
            var e=job.Exception?.GetBaseException();
            ReloadLibrary(e is InvalidDataException?e.Message:
                e is UnauthorizedAccessException or IOException?L("无法读取或保存。请检查文件位置和权限。","Check file location and permissions."):
                L("无法识别此文件。请用 UTF-8 资料包或原版单文件星图。","Use a UTF-8 JSON pack or the original single-file Soul Atlas."));
        }
        parsing=null;
    }
    private void PreviewFile(string file){
        if(libraryJob!=null)return;
        candidate=null;reading=null;showFormat=false;
        parsing=Library.Preview(file);
        WriteLibrary(parsing,"");
    }
    private void ScanImports(){
        try{
            Directory.CreateDirectory(Library.Imports);
            importFiles=Directory.EnumerateFiles(Library.Imports).Where(f=>Path.GetExtension(f).ToLowerInvariant() is ".json" or ".htm" or ".html")
                .OrderBy(Path.GetFileName).ToArray();
            fileStart=0;ReloadLibrary(importFiles.Length==0?L("目录为空。放入文件后点「刷新文件」。","Drop files in the folder and refresh."):"");
        }catch(Exception){ReloadLibrary(L("无法打开导入目录。也可复制文件路径。","Cannot open folder. Try copying the file path."));}
    }
    private void Accent(string text,string color="#FFDC81"){
        var line=new InlineFlowElement([new TextInline(text,HexColor:color)],_=>{},.8f);
        line.Reflow(Math.Max(160,lastWidth-54));list.Add(line);
    }
    private void LibraryPage(){
        var lib=Library;
        if(!lib.Loading.IsCompleted){waitingForLibrary=true;Accent(L("正在载入本地资料…","Loading local library…"));return;}
        if(lib.Loading.IsFaulted){
            _=lib.Loading.Exception;
            Accent(L("本地资料库无法读取。保留原文件，请检查 Community/library.json 后重新加载模组。","Local library could not be read. Check Community/library.json and reload. Original retained."));return;
        }
        if(libraryJob!=null){
            Accent(parsing==null?L("正在保存资料…","Saving…"):L("正在读取资料，核对本局物品和配方…","Reading data and checking recipes…"));
            Text(L("可以切换页面。确认导入前不会更改资料库。","You may leave this page. Preview does not change the library."));return;
        }
        if(libraryMessage!="")Accent(libraryMessage,"#93E8CC");
        if(candidate is {} data){
            var previous=lib.Packs.FirstOrDefault(x=>x.Data.Pack.Id==data.Pack.Id);
            Accent(L("导入预览   /   ","Import preview   /   ")+data.Pack.Name+"    "+data.Pack.Version);
            Text(L($"共 {data.Rows.Count:N0} 条    本局匹配 {data.Matched:N0}    模组未加载 {data.Missing:N0}    未识别 {data.Unknown:N0}    重复 {data.Duplicate:N0}",
                $"{data.Rows.Count:N0} entries    Matched {data.Matched:N0}    Mod absent {data.Missing:N0}    Unknown {data.Unknown:N0}    Duplicates {data.Duplicate:N0}"));
            Text(L($"{data.Checks.Count:N0} 条参考配方，{data.Conflicts} 条与本局材料不同或未登记。未加载的物品只供查阅。",
                $"{data.Checks.Count:N0} reference recipes. {data.Conflicts} differ or have no live recipe. Unmatched items are for reference only."));
            if(data.Versions.Length>0)Text(L("资料版本 → 本局    ","Pack → current    ")+string.Join("    ",data.Versions.Take(5)));
            if(previous!=null)Accent(L("将替换同 ID 的资料包，原有 AI 授权不会沿用。","Replaces this pack. AI access must be granted again."),"#FFBD86");
            Text(L("只保存本地文字和配方参考。不会执行网页代码、修改游戏配方或自动发送给 AI。","Stores local references. No page scripts, recipe changes or automatic sharing."));
            Buttons((L("确认导入","Import"),()=>{if(libraryJob==null)WriteLibrary(lib.Install(data),L("已保存。可在下方搜索，AI 访问默认关闭。","Imported locally. Search below. AI access is off."));}),
                (L("取消","Cancel"),()=>{candidate=null;ReloadLibrary(L("未导入，原资料已保留。","Cancelled. Library unchanged."));}));
            foreach(var group in data.Checks.GroupBy(kv=>kv.Key.Source).Take(8)){
                int matched=group.Count(p=>p.Value==ReferenceStatus.MaterialsMatch);
                int missing=group.Count(p=>p.Value==ReferenceStatus.NotLoaded);
                int changed=group.Count()-matched-missing;
                Accent($"{group.Key}    /    "+L($"{group.Count()} 条配方      材料一致 {matched}      有差异 {changed}      本局未匹配 {missing}",
                    $"{group.Count()} recipes      Same materials {matched}      Differences {changed}      Unmatched {missing}"),"#A4D8FF");
            }
            var examples=data.Rows.Values.SelectMany(e=>(e.Recipes??[]).Where(r=>data.Checks[r]==ReferenceStatus.Different)
                .Select(r=>(e,r,delta:data.Difference(e,r)))).Where(x=>x.delta!="").OrderBy(x=>x.delta.Length).Take(3).ToArray();
            if(examples.Length>0)Accent(L("差异示例    ·    合成时以本局为准","Examples    ·    Use in-game recipes for crafting"));
            foreach(var x in examples)Text(x.e.Title+"    /    "+x.r.Source+"    ·    "+x.delta);
            return;
        }
        if(reading!=null){ShowReference(reading);return;}
        if(pendingConsent is {} allow){
            Accent(allow.Data.Pack.Name+"   ·   "+L("允许完整 AI 检索？","Allow Full AI to search?"));
            Text(L("提问涉及社区资料时，相关片段会发给当前 AI 服务。每次最多返回 3 条，不发送原文件或个人笔记。确认你愿意分享这些内容。",
                "For library questions, relevant excerpts go to your selected AI provider. At most 3 results per lookup. No file or personal notes."));
            Text(L("更换服务商前可关闭授权。已发送的对话不会自动删除。","Revoke here before changing providers. Earlier chat messages remain."));
            Buttons((L("允许检索","Allow search"),()=>{if(libraryJob==null)WriteLibrary(lib.Toggle(allow,true),L("已授权。向完整 AI 提问时写上「资料库」和物品名。","Allowed. Mention ‘community library’ and the item in Full AI."));}),
                (L("取消","Cancel"),()=>{pendingConsent=null;ReloadLibrary();}));return;
        }
        if(pendingRemoval is {} removing){
            Accent(L("从本机移除这份资料？","Remove from library?")+"   "+removing.Data.Pack.Name);
            Text(L("不会删除导入源文件或个人笔记。","Source files and personal notes stay unchanged."));
            Buttons((L("确认移除","Remove pack"),()=>{if(libraryJob==null)WriteLibrary(lib.Remove(removing),L("已移除。","Removed."));}),
                (L("取消","Cancel"),()=>{pendingRemoval=null;ReloadLibrary();}));return;
        }
        Accent(L("社区资料库    /    本地导入","Community library    /    Local import"));
        Text(L("把 JSON 资料包或《魂系合成星图》单文件 HTML 放入目录，刷新后选择文件。也可以复制本机文件路径。",
            "Put a JSON pack or single-file Soul Atlas HTML in the folder and refresh, or copy a local file path."));
        Buttons((L("打开导入目录","Open folder"),()=>{try{Directory.CreateDirectory(lib.Imports);Terraria.Utils.OpenFolder(lib.Imports);}catch(Exception){ReloadLibrary(lib.Imports);}}),
            (L("刷新文件","Refresh files"),ScanImports),
            (L("粘贴文件路径","Paste file path"),()=>{
                try{var path=Platform.Get<IClipboard>().Value?.Trim().Trim('"')??"";
                    if(path.Length>1024||CommunityReader.Secret.IsMatch(path)){ReloadLibrary(L("只需文件路径，连接配置请前往 AI 连接。","Paste the file path only. Use AI connection for settings."));return;}
                    PreviewFile(path);
                }catch(Exception){ReloadLibrary(L("请复制文件路径。","Copy the local path."));}}),
            (L("制作资料包","Make a pack"),()=>{showFormat=!showFormat;ReloadLibrary();}),
            (L("攻略与笔记入口","Guide shortcuts"),()=>OpenButtons()));
        if(showFormat){
            Text(L("在物品页 → 随身手册 → 攻略分享复制单条攻略。整包示例可保存为 UTF-8 的 .json 文件，原版用 Terraria/内部名。","For single entries use Field guide → Guides. Save this template as UTF-8 .json. Use Terraria/InternalName for vanilla."));
            Buttons((L("复制 JSON 示例","Copy JSON template"),()=>{try{Platform.Get<IClipboard>().Value=CommunityReader.Example;ReloadLibrary(L("已复制资料包示例。","Template copied."));}catch(Exception){ReloadLibrary(L("无法复制","Clipboard unavailable"));}}));
        }
        if(importFiles is {Length:>0} files){
            foreach(var file in files.Skip(fileStart).Take(4))
                Option(Path.GetFileName(file),L("检查内容，不立即安装","Check contents before import"),null,()=>PreviewFile(file),L("预览","Preview"));
            if(files.Length>4)Buttons((L("下一组文件","More files"),()=>{fileStart=fileStart+4<files.Length?fileStart+4:0;ReloadLibrary();}));
            Buttons((L("收起文件","Hide files"),()=>{importFiles=null;ReloadLibrary();}));
        }
        if(lib.CanUndo)Buttons((L("撤销上次变更","Undo last change"),()=>{if(libraryJob==null)WriteLibrary(lib.Undo(),L("已恢复。","Restored."));}));
        foreach(var pack in lib.Packs){
            var d=pack.Data;
            Option(d.Pack.Name+"   ·   "+d.Pack.Version,
                L($"{d.Rows.Count:N0} 条   /   本局匹配 {d.Matched:N0}   /   待核对配方 {d.Conflicts}",
                $"{d.Rows.Count:N0} entries   /   {d.Matched:N0} matched   /   {d.Conflicts} recipes to check"),
                pack.Enabled,()=>{if(libraryJob==null)WriteLibrary(lib.Toggle(pack,false),pack.Enabled?L("已停用，AI 授权也已关闭。","Disabled. AI access revoked."):L("已启用。","Enabled."));});
            var actions=new List<(string,Action)>();
            if(pack.Enabled)actions.Add((pack.AllowAI?L("AI 可查 · 关闭","AI on · revoke"):L("AI 关闭 · 授权","AI off · allow"),()=>{
                if(!pack.AllowAI){pendingConsent=pack;ReloadLibrary();}
                else if(libraryJob==null)WriteLibrary(lib.Toggle(pack,true),L("已关闭 AI 检索。","AI access revoked."));}));
            actions.Add((L("移除","Remove"),()=>{pendingRemoval=pack;ReloadLibrary();}));
            Buttons(actions.ToArray());
        }
        if(!lib.Packs.Any(x=>x.Enabled))return;
        var bar=AdventureLayout.Row();
        var search=new VanillaSearchInput{Placeholder=L("搜索已导入的物品、别名或说明","Search imported items or notes")};
        search.SetText(typedQuery,false); fields["librarySearch"]=search;
        search.OnTextChanged+=value=>typedQuery=value;
        void Go(){search.Blur();searchTerm=typedQuery=search.Text.Trim();pageOffset=0;conflictsOnly=false;ReloadLibrary();}
        search.OnSubmitted+=_=>Go();
        int w=lastWidth-52;
        AdventureLayout.Place(bar,search,0,0,w-242,30);
        AdventureLayout.Button(bar,w-236,91,L("查资料","Search"),Go);
        AdventureLayout.Button(bar,w-139,139,conflictsOnly?L("显示全部","Show all"):L("查看配方差异","Differences"),()=>{
            pageOffset=0;conflictsOnly=!conflictsOnly;typedQuery=searchTerm="";ReloadLibrary();});
        list.Add(bar);
        const int page=6;
        var hits=conflictsOnly?lib.Packs.Where(x=>x.Enabled).SelectMany(p=>p.Data.Rows.Values.Where(e=>
            e.Recipes?.Any(r=>p.Data.Checks[r] is ReferenceStatus.Different or ReferenceStatus.NoRecipe)==true)
            .Select(x=>new CommunityHit(p.Data,x))).Skip(pageOffset).Take(page+1).ToArray():lib.Search(searchTerm,page+1,false,null,pageOffset);
        if(hits.Length==0)Text(L("没找到，试试物品原名或内部名。","No matches. Try an internal name."));
        foreach(var hit in hits.Take(page)){
            var d=hit.Index;var e=hit.Row;
            Option(e.Title+"    "+e.Id,d.Pack.Name+"    ·    "+(d.Live.Items.ContainsKey(e.Id)?L("本局已匹配","In game"):L("仅供参考","Reference only")),
                null,()=>{reading=hit;ReloadLibrary();},L("查看","View"));
        }
        var paging=new List<(string,Action)>();
        if(pageOffset>0)paging.Add((L("上一页","Previous"),()=>{pageOffset-=page;ReloadLibrary();}));
        if(hits.Length>page)paging.Add((L("下一页","Next"),()=>{pageOffset+=page;ReloadLibrary();}));
        if(paging.Count>0)Buttons(paging.ToArray());
    }
    private void ShowReference(CommunityHit hit){
        var (index,e)=hit;
        var actions=new List<(string,Action)>{(L("← 资料库","← Library"),()=>{reading=null;ReloadLibrary();})};
        if(parents.Count>0)actions.Add((L("返回上级","Back"),()=>{reading=parents.Pop();confirmPlan=false;ReloadLibrary();}));
        if(index.Live.Items.TryGetValue(e.Id,out var live)){
            actions.Add((L("查看本局词条","Open live entry"),()=>VisitEntry?.Invoke(live.Entry)));
            if(live.Recipes.Length>0&&WikiButtonsUI.Has(WikiButton.BuildTree))
                actions.Add((L("规划本局配方","Plan in game"),()=>{confirmPlan=true;ReloadLibrary();}));
        }
        var pack=Library.Packs.FirstOrDefault(p=>p.Data==index&&p.Enabled);
        if(pack?.AllowAI==true)actions.Add((L("用完整 AI 核对","Ask Full AI"),()=>Question?.Invoke(L("【社区资料】","[Library] ")+e.Id+" ["+index.Pack.Id+"] "+L("对照本局与参考版本，说明材料和实际差异。","Compare live and reference versions. Explain differences in materials."))));
        else if(pack!=null)actions.Add((L("允许 AI 检索…","Allow AI…"),()=>{pendingConsent=pack;reading=null;ReloadLibrary();}));
        Buttons(actions.ToArray());
        Accent(e.Title+"   /   "+e.Id);
        Text(index.Pack.Name+"    "+index.Pack.Version+"    ·    "+L("参考资料不计入库存和合成需求","References do not affect inventory or requirements"));
        if(live==null){
            var owner=e.Id.Split('/')[0];
            Accent(index.Live.Mods.ContainsKey(owner)?L("当前版本找不到该标识，保留原文供查阅。","No matching ID in this version. For reference only."):
                L("本局未加载 ","Not loaded    ")+owner+(index.Pack.Mods?.TryGetValue(owner,out var ver)==true?"   ·   "+L("资料版本 ","Pack version ")+ver:""),"#FFCA95");
        }
        Accent(L("本局配方   ·   ","Live recipe   ·   ")+index.Current(e),live==null?"#FFCD96":"#93E8CC");
        if(confirmPlan&&live!=null){
            Text(L("只将游戏已登记的合成路线送到规划板。下方的社区配方不参与材料统计。","Use only registered game recipes for planning. Reference rows never affect totals."));
            Buttons((L("按本局生成规划图","Build live tree"),()=>{confirmPlan=false;PlanEntry?.Invoke(live.Entry);}),
                (L("取消","Cancel"),()=>{confirmPlan=false;ReloadLibrary();}));
        }
        if(e.Recipes is {Length:>0})Text(L("点蓝色材料可逐层查看。不同版本分开计算。","Select blue ingredients to drill down. Versions stay separate."));
        foreach(var r in (e.Recipes??[]).OrderByDescending(r=>r.Source=="2.0")){
            string status=index.Checks[r] switch {
                ReferenceStatus.MaterialsMatch=>L("材料一致","Materials match"),
                ReferenceStatus.Different=>L("材料有差异，以本局为准","Different ingredients. Use the live recipe."),
                ReferenceStatus.NoRecipe=>L("本局未登记","No live recipe"),
                _=>L("本局未匹配","Not matched")};
            int missing=r.Materials.Count(v=>!index.Rows.ContainsKey(v.Id)&&!index.Live.Items.ContainsKey(v.Id));
            Accent(r.Source+"   ·   "+L($"{r.Materials.Length} 项材料    ·    ",$"{r.Materials.Length} ingredients    ·    ")+status+(missing>0?L($"   ·   {missing} 个未识别标识",$"   ·   {missing} unknown IDs"):""),"#FFCF94");
            if(missing>0)Text(L("未识别的材料保留原始标识，不与其他版本合并。","Unknown materials keep their original IDs. Other versions stay separate."));
            string delta=index.Difference(e,r);
            if(delta!="")Accent(delta,"#FFB49D");
            var parts=new List<WikiInline>();
            foreach(var mat in r.Materials){
                if(parts.Count>0)parts.Add(new TextInline("    "));
                var label=index.NameOf(mat.Id)+" ×"+mat.Count;
                var target=index.Live.Items.GetValueOrDefault(mat.Id);
                if(index.Rows.ContainsKey(mat.Id)||target!=null)
                    parts.Add(new LinkInline(label,new(EntryId:mat.Id),target==null?null:AdventureChat.Facade!.Repository.GetById(target.Entry)?.PrimaryIcon));
                else parts.Add(new TextInline(label,HexColor:"#CCD4E4"));
            }
            var materials=new InlineFlowElement(parts,link=>{
                if(link.EntryId is not {} key)return;
                if(index.Rows.TryGetValue(key,out var child)){
                    if(child==e)return;
                    if(parents.Count>=80)parents.Clear();
                    parents.Push(hit);reading=new(index,child);confirmPlan=false;ReloadLibrary();
                }else if(index.Live.Items.TryGetValue(key,out var ing))VisitEntry?.Invoke(ing.Entry);
            },.80f);
            materials.Reflow(Math.Max(160,lastWidth-54));list.Add(materials);
            if(r.Station!=""||r.Conditions!="")Text((r.Station==""?"":L("制作站   ","Station   ")+r.Station)+"   "+r.Conditions);
        }
        if(e.Text!=""){Accent(L("资料原文","Notes"));Text(e.Text);}
        if(index.Versions.Length>0)Text(L("版本提示   ","Version notes   ")+string.Join("    ",index.Versions.Take(4)));
    }
}
