using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public sealed class MediaWikiOnlineProvider : IOnlineWikiProvider
{
    private static readonly TimeSpan RequestTimeout=TimeSpan.FromSeconds(8), OperationTimeout=TimeSpan.FromSeconds(24);
    private static readonly HttpClient Shared=new(new HttpClientHandler {
        AllowAutoRedirect=false, AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }) { Timeout=RequestTimeout, MaxResponseContentBufferSize=6*1024*1024 };
    private readonly HttpClient client;
    private readonly DiskWikiCache cache;
    private readonly IWikiRepository repo;
    private readonly Func<bool> enabled;
    private readonly Action<string>? log;
    private readonly ModWikiRegistry sites;
    private readonly SemaphoreSlim gate=new(1,1);
    private readonly ConcurrentDictionary<string,DateTimeOffset> lastWarning=new(), retryAfter=new();

    public MediaWikiOnlineProvider(DiskWikiCache cache,IWikiRepository repository,Func<bool> enabled,
        Action<string>? log=null,HttpClient? client=null)
        :this(cache,repository,enabled,ModWikiRegistry.BuiltIn,log,client) { }

    internal MediaWikiOnlineProvider(DiskWikiCache cache,IWikiRepository repository,Func<bool> enabled,
        ModWikiRegistry sites,Action<string>? log,HttpClient? client)
    {
        this.cache=cache; repo=repository; this.enabled=enabled; this.sites=sites;
        this.log=log; this.client=client??Shared;
    }

    internal bool Supports(string mod)=>sites.GetEndpoints(mod).Count!=0;
    public async Task<WikiEntry?> FetchAsync(WikiLinkTarget target,CancellationToken cancellationToken=default)
    {
        if(!enabled() || cancellationToken.IsCancellationRequested) return null;
        var entry=repo.ResolveLink(target);
        var sourceMod=target.ModFullName?.Split('/')[0];
        if(sourceMod is not null && !string.Equals(sourceMod,entry?.SourceMod,StringComparison.OrdinalIgnoreCase)) entry=null;
        if(entry is null)
        {
            if(string.IsNullOrWhiteSpace(target.Title)) return null;
            var mod=sourceMod??"Terraria";
            entry=new WikiEntry {Id="online:"+mod+":"+target.Title,Title=target.Title,SourceMod=mod,
                PrimaryIcon=target.ModFullName is null?null:new(WikiIconKind.None,ModFullName:target.ModFullName),
                Kind=target.NpcId.HasValue?WikiEntryKind.Npc:WikiEntryKind.Other};
        }
        var result=await FetchBody(entry,cancellationToken).ConfigureAwait(false);
        return result.Status==OnlineLookupStatus.Success ? result.Entry : null;
    }

    public async Task<WikiEntry?> TryEnrichOnlineAsync(WikiEntry entry,CancellationToken cancellationToken=default) =>
        (await TryEnrichOnlineDetailedAsync(entry,cancellationToken).ConfigureAwait(false)).Entry;

    public Task<OnlineLookupResult> TryEnrichOnlineDetailedAsync(WikiEntry entry,CancellationToken cancellationToken=default)
        =>Enrich(entry,cancellationToken,false);

    internal Task<OnlineLookupResult> RefreshAsync(WikiEntry entry,CancellationToken token)=>Enrich(entry,token,true);

    private async Task<OnlineLookupResult> Enrich(WikiEntry entry,CancellationToken cancellationToken,bool refresh)
    {
        if(!enabled()) return new(OnlineLookupStatus.Disabled,entry,"联网补查已关闭。");
        if(cancellationToken.IsCancellationRequested) return new(OnlineLookupStatus.NetworkOrRateLimited,entry,"本次查询已取消。");
        if(entry.Sections.Any(s=>s.Blocks.Count>0) && !(refresh && entry.Source.Origin==WikiOrigin.OnlineCache))
            return new(OnlineLookupStatus.AlreadyHasContent,entry,"已有词条正文。");
        var result=await FetchBody(entry,cancellationToken,refresh).ConfigureAwait(false);
        if(result.Status!=OnlineLookupStatus.Success || result.Entry is not {} body) return result with {Entry=entry};
        return result with {Entry=entry with {Summary=body.Summary,Sections=body.Sections,Source=body.Source}};
    }

    private void Warn(string host,string message)
    {
        var now=DateTimeOffset.UtcNow;
        if(lastWarning.TryGetValue(host,out var last) && now-last<TimeSpan.FromMinutes(10)) return;
        lastWarning[host]=now;
        log?.Invoke($"Wiki lookup ({host}): {message}");
    }

    private sealed class MissingEndpoint : Exception { }
    private async Task<JsonDocument> Request(Uri api,string parameters,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var request=new HttpRequestMessage(HttpMethod.Get,api.AbsoluteUri+"?format=json&formatversion=2&"+parameters);
        request.Headers.UserAgent.ParseAdd("TerrariaInGameWiki/1.0");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(RequestTimeout);
        using var response=await client.SendAsync(request,timeout.Token).ConfigureAwait(false);
        if(response.StatusCode==HttpStatusCode.NotFound) throw new MissingEndpoint();
        if((int)response.StatusCode is >=300 and <400 && response.Headers.Location is {} location &&
           Uri.TryCreate(api,location,out var destination) && destination.Scheme=="https" &&
           destination.Host==api.Host && destination.PathAndQuery=="/") throw new MissingEndpoint();
        if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
        {
            var now=DateTimeOffset.UtcNow;
            var retry=response.Headers.RetryAfter;
            var until=retry?.Date ?? now+(retry?.Delta??TimeSpan.FromMinutes(10));
            retryAfter[api.Host]=until>now?until:now.AddMinutes(10);
        }
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
    }

    private static bool MissingPage(JsonElement root)
    {
        if(!root.TryGetProperty("error",out var error)) return false;
        var code=error.GetProperty("code").GetString();
        if(code is "missingtitle" or "invalidtitle") return true;
        throw new InvalidDataException("MediaWiki API: "+code);
    }

    private async Task<WikiEntry?> ParsePage(WikiEntry entry,Uri api,string title,string? prefix,CancellationToken token)
    {
        using var doc=await Request(api,"action=parse&prop=text%7Crevid&redirects=1&disableeditsection=1&disabletoc=1&page="+Uri.EscapeDataString(title),token).ConfigureAwait(false);
        if(MissingPage(doc.RootElement)) return null;
        var parsed=doc.RootElement.GetProperty("parse");
        var canonical=parsed.GetProperty("title").GetString()??title;
        if(!WikiLookupTitles.InScope(canonical,prefix)) return null;
        var page=api.Host.EndsWith(".wiki.gg",StringComparison.OrdinalIgnoreCase)
            ? new Uri(api,"wiki/"+string.Join("/",canonical.Replace(' ','_').Split('/').Select(Uri.EscapeDataString)))
            : new Uri(api,"index.php?title="+Uri.EscapeDataString(canonical));
        WikiEntry? Resolve(string name)
        {
            var linked=repo.ResolveLink(new(Title:name));
            return linked?.SourceMod==entry.SourceMod ? linked : null;
        }
        var (summary,sections)=MediaWikiHtml.Convert(parsed.GetProperty("text").GetString()??"",page,Resolve);
        if(sections.Count==0) return null;
        return entry with {Summary=summary,Sections=sections,RuntimeData=null,
            Source=new(WikiOrigin.OnlineCache,page.AbsoluteUri,parsed.TryGetProperty("revid",out var rev)?rev.ToString():null)};
    }

    private async Task<WikiEntry?> AtSite(WikiEntry entry,Uri api,CancellationToken token)
    {
        string? prefix=ModWikiRegistry.Prefix(entry.SourceMod,api);
        var names=WikiLookupTitles.Candidates(entry,api.AbsolutePath.StartsWith("/zh/",StringComparison.OrdinalIgnoreCase));
        if(names.Count==0) return null;
        var tried=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var name in names)
        {
            string title=prefix is null || name.StartsWith(prefix+"/",StringComparison.OrdinalIgnoreCase) ? name : prefix+"/"+name;
            if(!tried.Add(title)) continue;
            var body=await ParsePage(entry,api,title,prefix,token).ConfigureAwait(false);
            if(body is not null) return body;
        }
        string term=names[0];
        if(api.AbsolutePath.StartsWith("/zh/",StringComparison.OrdinalIgnoreCase) && names.Count>1 &&
           term.IndexOfAny(['，','、',','])>=0) term=names[1];
        string query=term+(prefix is null?"":" prefix:"+prefix+"/");
        using var matches=await Request(api,"action=query&list=search&srlimit=3&srnamespace=0&srsearch="+Uri.EscapeDataString(query),token).ConfigureAwait(false);
        if(MissingPage(matches.RootElement)) return null;
        var results=matches.RootElement.GetProperty("query").GetProperty("search").EnumerateArray()
            .Take(3).Select(hit=>hit.GetProperty("title").GetString());
        var best=WikiLookupTitles.BestMatch(names,results,prefix,tried,entry.Kind);
        return best is null ? null : await ParsePage(entry,api,best,prefix,token).ConfigureAwait(false);
    }

    private readonly ConcurrentDictionary<string,DateTimeOffset> missingApis=new();
    private async Task<OnlineLookupResult> FetchBody(WikiEntry entry,CancellationToken caller,bool refresh=false)
    {
        string locale=DiskWikiCache.Locale;
        var endpoints=sites.GetEndpoints(entry.SourceMod);
        if(endpoints.Count==0) return new(OnlineLookupStatus.UnsupportedMod,null,"尚未配置此模组的 Wiki 站点。");
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(caller);
        budget.CancelAfter(OperationTimeout);
        var token=budget.Token;
        bool acquired=false,answered=false;
        string host=new Uri(endpoints[0]).Host;
        var unavailable=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            acquired=true;
            var saved=await Task.Run(()=>cache.Get(entry.Id,locale),token).ConfigureAwait(false);
            if(!refresh && saved?.Sections is {} sections && sections.Any(s=>s.Blocks.Count>0))
                return new(OnlineLookupStatus.Success,saved,"已读取本地 Wiki 缓存。"){FromCache=true};
            foreach(var address in endpoints)
            {
                var api=new Uri(address); host=api.Host;
                if(locale!="zh" && api.AbsolutePath=="/zh/api.php" && api.Host.EndsWith(".wiki.gg",StringComparison.OrdinalIgnoreCase))continue;
                if(!refresh && missingApis.TryGetValue(address,out var retry) && retry>DateTimeOffset.UtcNow)continue;
                if(unavailable.Contains(host)) continue;
                if(retryAfter.TryGetValue(host,out var until) && until>DateTimeOffset.UtcNow)
                    return new(OnlineLookupStatus.NetworkOrRateLimited,null,"站点正在退避，请稍后再试。");
                WikiEntry? body;
                try { body=await AtSite(entry,api,token).ConfigureAwait(false); answered=true; }
                catch(MissingEndpoint) { missingApis[address]=DateTimeOffset.UtcNow.AddHours(1); continue; }
                catch(OperationCanceledException) when(!token.IsCancellationRequested)
                {
                    Warn(host,"Timed out"); unavailable.Add(host); continue;
                }
                catch(HttpRequestException ex) when(ex.StatusCode is null)
                {
                    Warn(host,ex.Message); unavailable.Add(host); continue;
                }
                if(body is null) continue;
                token.ThrowIfCancellationRequested();
                missingApis.TryRemove(address,out _);
                var prior=saved??(refresh && entry.Source.Origin==WikiOrigin.OnlineCache?entry:null);
                if(locale=="zh" && prior!=null && LocalArticle.ChineseProse(prior.Summary) && !LocalArticle.ChineseProse(body.Summary))
                    return new(OnlineLookupStatus.Success,prior,"保留已有的中文正文。"){FromCache=true,FallbackPreserved=true};
                try { await Task.Run(()=>cache.Put(body,TimeSpan.FromDays(7),locale),token).ConfigureAwait(false); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Warn(host,ex.Message); }
                return new(OnlineLookupStatus.Success,body,"已取得 Wiki 正文。");
            }
            return answered && unavailable.Count==0 ? new(OnlineLookupStatus.NotFound,null,"Wiki 中没有匹配的词条。") :
                new(OnlineLookupStatus.NetworkOrRateLimited,null,"Wiki API 暂不可用或请求超时。");
        }
        catch(OperationCanceledException)
        {
            if(!caller.IsCancellationRequested) Warn(host,"Timed out");
            return new(OnlineLookupStatus.NetworkOrRateLimited,null,caller.IsCancellationRequested?"本次查询已取消。":"Wiki 请求超时。");
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or KeyNotFoundException or FormatException or RegexMatchTimeoutException or InvalidDataException)
        {
            Warn(host,ex.Message);
            return new(OnlineLookupStatus.NetworkOrRateLimited,null,"Wiki 连接失败、响应异常或请求受限。");
        }
        finally { if(acquired) gate.Release(); }
    }
}

