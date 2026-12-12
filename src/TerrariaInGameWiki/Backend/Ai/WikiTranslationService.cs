using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TerrariaInGameWiki;

public sealed record WikiTranslationResult(bool Success, WikiEntry Entry, string Message, bool FromCache = false);

/// <summary>
/// AI-powered Wiki translation framework supporting:
/// 1) Real-time on-demand translation of foreign-language entries (e.g. English mod wikis in Chinese client, or Chinese offline wiki in English client).
/// 2) One-click background batch translation with progress tracking and cancellation.
/// 3) Permanent local disk cache keyed by (EntryId, TargetLang, SourceContentHash) so each entry is only translated once.
/// Preserves 100% of WikiLinkTarget links, icons, formatting, and RuntimeData.
/// </summary>
public sealed class WikiTranslationService : IDisposable
{
    private sealed record CachedTranslation(string EntryId, string TargetLang, string SourceHash, string[] Segments);

    private readonly string cacheRoot;
    private readonly AiPlannerService ai;
    private readonly Action<string>? warn;
    private readonly ConcurrentDictionary<string, string[]> memoryCache = new(StringComparer.Ordinal);
    private sealed class TranslationJob(CancellationTokenSource cancellation, Task<WikiTranslationResult> task)
    {
        internal readonly CancellationTokenSource Cancellation = cancellation;
        internal readonly Task<WikiTranslationResult> Task = task;
        internal int Readers;
    }
    private readonly object gate = new();
    private readonly Dictionary<string, TranslationJob> inFlight = new(StringComparer.Ordinal);
    private CancellationTokenSource? batchCts;
    private bool disposed;
    private int cacheRevision;
    internal int CacheRevision => Volatile.Read(ref cacheRevision);
    private sealed record Progress(bool Running, int Done, int Total, int Failed, string Status);
    private volatile Progress progress = new(false, 0, 0, 0, "");
    public bool BatchRunning => progress.Running;
    public int BatchDone => progress.Done;
    public int BatchTotal => progress.Total;
    public int BatchFailed => progress.Failed;
    public string BatchStatus => progress.Status;

    public static string CurrentTargetLang => WikiL10n.IsChinese ? "zh-Hans" : "en-US";

    internal WikiTranslationService(string baseDirectory, AiPlannerService aiService, Action<string>? warnLog = null)
    {
        cacheRoot = Path.Combine(baseDirectory, "Translations");
        ai = aiService;
        warn = warnLog;
    }

    public static bool NeedsTranslation(WikiEntry? entry, string? targetLang = null)
    {
        if (entry is null) return false;
        string lang = targetLang ?? CurrentTargetLang;
        var segments = ExtractSegments(entry);
        if (segments.Count == 0) return false;

        int asciiLetters = 0, hanChars = 0;
        foreach (string s in segments)
        {
            foreach (char c in s)
            {
                if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z') asciiLetters++;
                else if (c is >= '\u3400' and <= '\u9fff') hanChars++;
            }
        }
        if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return asciiLetters >= 24 && hanChars * 5 < asciiLetters;
        return hanChars >= 10;
    }

    public WikiEntry? TryGetCached(WikiEntry entry, string? targetLang = null)
    {
        string lang = Target(targetLang);
        var segments = ExtractSegments(entry);
        if (segments.Count == 0) return null;
        string hash = ComputeHash(segments);
        string key = CacheKey(entry.Id, lang, hash);

        var cachedSegments = ReadSegments(entry.Id, lang, hash, key, segments.Count);
        return cachedSegments == null ? null : ApplySegments(entry, cachedSegments);
    }

