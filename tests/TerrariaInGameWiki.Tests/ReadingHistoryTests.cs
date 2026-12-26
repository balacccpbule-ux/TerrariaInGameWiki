using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void ReadingHomeIsAPageAndNeverAnEntryOrABookmark()
    {
        var h=new WikiHistoryManager(repo,10,Path.Combine(root,"marks.json"));
        h.VisitHome();
        h.NavigateTo(new(ItemId:1));
        h.NavigateTo(new(ItemId:2));
        h.VisitHome();
        h.VisitHome();
        Assert.Null(h.CurrentEntryId);
        Assert.Equal("item:2",h.GoBack()!.Id);
        Assert.Equal("item:1",h.GoBack()!.Id);
        Assert.Equal("item:2",h.GoForward()!.Id);
        Assert.Null(h.GoForward());
        Assert.Null(h.CurrentEntryId);
        Assert.False(h.CanGoForward);
        Assert.Equal(new[]{"item:1","item:2"},h.RecentHistory);
        Assert.Empty(h.GetBookmarks());
        h.GoBack();
        h.NavigateTo(new(ItemId:4));
        Assert.False(h.CanGoForward);
        Assert.Equal("item:2",h.GoBack()!.Id);
    }
}
