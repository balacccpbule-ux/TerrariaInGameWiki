namespace TerrariaInGameWiki;

// Read-only projection. Never write bilingual content back to the translation cache.
internal static class ArticleReview
{
    internal static WikiEntry Compare(WikiEntry local, WikiEntry original)
    {
        var sections=new List<WikiSection>();
        foreach(var source in original.Sections)
        {
            var target=local.Sections.FirstOrDefault(s=>s.Id==source.Id);
            if(target==null || source.Id=="wiki-source" || ReferenceEquals(target,source))
            {
                sections.Add(source);
                continue;
            }
            var blocks=new List<WikiBlock>(target.Blocks);
            blocks.Add(new DividerBlock());
            blocks.AddRange(source.Blocks);
            sections.Add(target with {Heading=target.Heading==source.Heading ? target.Heading : target.Heading+" / "+source.Heading, Blocks=blocks});
        }
        string summary=local.Summary;
        if(original.Summary.Length!=0 && summary!=original.Summary)
            summary+="\n\n"+WikiUi.T("原文","Original")+"\n"+original.Summary;
        return local with {Summary=summary,Sections=sections};
    }

    internal static string Feedback(WikiEntry entry,string version,string modVersion,string status)
    {
        // Deliberate allowlist: no settings, user prompts, world/player names, paths or custom URL parameters.
        string site=Uri.TryCreate(entry.Source.WikiUrl,UriKind.Absolute,out var url) && url.Scheme=="https" ? url.Host : "-";
        return $"TerrariaInGameWiki {version} · {DiskWikiCache.Locale}\n{entry.Id} · {entry.SourceMod} {modVersion}\n"+
            $"{entry.Source.Origin} · {site} · {status}\n"+WikiUi.T("遇到的问题：","Problem: ");
    }
}