internal static class WikiLookupTitles
{
    private static readonly Regex WordBreak=new(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])");
    private static readonly Regex GluedOf=new(@"(?<=[a-z])(ofthe|of)(?=[A-Z])");
    private static readonly HashSet<string> Segments=new(["head","body","tail","boss","npc","main","clone"],StringComparer.OrdinalIgnoreCase);
    private static bool Cjk(string text)=>text.Any(c=>c is >= '\u3400' and <= '\u9fff');
    internal static IReadOnlyList<string> Candidates(WikiEntry e,bool chinese)
    {
        var raw=e.PrimaryIcon?.ModFullName?.Split('/').LastOrDefault()??"";
        var split=WordBreak.Replace(GluedOf.Replace(raw,m=>m.Value=="ofthe"?" of the ":" of ")," ").Replace('_',' ').Trim();
        string clean=split;
        if(e.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss)
        {
            var words=split.Split(' ',StringSplitOptions.RemoveEmptyEntries).ToList();
            while(words.Count>1 && Segments.Contains(words[^1]) && !string.Join(" ",words).Equals("Calamitas Clone",StringComparison.OrdinalIgnoreCase))
                words.RemoveAt(words.Count-1);
            clean=string.Join(" ",words);
        }
        var names=new List<string>();
        void Add(string? value)
        {
            value=value?.Trim();
            if(!string.IsNullOrEmpty(value) && value.Length<=240 && !names.Contains(value,StringComparer.OrdinalIgnoreCase)) names.Add(value);
        }
        if(chinese && Cjk(e.Title))
        {
            Add(e.Title);
            foreach(var part in e.Title.Split(['，','、',','],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Reverse()) Add(part);
        }
        else
        {
            void AddDisplay(string value)
            {
                if(value.Equals(raw,StringComparison.OrdinalIgnoreCase) || value.Equals(split,StringComparison.OrdinalIgnoreCase))
                    Add(clean);
                Add(value);
            }
            if(e.EnglishTitle.Length!=0) AddDisplay(e.EnglishTitle);
            if(!Cjk(e.Title)) AddDisplay(e.Title);
            Add(clean);
            if((e.Kind is WikiEntryKind.Npc or WikiEntryKind.Boss) && clean.Length>0 &&
               !clean.StartsWith("The ",StringComparison.OrdinalIgnoreCase)) Add("The "+clean);
            Add(split); Add(e.Title);
        }
        return names.Take(5).ToArray();
    }
    internal static bool InScope(string title,string? prefix)=>prefix is null ||
        title.Replace('_',' ').StartsWith(prefix+"/",StringComparison.OrdinalIgnoreCase) ||
        title.EndsWith(" ("+prefix+")",StringComparison.OrdinalIgnoreCase);

    internal static string? BestMatch(IReadOnlyList<string> names,IEnumerable<string?> results,string? prefix,
        HashSet<string> tried,WikiEntryKind kind)
    {
        int highest=0;
        string? best=null;
        foreach(var result in results)
        {
            if(string.IsNullOrWhiteSpace(result) || tried.Contains(result) || !InScope(result,prefix)) continue;
            string leaf=result.Replace('_',' ').Split('/').Last().Trim();
            if(prefix is not null && leaf.EndsWith(" ("+prefix+")",StringComparison.OrdinalIgnoreCase))
                leaf=leaf[..^(prefix.Length+3)];
            if(Regex.IsMatch(result,@"(?:^|[/ :])(?:guide|strategy|strategies|history|gallery|lore|策略|攻略|历史|图库|图鉴)(?:$|[/ :])|(?:攻略|策略|历史|图库)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)) continue;
            if((kind is WikiEntryKind.Npc or WikiEntryKind.Boss) && Regex.IsMatch(leaf,@"(?:\b(?:trophy|relic|mask|music box)|纪念章|圣物|面具)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)) continue;
            int score=names.Max(n=>Score(n,leaf));
            if(score>highest) { highest=score; best=result; }
        }
        return best;
    }

    private static int Score(string query,string title)
    {
        string Normalize(string s)=>Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
        var q=Normalize(query); var t=Normalize(title);
        if(q==t && q.Length>0) return 100;
        if(Cjk(q)) return q.Length>=2 && t.Contains(q,StringComparison.Ordinal) ? 75 : 0;
        var terms=q.Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(w=>w is not ("the" or "of" or "and")).ToArray();
        if(terms.Length==0) return 0;
        var words=t.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(terms.All(w=>words.Contains(w,StringComparer.Ordinal))) return 80-Math.Min(20,words.Length-terms.Length);
        var missing=terms.Where(w=>!words.Contains(w,StringComparer.Ordinal)).ToArray();
        return missing.Length==1 && missing[0].Length>=5 && words.Any(w=>OneEditApart(missing[0],w)) ? 45 : 0;
    }
    private static bool OneEditApart(string a,string b)
    {
        if(a.Length>b.Length) (a,b)=(b,a);
        if(b.Length-a.Length>1) return false;
        int i=0;
        while(i<a.Length && a[i]==b[i]) i++;
        if(b.Length>a.Length) return a.AsSpan(i).SequenceEqual(b.AsSpan(i+1));
        if(i==a.Length || a.AsSpan(i+1).SequenceEqual(b.AsSpan(i+1))) return true;
        return i+1<a.Length && a[i]==b[i+1] && a[i+1]==b[i] && a.AsSpan(i+2).SequenceEqual(b.AsSpan(i+2));
    }
}
