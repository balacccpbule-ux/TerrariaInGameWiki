using Xunit;

namespace TerrariaInGameWiki.Tests;

public class KeyboardTests
{
    [Fact] public void ConfigChangesOnlyRequestedActionAndKeepsOtherProfilesAndBindings()
    {
        Dictionary<string,List<string>> keys=new(){["wiki"]=["K","Mouse4"],["inspect"]=["I"],["QuickHeal"]=["H"],["Other/Map"]=["M"]};
        int calls=0;
        bool Save(){calls++;return true;}
        Assert.False(WikiKeyboardDefaults.TrySave(keys,"wiki","H",Save,out var heal));
        Assert.Equal("QuickHeal",heal);
        Assert.False(WikiKeyboardDefaults.TrySave(keys,"wiki","I",Save,out var other));
        Assert.Equal("inspect",other);
        Assert.False(WikiKeyboardDefaults.TrySave(keys,"wiki","M",Save,out var mod));
        Assert.Equal("Other/Map",mod);Assert.Equal(0,calls);
        Assert.Equal(["K","Mouse4"],keys["wiki"]);
        Assert.True(WikiKeyboardDefaults.TrySave(keys,"wiki","F7",Save,out _));
        Assert.Equal(["F7"],keys["wiki"]);Assert.Equal(["H"],keys["QuickHeal"]);
        Assert.True(WikiKeyboardDefaults.TrySave(keys,"wiki",null,Save,out _));
        Assert.Empty(keys["wiki"]);
        Assert.True(WikiKeyboardDefaults.TrySave(keys,"wiki","K",Save,out _));
        Assert.Equal(["K"],keys["wiki"]);Assert.Equal(3,calls);
    }

    [Fact] public void FailedProfileSaveRestoresEveryOriginalKey()
    {
        Dictionary<string,List<string>> keys=new(){["wiki"]=["K","Mouse5"]};
        Assert.False(WikiKeyboardDefaults.TrySave(keys,"wiki","V",()=>false,out _));
        Assert.Equal(["K","Mouse5"],keys["wiki"]);
        Assert.Throws<IOException>(()=>WikiKeyboardDefaults.TrySave(keys,"wiki",null,()=>throw new IOException(),out _));
        Assert.Equal(["K","Mouse5"],keys["wiki"]);
    }

    [Theory]
    [InlineData("", "O")]
    [InlineData("U", "")]
    [InlineData("", "")]
    public void UpgradeAddsOnlyQuickSearch(string toggle,string inspect)
    {
        Dictionary<string,List<string>> keyboard=new() {
            ["toggle"]=toggle==""?[]:[toggle], ["inspect"]=inspect==""?[]:[inspect], ["quick"]=[], ["QuickHeal"]=["H"] };
        Assert.True(WikiKeyboardDefaults.ApplyForProfile(keyboard,"toggle","inspect","quick",true));
        Assert.Equal(["L"],keyboard["quick"]);
        Assert.Equal(toggle,string.Join("",keyboard["toggle"])); Assert.Equal(inspect,string.Join("",keyboard["inspect"]));
    }

    [Fact]
    public void FreshProfileInstallsAllThreeAndRespectsOccupiedL()
    {
        Dictionary<string,List<string>> keyboard=new() {["toggle"]=[],["inspect"]=[],["quick"]=[],["Other"]=["L"]};
        Assert.True(WikiKeyboardDefaults.ApplyForProfile(keyboard,"toggle","inspect","quick",false));
        Assert.Equal(["K"],keyboard["toggle"]); Assert.Equal(["I"],keyboard["inspect"]); Assert.Empty(keyboard["quick"]);
        keyboard["quick"].Add("P");
        Assert.False(WikiKeyboardDefaults.ApplyForProfile(keyboard,"toggle","inspect","quick",true));
        Assert.Equal(["P"],keyboard["quick"]);
    }
    [Theory]
    [InlineData("")]
    [InlineData("H")]
    public void InstallsWikiBindingsAndKeepsVanillaHeal(string previous)
    {
        Dictionary<string,List<string>> keyboard = new() {
            ["toggle"]=[], ["inspect"]=previous=="" ? [] : [previous], ["QuickHeal"]=["H"] };
        Assert.True(WikiKeyboardDefaults.Apply(keyboard,"toggle","inspect"));
        Assert.Equal(["K"],keyboard["toggle"]);
        Assert.Equal(["I"],keyboard["inspect"]);
        Assert.Equal(["H"],keyboard["QuickHeal"]);
        Assert.False(WikiKeyboardDefaults.Apply(keyboard,"toggle","inspect"));
    }

    [Fact]
    public void RespectsExistingBindingsAndOccupiedKeys()
    {
        Dictionary<string,List<string>> keyboard = new() {
            ["toggle"]=["U"], ["inspect"]=[], ["OtherAction"]=["I"], ["QuickHeal"]=["H"] };
        Assert.False(WikiKeyboardDefaults.Apply(keyboard,"toggle","inspect"));
        Assert.Equal(["U"],keyboard["toggle"]);
        Assert.Empty(keyboard["inspect"]);
        keyboard["inspect"].Add("O");
        Assert.False(WikiKeyboardDefaults.Apply(keyboard,"toggle","inspect"));
        Assert.Equal(["O"],keyboard["inspect"]);
    }
}
