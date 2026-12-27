using Xunit;

namespace TerrariaInGameWiki.Tests;

public partial class TodoPlannerTests
{
    private static WorkstationStorage TestBags(bool enabled,bool favorite)
    {
        var bags=new CarriedStock();
        bags.Add(CarriedStock.MainBag,3,7,true);
        bags.Add(CarriedStock.BigBag,3,23,enabled);
        bags.Add(CarriedStock.Satchel,3,40,!favorite);
        bags.Add(CarriedStock.Satchel,3,1,!favorite);
        return WorkstationStorage.Unavailable with{Scope=ChestCoverage.Complete,Carried=bags,Backpack=bags.Totals,
            PersonalAtCapture=new Dictionary<int,int>{{3,80}},TablePhysical=new Dictionary<int,int>{{3,4}}};
    }

    [Theory]
    [InlineData(false,false,48)]
    [InlineData(true,false,71)]
    [InlineData(true,true,30)]
    [InlineData(false,true,7)]
    public void OwnedIsIndependentOfMaterialParticipation(bool enabled,bool favorite,int expected)
    {
        var w=TestBags(enabled,favorite);
        Assert.Equal(71,w.Backpack![3]);Assert.Equal(7,w.Carried!.InventoryOnly(3));
        Assert.Equal(expected,w.Carried.Available(3));
        Assert.Equal(41,w.Carried.Sources(3)![CarriedStock.Satchel].Owned);
        string details=w.Describe(3);
        Assert.Contains("主背包 ×7",details);Assert.Contains("随身仓 ×5",details);
        Assert.Contains("转化桌实物 ×4",details);Assert.Contains("大背包 ×23",details);Assert.Contains("万象行囊 ×41",details);
        Assert.True(w.SameOrigins(TestBags(enabled,favorite)));
        Assert.False(w.SameOrigins(TestBags(!enabled,favorite)));
        Assert.False(w.SameOrigins(TestBags(enabled,!favorite)));
    }

    [Fact] public void UnknownEligibilityIsNotZeroAndLargeStacksNeverWrap()
    {
        var bags=new CarriedStock();
        bags.Add(CarriedStock.MainBag,3,7,true);
        bags.Add("ThirdPartyBag",3,int.MaxValue,null);
        bags.Add("ThirdPartyBag",3,100,null);
        bags.Add("ThirdPartyBag",4,-1,true);
        Assert.Equal(7,bags.InventoryOnly(3));
        Assert.Equal(int.MaxValue,bags.Totals[3]);
        Assert.Null(bags.Available(3));
        Assert.False(bags.HasExtra(4));
    }

    [Fact] public async Task CountsInSpecificBagDoNotIncludeBanksOrOtherBags()
    {
        using var ai=Assistant((_,_)=>throw new Exception("Local counts must not contact an endpoint"));
        ai.Agent.GetBackpack=()=>[new(1,3,"木材",7),
            new(0,3,"木材",23){Source=CarriedStock.BigBag,Offered=false},
            new(0,3,"木材",41){Source=CarriedStock.Satchel,Offered=true}];
        slots.Add((3,999));
        foreach(var (bag,qty) in new[]{("背包",71),("大背包",23),("万象行囊",41),("万象背包",41),("主背包",7)}){
            var answer=await ai.ChatAsync(Settings with {AiEnabled=true},"我的"+bag+"里有多少木材？",AiChatMode.MinimalL);
            Assert.True(answer.Success,answer.ErrorMessage);
            Assert.Contains($"合计 {qty} 个",answer.AssistantText);
            Assert.DoesNotContain("999",answer.AssistantText);
        }
    }
}
