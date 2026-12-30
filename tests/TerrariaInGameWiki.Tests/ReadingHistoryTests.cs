using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    [Fact]
    public void WindowSwitchPreservesForwardStackAndSharesOnlyBookmarks()
    {
        var history = new WikiHistoryManager(repo, 10, Path.Combine(root, "window-marks.json"));
        history.VisitHome();
        history.NavigateTo(new(ItemId:1));
        history.NavigateTo(new(ItemId:2));
        history.GoBack();
        var first = history.CaptureNavigation();
        history.RestoreNavigation(new([null],0));
        history.NavigateTo(new(ItemId:4));
        history.ToggleBookmark("item:4");
        var second = history.CaptureNavigation();
        int notifications = 0;
        history.Navigated += _ => notifications++;
        history.RestoreNavigation(first);
        Assert.Equal(0, notifications);
        Assert.Equal("item:1", history.CurrentEntryId);
        Assert.True(history.IsBookmarked("item:4"));
        Assert.Equal("item:2", history.GoForward()!.Id);
        history.RestoreNavigation(second);
        Assert.Equal("item:4", history.CurrentEntryId);
        Assert.False(history.CanGoForward);
        Assert.Null(history.GoBack());
        Assert.Null(history.CurrentEntryId);
        Assert.Equal(1, notifications);
    }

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
