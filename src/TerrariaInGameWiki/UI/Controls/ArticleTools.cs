using ReLogic.OS;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;

namespace TerrariaInGameWiki.UI;

internal static class ArticleTools
{
    internal static readonly Dictionary<string,(OnlineLookupStatus Status,string Language,long Ms,bool Cached)> Recent=[];
    internal static void Record(string mod,OnlineLookupResult result,long started)
    {
        if(result.Status is OnlineLookupStatus.AlreadyHasContent or OnlineLookupStatus.UnsupportedMod)return;
        string lang=result.Status==OnlineLookupStatus.Success && result.Entry is {} entry
            ? (LocalArticle.ChineseProse(entry.Summary)?"zh":"") : "";
        Recent[mod]=(result.Status,lang,Math.Max(0,Environment.TickCount64-started),result.FromCache);
    }
    internal static string Describe(string mod)
    {
        if(!Recent.TryGetValue(mod,out var r))return WikiUi.T("暂无查询记录","No checks yet");
        string status=r.Status switch{
            OnlineLookupStatus.Success=>r.Language=="zh"?WikiUi.T("中文正文","Chinese article"):WikiUi.T("原文已载入","Original loaded"),
            OnlineLookupStatus.Disabled=>WikiUi.T("联网已关闭","Offline"),
            OnlineLookupStatus.NotFound=>WikiUi.T("未找到正文","No matching page"),
            _=>WikiUi.T("联网失败或限流","Unavailable or rate-limited")
        };
        return status+(r.Cached?WikiUi.T(" · 缓存"," · Cache"):"")+$" · {r.Ms} ms";
    }

    internal static WikiMainUIState.GuideRow Row(WikiEntry entry, string status, Action? refresh,
        bool paired, Action? compare, Action<string> notify, bool translated)
    {
        var actions=new List<(string,Action)>();
        if (compare!=null) actions.Add((paired?WikiUi.T("结束对照","End comparison"):translated?WikiUi.T("原译对照","Compare text"):WikiUi.T("对照原文","Compare original"),compare));
        if (refresh!=null && ModContent.GetInstance<WikiClientConfig>().EnableOnlineFallback &&
            (entry.Source.Origin==WikiOrigin.OnlineCache || entry.Sections.Count==0) &&
            WikiFacade.Instance?.HasOnlineSource(entry.SourceMod)==true)
            actions.Add((WikiUi.T("刷新此条","Refresh page"),refresh));
        actions.Add((WikiUi.T("复制纠错信息","Copy issue info"),()=>{
            string version=ModLoader.TryGetMod(entry.SourceMod,out var mod)?mod.Version.ToString():Main.versionNumber;
            try {
                Platform.Get<IClipboard>().Value=ArticleReview.Feedback(entry,ModContent.GetInstance<WikiUISystem>().Mod.Version.ToString(),version,status);
                notify(WikiUi.T("已复制词条编号、版本和来源。请补充问题后发给作者。","Copied ID, version and source. Add what went wrong."));
            } catch { notify(WikiUi.T("无法使用剪贴板","Clipboard unavailable")); }
        }));
        return new(actions.Count,actions.ToArray());
    }
}

// Restore the section under the top of the viewport even if an async response inserts a new toolbar.
internal sealed record ArticleReading(float Scroll,CollapsibleSectionCard.ReadingState[] Sections,int Anchor,float Offset)
{
    internal static ArticleReading Capture(SmoothScrollList list,UIScrollbar bar)
    {
        var cards=list.OfType<CollapsibleSectionCard>().ToArray();
        // UIList updates its inner container's screen position on draw. During a rebuild it
        // can still carry the previous frame's scroll. Work entirely in list coordinates.
        float top=bar.ViewPosition;
        int index=top<1 ? -1 : Array.FindIndex(cards,c=>c.Top.Pixels<=top+16 && c.Top.Pixels+c.GetOuterDimensions().Height>top);
        return new(top,cards.Select(c=>c.CaptureReading()).ToArray(),index,
            index<0?0:cards[index].Top.Pixels-top);
    }
    internal void Restore(SmoothScrollList list,UIScrollbar bar,Action reflow)
    {
        var cards=list.OfType<CollapsibleSectionCard>().ToArray();
        var matches=Sections.Select((state,i)=>(state,i)).GroupBy(x=>x.state.Heading)
            .ToDictionary(g=>g.Key,g=>new Queue<(CollapsibleSectionCard.ReadingState state,int i)>(g));
        CollapsibleSectionCard? anchor=null;
        foreach(var card in cards)
        {
            if(!matches.TryGetValue(card.Heading,out var group) || !group.TryDequeue(out var prior))continue;
            card.RestoreReading(prior.state);
            if(prior.i==Anchor)anchor=card;
        }
        reflow();
        bar.ViewPosition=anchor==null ? Scroll : anchor.Top.Pixels-Offset;
        list.SyncToScrollbar();
        list.Recalculate();
    }
}
