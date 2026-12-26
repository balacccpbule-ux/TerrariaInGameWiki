using Xunit;

namespace TerrariaInGameWiki.Tests;

public class BoardNoteTests
{
    [Fact]
    public void GettingStartedPromptOnlyAppearsOnAnEmptySurface()
    {
        var board=new PlannerBoard();
        Assert.True(board.IsBlank);
        Assert.False((board with {Texts=[new(){Text="NOTE"}]}).IsBlank);
        Assert.False((board with {Strokes=[new()]}).IsBlank);
        Assert.False((board with {Nodes=[new(){Title="Goal"}]}).IsBlank);
    }

    [Theory]
    [InlineData("Note saved. Ctrl+Z to undo.")]
    [InlineData("Note removed. Ctrl+Z to undo.")]
    [InlineData("No changes.")]
    [InlineData("Start with an item or boss above, or build a tree from the wiki.")]
    [InlineData("Enter adds a line. Esc or Ctrl+Enter saves the note.")]
    public void PlannerPromptsWorkOfflineInEveryBuiltInLocale(string phrase)
    {
        Assert.True(WikiUi.Labels.ContainsKey(phrase),phrase);
        var row=WikiUi.Labels[phrase];
        Assert.Equal(phrase,row[0]);
        Assert.Equal(8,row.Length);
        Assert.All(row.Skip(1),localized=>Assert.NotEqual(phrase,localized));
    }
}