    private static string Target(string? lang)
    {
        lang ??= CurrentTargetLang;
        if (string.IsNullOrWhiteSpace(lang) || lang.Length > 48 || !lang.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new ArgumentException("Invalid target language.", nameof(lang));
        return lang;
    }

    private string[]? ReadSegments(string id, string lang, string hash, string key, int count)
    {
        if (memoryCache.TryGetValue(key, out var mem) && mem.Length == count) return mem;

        string path = CachePath(id, lang);
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            var cached = JsonSerializer.Deserialize<CachedTranslation>(stream, WikiBundles.Json);
            if (cached?.EntryId == id && cached.TargetLang == lang && cached.SourceHash == hash &&
                cached.Segments is { } values && ValidSegments(values, count))
            {
                memoryCache[key] = cached.Segments;
                return cached.Segments;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            warn?.Invoke($"Ignored corrupt translation cache for {id}: {ex.Message}");
        }
        return null;
    }

    public async Task<WikiTranslationResult> TranslateEntryAsync(WikiEntry entry, AiPlannerSettings settings, string? targetLang = null, CancellationToken cancellationToken = default)
    {
        string lang = Target(targetLang);
        if (cancellationToken.IsCancellationRequested) return Cancelled(entry);
        var segments = ExtractSegments(entry);
        if (segments.Count == 0)
            return new(false, entry, WikiL10n.T("当前词条没有可翻译的正文。", "No translatable prose in this entry."));
        string hash = ComputeHash(segments);
        string key = CacheKey(entry.Id, lang, hash);
        var cached = ReadSegments(entry.Id, lang, hash, key, segments.Count);
        if (cached != null)
            return new(true, ApplySegments(entry, cached), WikiL10n.T("已加载本地翻译缓存", "Loaded cached translation"), true);

        TranslationJob job;
        lock (gate)
        {
            if (disposed || cancellationToken.IsCancellationRequested) return Cancelled(entry);
            if (!inFlight.TryGetValue(key, out job!))
            {
                // A previous request may have finished between the disk lookup and this lock.
                if (memoryCache.TryGetValue(key, out var hit))
                    return new(true, ApplySegments(entry, hit), WikiL10n.T("已加载本地翻译缓存", "Loaded cached translation"), true);
                var source = new CancellationTokenSource();
                job = new(source, RunTranslateAsync(entry, segments, hash, lang, settings, key, source.Token));
                inFlight.Add(key, job);
            }
            job.Readers++;
        }
        try
        {
            var result = await job.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            // Share translated strings only. Each view keeps its own links, icons and runtime snapshot.
            return result with { Entry = result.Success ? ApplySegments(entry, memoryCache[key]) : entry };
        }
        catch (OperationCanceledException) { return Cancelled(entry); }
        finally
        {
            bool last;
            lock (gate)
            {
                last = --job.Readers == 0;
                if (last) inFlight.Remove(key);
            }
            if (last)
            {
                if (job.Task.IsCompleted) job.Cancellation.Dispose();
                else
                {
                    job.Cancellation.Cancel();
                    _ = job.Task.ContinueWith(_ => job.Cancellation.Dispose(), TaskScheduler.Default);
                }
            }
        }
    }

    private static WikiTranslationResult Cancelled(WikiEntry entry) =>
        new(false, entry, WikiL10n.T("翻译已取消。", "Translation cancelled."));

    private async Task<WikiTranslationResult> RunTranslateAsync(WikiEntry entry, List<string> segments, string hash, string lang,
        AiPlannerSettings settings, string key, CancellationToken ct)
    {
        try
        {
            var translated = new string[segments.Count];
            const int maxChunkItems = 40;
            const int maxChunkChars = 3600;
            int offset = 0;

            string targetName = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                ? "Simplified Chinese (简体中文)"
                : "natural English";
            string systemPrompt =
                $"You are a professional Terraria & tModLoader Wiki translator. Translate every string in the input JSON array into {targetName}. " +
                "Keep Terraria item/NPC/boss/biome names accurate and consistent. Preserve numbers, percentages, and punctuation. " +
                "Return ONLY a valid JSON array of strings with the EXACT SAME length and order as the input array, with no markdown fences or extra commentary.";

            while (offset < segments.Count)
            {
                ct.ThrowIfCancellationRequested();
                var chunk = new List<string>();
                int chars = 0;
                while (offset + chunk.Count < segments.Count && chunk.Count < maxChunkItems)
                {
                    string next = segments[offset + chunk.Count];
                    if (chunk.Count > 0 && chars + next.Length > maxChunkChars) break;
                    chunk.Add(next);
                    chars += next.Length;
                }

                string userPrompt = $"Entry: {entry.Title} ({entry.EnglishTitle}, Mod: {entry.SourceMod})\n" +
                    JsonSerializer.Serialize(chunk);
                var (raw, err) = await ai.CompleteRawAsync(settings, systemPrompt, userPrompt, ct, maxTokens: 4096).ConfigureAwait(false);
                if (err != null || string.IsNullOrWhiteSpace(raw))
                    return new WikiTranslationResult(false, entry, err ?? WikiL10n.T("翻译失败：AI 未返回内容。", "Translation failed: empty AI response."));

                if (!TryParseStringArray(raw, chunk.Count, out var mapped))
                    return new WikiTranslationResult(false, entry, WikiL10n.T("翻译返回格式无法解析，请重试。", "Could not parse AI translation JSON."));

                for (int i = 0; i < chunk.Count; i++)
                    translated[offset + i] = mapped[i];
                offset += chunk.Count;
            }

            ct.ThrowIfCancellationRequested();
            memoryCache[key] = translated;
            Interlocked.Increment(ref cacheRevision);
            bool saved=SaveDiskCache(entry.Id, lang, hash, translated);
            return new(true,entry,saved?WikiL10n.T("AI 翻译完成（已缓存）", "Translated & cached"):
                WikiL10n.T("译文仅保存在本次运行中。", "Translation available for this session only."));
        }
        catch (OperationCanceledException)
        {
            return new WikiTranslationResult(false, entry, WikiL10n.T("翻译已取消。", "Translation cancelled."));
        }
        catch (Exception ex)
        {
            warn?.Invoke($"Wiki translation error for {entry.Id}: {ex.Message}");
            return new WikiTranslationResult(false, entry, WikiL10n.T("翻译出错，请检查 AI 配置。", "Translation error; check AI settings."));
        }
    }

    public bool StartBatch(IEnumerable<WikiEntry> candidates, AiPlannerSettings settings, string? targetLang = null)
    {
        string lang = Target(targetLang);
        lock (gate)
        {
            if (disposed || batchCts != null || !settings.AiEnabled) return false;
            var cts = new CancellationTokenSource();
            batchCts = cts;
            progress = new(true, 0, 0, 0, WikiL10n.T("正在检查外文词条…", "Checking entries…"));
            _ = Task.Run(() => TranslateBatch(candidates, settings, lang, cts));
            return true;
        }
    }

    private async Task TranslateBatch(IEnumerable<WikiEntry> candidates, AiPlannerSettings settings, string lang, CancellationTokenSource cts)
    {
        var token = cts.Token;
        var queue = new List<WikiEntry>();
        int done = 0, failed = 0;
        string? error = null;
        try
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in candidates)
            {
                token.ThrowIfCancellationRequested();
                if (!NeedsTranslation(entry,lang) || !seen.Add(entry.Id)) continue;
                var segments = ExtractSegments(entry);
                string hash = ComputeHash(segments);
                if (ReadSegments(entry.Id, lang, hash, CacheKey(entry.Id, lang, hash), segments.Count) == null)
                    queue.Add(entry);
            }
            foreach (var entry in queue)
            {
                token.ThrowIfCancellationRequested();
                progress = new(true, done, queue.Count, failed, WikiL10n.T(
                    $"批量翻译中 {done + failed}/{queue.Count}，失败 {failed}",
                    $"Translating {done + failed}/{queue.Count}, failed {failed}"));
                var result = await TranslateEntryAsync(entry, settings, lang, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (result.Success) done++; else failed++;
                if (done + failed < queue.Count) await Task.Delay(350, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            error = WikiL10n.T("批量翻译中断，请检查词条与缓存。", "Translation interrupted. Check entries and cache.");
            warn?.Invoke($"Batch translation failed: {ex.Message}");
        }
        finally
        {
            lock (gate)
            {
                string status = error ?? (token.IsCancellationRequested
                    ? WikiL10n.T($"翻译已停止，已完成 {done} 篇", $"Translation stopped, {done} completed")
                    : queue.Count == 0 ? WikiL10n.T("没有需要翻译的新外文词条。", "No untranslated entries.")
                    : WikiL10n.T($"翻译完成，成功 {done} 篇，失败 {failed} 篇", $"Finished, {done} translated, {failed} failed"));
                progress = new(false, done, queue.Count, failed, status);
                batchCts = null;
                cts.Dispose();
            }
        }
    }

    public void CancelBatch()
    {
        lock (gate) batchCts?.Cancel();
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            batchCts?.Cancel();
            foreach (var job in inFlight.Values.ToArray()) job.Cancellation.Cancel();
        }
    }

    private bool SaveDiskCache(string entryId, string lang, string hash, string[] segments)
    {
        try
        {
            string path = CachePath(entryId, lang);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WikiFiles.WriteJson(path, new CachedTranslation(entryId, lang, hash, segments));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warn?.Invoke($"Failed to save translation cache: {ex.Message}");
            return false;
        }
    }

    private string CachePath(string entryId, string lang)
    {
        string safe = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(entryId)))[..24].ToLowerInvariant();
        return Path.Combine(cacheRoot, lang, safe + ".json");
    }

    private static string CacheKey(string entryId, string lang, string hash) => $"{lang}|{entryId}|{hash}";

    private static string ComputeHash(List<string> segments)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
        foreach (string s in segments) w.Write(s);
        w.Flush();
        return Convert.ToHexString(SHA256.HashData(ms.ToArray()))[..16];
    }

    private static bool ValidSegments(string[] values, int count) =>
        values.Length == count && values.All(s => !string.IsNullOrWhiteSpace(s));

    private static bool TryParseStringArray(string raw, int expectedCount, out string[] result)
    {
        result = [];
        string s = raw.Trim();
        int start = s.IndexOf('[');
        int end = s.LastIndexOf(']');
        if (start < 0 || end <= start) return false;
        string json = s[start..(end + 1)];
        try
        {
            var arr = JsonSerializer.Deserialize<string[]>(json);
            if (arr != null && ValidSegments(arr, expectedCount))
            {
                result = arr;
                return true;
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static List<string> ExtractSegments(WikiEntry entry)
    {
        var list = new List<string>();
        void AddIfText(string? s) { if (!string.IsNullOrWhiteSpace(s)) list.Add(s); }

        AddIfText(entry.Summary);
        foreach (var sec in entry.Sections)
        {
            if (sec.Id == "wiki-source") continue;
            AddIfText(sec.Heading);
            foreach (var block in sec.Blocks) ExtractBlock(block, AddIfText);
        }
        return list;
    }

    private static void ExtractBlock(WikiBlock block, Action<string?> add)
    {
        switch (block)
        {
            case ParagraphBlock p:
                ExtractInlines(p.Inlines, add); break;
            case ListBlock l:
                foreach (var item in l.Items) ExtractInlines(item, add); break;
            case CalloutBlock c:
                add(c.Title);
                foreach (var child in c.Body) ExtractBlock(child, add); break;
            case InfoboxBlock ib:
                foreach (var row in ib.Rows) { add(row.Key); ExtractInlines(row.Value, add); } break;
            case TableBlock tb:
                foreach (var h in tb.Headers) add(h);
                foreach (var row in tb.Rows) foreach (var cell in row) ExtractInlines(cell, add); break;
        }
    }

    private static void ExtractInlines(List<WikiInline> inlines, Action<string?> add)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case TextInline t: add(t.Text); break;
                case LinkInline l: add(l.DisplayText); break;
                case BadgeInline b: add(b.Label); break;
            }
        }
    }

    private static WikiEntry ApplySegments(WikiEntry entry, string[] translated)
    {
        int idx = 0;
        string Next(string original) => string.IsNullOrWhiteSpace(original) || idx >= translated.Length ? original : translated[idx++];

        string summary = Next(entry.Summary);
        var sections = new List<WikiSection>(entry.Sections.Count);
        foreach (var sec in entry.Sections)
        {
            if (sec.Id == "wiki-source") { sections.Add(sec); continue; }
            string heading = Next(sec.Heading);
            var blocks = sec.Blocks.Select(b => ApplyBlock(b, Next)).ToList();
            sections.Add(sec with { Heading = heading, Blocks = blocks });
        }
        return entry with { Summary = summary, Sections = sections };
    }

    private static WikiBlock ApplyBlock(WikiBlock block, Func<string, string> next) => block switch
    {
        ParagraphBlock p => p with { Inlines = ApplyInlines(p.Inlines, next) },
        ListBlock l => l with { Items = l.Items.Select(item => ApplyInlines(item, next)).ToList() },
        CalloutBlock c => c with { Title = next(c.Title), Body = c.Body.Select(b => ApplyBlock(b, next)).ToList() },
        InfoboxBlock ib => ib with { Rows = ib.Rows.Select(r => new InfoboxRow(next(r.Key), ApplyInlines(r.Value, next))).ToList() },
        TableBlock tb => tb with
        {
            Headers = tb.Headers.Select(next).ToList(),
            Rows = tb.Rows.Select(r => r.Select(c => ApplyInlines(c, next)).ToList()).ToList()
        },
        _ => block
    };

    private static List<WikiInline> ApplyInlines(List<WikiInline> inlines, Func<string, string> next)
    {
        var result = new List<WikiInline>(inlines.Count);
        foreach (var inline in inlines)
        {
            result.Add(inline switch
            {
                TextInline t => t with { Text = next(t.Text) },
                LinkInline l => l with { DisplayText = next(l.DisplayText) },
                BadgeInline b => b with { Label = next(b.Label) },
                _ => inline
            });
        }
        return result;
    }
}
