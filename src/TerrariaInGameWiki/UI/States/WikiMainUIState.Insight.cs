using Terraria.ModLoader;
using static TerrariaInGameWiki.WikiUi;

namespace TerrariaInGameWiki.UI;

internal sealed partial class WikiMainUIState
{
    private string? confirmingInsight;
    private void RefreshInsight()
    {
        float scroll=detailScrollbar.ViewPosition;
        RebuildDetailView(currentSectionCards.Select(c=>c.Collapsed).ToArray());
        detailScrollbar.ViewPosition=scroll;
    }

    private void AddInsight(WikiEntry e)
    {
        var f=facade!;
        var insights=f.Insights;
        string modVersion=ModLoader.TryGetMod(e.SourceMod,out var mod)?mod.Version.ToString():"";
        string language=Language.Length>0?Language:(WikiL10n.IsChinese?"zh":"en");
        string evidence=ModArticle.Describe(e,f.Repository,f.TileDisplayName)+"\n"+ModDossier.Facts(e,f.Repository);
        var request=EntryInsight.Prepare(e,modVersion,language,evidence);
        string? cached=insights.Read(request);
        if(confirmingInsight!=request.Key)confirmingInsight=null;
        if(cached!=null)
            detailList.Add(new CollapsibleSectionCard(T("AI 解读 · 本地缓存，推断仅供参考","AI tips · Cached, may be inaccurate"),false,
                [new InlineFlowElement([new TextInline(cached,HexColor:"#DDD2FC")],NavigateTo,.77f)],ReflowDetailList));
        if(insights.Running==request.Key){
            Commands(1,(T("正在整理使用技巧…  点击取消","Writing tips… Click to cancel"),()=>{insights.Cancel();RefreshInsight();}));
            return;
        }
        if(!WikiTranslateBarElement.Ready)return;
        if(insights.Running!=null){
            GuideText(T("正在解读另一条词条…","Another entry is being analyzed…"));
            return;
        }
        if(insights.Failed(request))GuideText(T("解读失败或无法保存，请检查连接和存储后重试。","Could not generate or save tips. Check connection and storage."),"#FFD18C");
        if(confirmingInsight==request.Key){
            GuideText(T("仅发送此词条的名称、模组版本、说明和相关游戏数据。不发送玩家档案或背包。服务商可能收费。",
                "Send entry names, mod version, tooltip and game facts. No inventory or player profile. Provider fees may apply."),"#FFE2A2");
            Commands(2,(T("生成解读","Generate tips"),()=>{
                confirmingInsight=null;
                if(WikiTranslateBarElement.Ready && currentEntry?.Id==e.Id){
                    var settings=AdventureChat.Settings;
                    insights.Begin(request,ct=>f.ChatService.CompleteRawAsync(settings,request.System,request.Evidence,ct,640));
                }
                RefreshInsight();
            }),(T("取消","Cancel"),()=>{confirmingInsight=null;RefreshInsight();}));
        }else Commands(1,(cached==null?T("AI 解读 · 用法与攻略","AI tips · How to use this"):T("重新生成解读","Regenerate tips"),
            ()=>{confirmingInsight=request.Key;RefreshInsight();}));
    }
}
