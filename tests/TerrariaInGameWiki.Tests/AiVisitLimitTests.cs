using Xunit;

namespace TerrariaInGameWiki.Tests;

public class AiVisitLimitTests
{
    [Fact] public void SecondEntryAsksOnceAndOptInCountsTheCurrentVisit()
    {
        var v=new AiVisitLimit();
        v.Observe(true,false,0);v.Observe(true,true,1);v.Observe(true,true,2);
        Assert.Equal(VisitScreen.Chat,v.Screen(2));Assert.Empty(v.Starts);
        v.Observe(true,false,3);v.Observe(true,true,4);
        Assert.Equal(VisitScreen.Invitation,v.Screen(4));Assert.True(v.CanUse);
        v.Choose(true,4);Assert.Equal(new long[]{4},v.Starts);
        v.Choose(true,5);Assert.Single(v.Starts);
        v.Choose(false,6);v.Observe(false,false,7);v.Observe(true,true,8);
        Assert.Equal(VisitScreen.Chat,v.Screen(8));Assert.Empty(v.Starts);
    }

    [Fact] public void ShortReopensShareFirstWindowAndAnUnclosedWikiOutlivesIt()
    {
        var v=new AiVisitLimit();v.Choose(true,0);
        v.Observe(true,true,1000);v.Observe(false,false,1050);v.Observe(true,true,1299);
        v.Observe(true,false,1500);v.Observe(true,true,1550);
        Assert.Single(v.Starts);Assert.True(v.CanUse);
        v.Observe(false,false,1551);v.Observe(true,true,1552);Assert.Equal(new long[]{1000,1552},v.Starts);
        v.Observe(false,false,1900);v.Observe(true,true,1901);
        Assert.Equal(VisitScreen.Waiting,v.Screen(1901));Assert.False(v.TryEnter(2799));
        Assert.Equal(VisitScreen.CanReopen,v.Screen(2800));Assert.False(v.CanUse);
        Assert.True(v.TryEnter(2800));Assert.Equal(3352,v.NextOpening(2801));
    }

    [Fact] public void RestartPreservesWindowAndQuotaButEndsContinuousAccess()
    {
        var v=new AiVisitLimit();v.Configure(30,1,5);v.Choose(true,0);v.Observe(true,true,100);
        AiVisitLimit Reload(){var other=new AiVisitLimit();other.Restore(v.Choice,v.Openings,v.Period,v.Allowance,v.Window,v.Starts,v.WindowStart);return other;}
        var a=Reload();a.Observe(true,true,399);Assert.True(a.CanUse);Assert.Single(a.Starts);
        var b=Reload();b.Observe(true,true,400);Assert.False(b.CanUse);Assert.Equal(1900,b.NextOpening(401));
        b.Configure(1,2,0);Assert.True(b.TryEnter(401));Assert.Equal(1,v.Allowance);
    }
}
