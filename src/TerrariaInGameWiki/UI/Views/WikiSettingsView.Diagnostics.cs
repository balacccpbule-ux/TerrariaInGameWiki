using ReLogic.OS;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiSettingsView
{
    private void DiagnosticsPage()
    {
        if(WikiFacade.Instance is not {} api)return;
        var counts=api.Repository.GetAllSummaries().GroupBy(e=>e.SourceMod).ToDictionary(g=>g.Key,g=>g.Count());
        string Bool(bool value)=>value?L("开启","On"):L("关闭","Off");
        string snapshots;
        try{snapshots=api.BoardEditor.Checkpoints().Count.ToString();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){snapshots=L("暂时不可读","Unavailable");}
        var rows=new List<string>{
            $"TerrariaInGameWiki {ModContent.GetInstance<WikiUISystem>().Mod.Version}   ·   {Main.versionNumber}   ·   {WikiUi.Language}",
            L("本地词条","Local entries")+$"  {counts.Values.Sum():N0}    ·    "+L("缓存语言","Cache language")+"  "+DiskWikiCache.Locale,
            L("联网补全","Online fallback")+"  "+Bool(ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback)+
                "    ·    "+L("AI 配置","AI setup")+"  "+(WikiTranslateBarElement.Ready?L("已配置","Configured"):L("未启用","Inactive")),
            L("本世界规划板快照","Planner snapshots in this world")+"  "+snapshots,
            L("光标查词","Inspect")+"  "+WikiKeybinds.Label("InspectUnderCursor")+"    ·    "+L("快速检索","Quick search")+"  "+WikiKeybinds.Label("QuickSearch")
        };
        string[] common=["FargowiltasSouls","ThoriumMod","CalamityMod"];
        foreach(var id in common.Concat(ArticleTools.Recent.Keys).Distinct())
            if(ModLoader.TryGetMod(id,out var mod))
                rows.Add($"{id} {mod.Version}   ·   {counts.GetValueOrDefault(id):N0} "+L("条","entries")+"   ·   "+ArticleTools.Describe(id));
        foreach(var row in rows)Text(row);
        Text(L("显示本次游戏最近的查询结果。复制后可自行发给作者，不含密钥、存档路径或聊天内容。","Recent lookups this session. Copy and share if needed. No keys, save paths or chat."));
        Buttons((L("刷新状态","Refresh"),()=>{notice="";rebuild=true;}),
            (L("复制诊断","Copy report"),()=>{
                try{Platform.Get<IClipboard>().Value=string.Join(Environment.NewLine,rows);notice=L("已复制诊断信息","Report copied");}
                catch{notice=L("无法使用剪贴板","Clipboard unavailable");}
            }));
    }
}
