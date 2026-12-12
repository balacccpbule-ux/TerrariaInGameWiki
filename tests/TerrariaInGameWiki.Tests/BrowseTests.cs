using Xunit;

namespace TerrariaInGameWiki.Tests;

public class BrowseTests
{
    private static WikiEntry Page(string title, WikiEntryKind kind=WikiEntryKind.Item) =>
        new() { Id=title, Title=title, Kind=kind };

    [Fact]
    public void EmptyAndEqualScoreQueriesUseFullPinyinWithNonLettersLast()
    {
        var pin=new Pinyin(new StringReader("阿\ta\n安\tan\n泰\ttai\n拉\tla\n刃\tren\n鸭\tya\n锭\tding\n"));
        string[] titles=["鸭","9号","泰拉刃","~A","Beta","安","阿锭","Zulu"];
        var entries=titles.Select(t=>Page(t) with {Aliases=["共同"]}).Reverse();
        var search=new WikiSearchEngine(entries,pin);
        string[] expected=["阿锭","安","Beta","泰拉刃","鸭","Zulu","9号","~A"];
        Assert.Equal(expected,search.Search("  ").Select(h=>h.Title));
        var browse=search.Browse("",WikiBrowseCategory.Items);
        Assert.Equal(expected,browse.Select(h=>h.Title));
        Assert.Equal("AABTYZ##",new string(browse.Select(h=>h.InitialLetter).ToArray()));
        Assert.Equal(expected,search.Search("共同").Select(h=>h.Title));
        Assert.Equal('X',pin.InitialLetter("血肉墙"));
        Assert.Equal('#',pin.InitialLetter(""));
        Assert.Empty(search.Browse("??",WikiBrowseCategory.All));
    }

    private static WikiEntry Item(string title,WikiItemCategory category,string source="Terraria")
    {
        var info=new ItemRuntimeInfo(10,source,0,"",0,0,0,0,0,0,[],[],[],[],null,[]){Category=category};
        return Page(title) with {SourceMod=source,RuntimeData=new(Item:info)};
    }

    [Fact]
    public void FlatCategoriesRetainAllItemsAndFilterBeforeTakingLimit()
    {
        WikiEntry[] entries=[Item("Axe",WikiItemCategory.Tool),Item("Blade",WikiItemCategory.Weapon),
            Item("Cutlass",WikiItemCategory.Weapon,"ModX"),Item("Helmet",WikiItemCategory.Equipment),
            Item("Ring",WikiItemCategory.Equipment),Item("Potion",WikiItemCategory.Consumable),
            Item("Metal",WikiItemCategory.Material),Page("翅膀",WikiEntryKind.Other),Page("耀斑盔甲",WikiEntryKind.Guide),
            Page("指南:盔甲进程",WikiEntryKind.Guide),Page("Eye",WikiEntryKind.Boss),Page("Nurse",WikiEntryKind.Npc),
            Page("Snow",WikiEntryKind.Biome),Page("Moon",WikiEntryKind.Event),Page("Regen",WikiEntryKind.Buff),
            Page("Rain",WikiEntryKind.Mechanic),Page("Workbench",WikiEntryKind.Tile)];
        bool enabled=true;
        var search=new WikiSearchEngine(entries,new Pinyin(new StringReader("")),()=>enabled);
        string[] Titles(WikiBrowseCategory category)=>search.Browse("",category).Select(h=>h.Title).ToArray();
        Assert.Equal(entries.Length,Titles(WikiBrowseCategory.All).Length);
        Assert.Equal(7,Titles(WikiBrowseCategory.Items).Length);
        Assert.Equal(new[]{"Blade","Cutlass"},Titles(WikiBrowseCategory.Weapons));
        Assert.Equal(new[]{"Helmet","Ring","翅膀","耀斑盔甲"}.Order(),Titles(WikiBrowseCategory.Equipment).Order());
        Assert.Single(Titles(WikiBrowseCategory.Bosses),"Eye");
        Assert.Single(Titles(WikiBrowseCategory.Npcs),"Nurse");
        foreach(var world in new[]{"Snow","Moon","Regen","Rain","Workbench"}) Assert.Contains(world,Titles(WikiBrowseCategory.WorldAndMechanics));
        Assert.Equal("Cutlass",Assert.Single(search.Browse("",WikiBrowseCategory.Weapons,"modx",1)).Title);
        enabled=false;
        Assert.Single(search.Browse("",WikiBrowseCategory.Weapons));
        Assert.Empty(search.Browse("Cutlass",WikiBrowseCategory.Weapons,"ModX"));
    }
}
