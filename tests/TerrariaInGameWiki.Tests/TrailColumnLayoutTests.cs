using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class TrailColumnLayoutTests
{
    [Fact]
    public void BranchesAreKeptTogetherWithoutUsingHorizontalRows()
    {
        var layout = TrailColumnLayout.Arrange([
            new("bar",null,50),new("sword","bar",50),new("bow","bar",50),
            new("upgrade","sword",50),new("other",null,50)]);
        Assert.Equal(new[]{"bar","sword","upgrade","bow","other"},layout.OrderBy(x=>x.Value.Y).Select(x=>x.Key));
        Assert.Equal(layout["bow"].X,layout["sword"].X);
        Assert.True(layout["upgrade"].X > layout["sword"].X);
        Assert.Equal(layout["bar"].X,layout["other"].X);
    }

    [Fact]
    public void ManualRowsAreReservedAndScaledCardsHaveRoom()
    {
        var layout = TrailColumnLayout.Arrange([
            new("bar",null,50),new("pinned","bar",88,90),new("sword","bar",90),new("bow","bar",50)]);
        Assert.False(layout.ContainsKey("pinned"));
        Assert.True(layout["sword"].Y>=178+TrailColumnLayout.Gap);
        Assert.True(layout["bow"].Y>=layout["sword"].Y+90+TrailColumnLayout.Gap);
    }

    [Fact]
    public void VeryDeepAndCyclicTreesRemainInTheColumn()
    {
        var nodes = Enumerable.Range(0,2400).Select(i=>new TrailColumnLayout.Card($"n{i}",i==0?null:$"n{i-1}",50)).ToList();
        nodes.Add(new("p","q",50));
        nodes.Add(new("q","p",50));
        nodes.Add(new("orphan","lost",50));
        var layout = TrailColumnLayout.Arrange(nodes);
        Assert.Equal(nodes.Count,layout.Count);
        Assert.True(layout.Values.Max(p=>p.X)-layout.Values.Min(p=>p.X) <= 72);
        Assert.Equal(nodes.Count,layout.Values.Select(p=>p.Y).Distinct().Count());
    }

    [Theory]
    [InlineData(880, null,278)]
    [InlineData(1080,null,324)]
    [InlineData(1600,null,400)]
    [InlineData(1920,null,480)]
    [InlineData(3840,null,560)]
    [InlineData(1600,580f,580)]
    [InlineData(1600,232f,232)]
    [InlineData(880,580f,278)]
    public void WidthReservesRoomForTheMainArticle(float panel,float? choice,float width)
        => Assert.Equal(width,TrailColumnLayout.Width(panel,choice));
}
