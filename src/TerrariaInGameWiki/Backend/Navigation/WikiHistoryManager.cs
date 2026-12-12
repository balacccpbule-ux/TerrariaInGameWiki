using System.Text.Json;
namespace TerrariaInGameWiki;

public sealed class WikiHistoryManager : IWikiHistoryManager
{
    private readonly IWikiRepository repository;
    private readonly int max;
    private readonly string bookmarkPath;
    private readonly List<string> history = [];
    private HashSet<string> bookmarks;
    private int cursor = -1;

    public WikiHistoryManager(IWikiRepository repository,int capacity,string bookmarkPath)
    {
        this.repository=repository; this.bookmarkPath=bookmarkPath; max=Math.Max(1,capacity);
        try
        {
            bookmarks = File.Exists(bookmarkPath)
                ? new(JsonSerializer.Deserialize<string[]>(File.ReadAllText(bookmarkPath)) ?? [],StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException) { bookmarks = new(StringComparer.OrdinalIgnoreCase); }
    }

    public event Action<WikiEntry>? Navigated;
    public string? CurrentEntryId => cursor >= 0 ? history[cursor] : null;
    public bool CanGoBack => cursor > 0;
    public bool CanGoForward => cursor+1 < history.Count;
    public IReadOnlyList<string> RecentHistory => history.AsReadOnly();

    public WikiEntry? NavigateTo(WikiLinkTarget target)
    {
        var entry=repository.ResolveLink(target);
        if (entry is null) return null;
        if (CurrentEntryId != entry.Id)
        {
            history.RemoveRange(cursor+1,history.Count-cursor-1);
            history.Add(entry.Id);
            if (history.Count > max) history.RemoveAt(0);
            cursor=history.Count-1;
        }
        Navigated?.Invoke(entry);
        return entry;
    }
    private WikiEntry? Move(int index)
    {
        if(index < 0 || index >= history.Count) return null;
        cursor=index;
        var entry=repository.GetById(history[index]);
        if(entry is not null) Navigated?.Invoke(entry);
        return entry;
    }
    public WikiEntry? GoBack() => Move(cursor-1);
    public WikiEntry? GoForward() => Move(cursor+1);
    public bool IsBookmarked(string entryId) => bookmarks.Contains(entryId);
    public IReadOnlyList<string> GetBookmarks() => bookmarks.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    internal string BookmarkPath=>bookmarkPath;
    internal void AdoptBookmarks(IEnumerable<string> ids)=>bookmarks=new(ids,StringComparer.OrdinalIgnoreCase);
    public bool ToggleBookmark(string entryId)
    {
        var next = new HashSet<string>(bookmarks,bookmarks.Comparer);
        bool added=next.Add(entryId);
        if(!added) next.Remove(entryId);
        WikiFiles.WriteJson(bookmarkPath,next.Order(StringComparer.OrdinalIgnoreCase).ToArray());
        bookmarks=next;
        return added;
    }
}
