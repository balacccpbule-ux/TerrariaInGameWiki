using Xunit;

namespace TerrariaInGameWiki.Tests;

public sealed class WikiButtonTests : IDisposable
{
    private readonly string directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"wiki-buttons-"+Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()=>Directory.Delete(directory,true);

    [Fact] public void NewInstallsShowEveryAvailableButtonAndLiteOnlyHasCoreTools()
    {
        var p=new ButtonProfiles(directory);
        p.Load();
        foreach(var button in Enum.GetValues<WikiButton>())Assert.True(p.Visible(false).HasFlag(button));
        Assert.Equal(WikiButton.Planner|WikiButton.BuildTree,p.Visible(true));
        Assert.False(p.Customized(true));Assert.False(p.Customized(false));
        Assert.Empty(Directory.GetFiles(directory));
    }

    [Fact] public void EachButtonCanBeHiddenWithoutChangingTheOtherLayout()
    {
        var p=new ButtonProfiles(directory);
        var all=p.Visible(false);
        foreach(var key in Enum.GetValues<WikiButton>().Where(x=>x!=WikiButton.None)){
            p.Change(false,key);
            Assert.Equal(all&~key,p.Visible(false));
            p.Change(false,key);
            Assert.Equal(all,p.Visible(false));
        }
        p.Change(false,WikiButton.FieldGuide);
        p.Change(true,WikiButton.StockDetails);
        p.Change(true,WikiButton.BuildTree);
        var restored=new ButtonProfiles(directory);restored.Load();
        Assert.Equal(WikiButton.Planner|WikiButton.StockDetails,restored.Visible(true));
        Assert.Equal(all&~WikiButton.FieldGuide,restored.Visible(false));
        restored.Change(true,WikiButton.None);
        var reset=new ButtonProfiles(directory);reset.Load();
        Assert.Equal(WikiButton.Planner|WikiButton.BuildTree,reset.Visible(true));
        Assert.Equal(all&~WikiButton.FieldGuide,reset.Visible(false));
    }

    [Fact] public void NotificationIsPerLocalProfileAcrossRestartsAndIndependentOfLayout()
    {
        int shown=0;var first=new ButtonProfiles(directory);
        first.NotifyOnce(()=>shown++);first.NotifyOnce(()=>shown++);
        first.Change(true,WikiButton.Compare);
        var again=new ButtonProfiles(directory);again.Load();
        again.NotifyOnce(()=>shown++);
        Assert.Equal(1,shown);
        Assert.True(again.Visible(true).HasFlag(WikiButton.Compare));
        new ButtonProfiles(Path.Combine(directory,"other")).NotifyOnce(()=>shown++);
        Assert.Equal(2,shown);
    }

    [Fact] public void FailedWriteLeavesDisplayedSelectionAlone()
    {
        string file=Path.Combine(directory,"unwritable");
        File.WriteAllText(file,"fixture");
        var p=new ButtonProfiles(file);
        Assert.ThrowsAny<IOException>(()=>p.Change(false,WikiButton.Planner));
        Assert.True(p.Visible(false).HasFlag(WikiButton.Planner));
        Assert.False(p.Customized(false));
    }
}
