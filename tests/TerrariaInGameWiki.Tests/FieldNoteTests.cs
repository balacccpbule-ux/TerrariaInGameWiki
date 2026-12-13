using Xunit;
namespace TerrariaInGameWiki.Tests;

public class FieldNoteTests
{
    [Theory]
    [InlineData(59,10)]
    [InlineData(50,10)]
    [InlineData(10,0)]
    [InlineData(0,-1)]
    public void NotePrefersBackpackOverHotbar(int size,int expected)=>
        Assert.Equal(expected,FieldNoteDelivery.FindSlot(size,_=>true));

    [Fact]
    public void FullBackpackDefersUntilAnOrdinarySlotIsFree()
    {
        var occupied=Enumerable.Range(0,50).ToHashSet();
        int Find()=>FieldNoteDelivery.FindSlot(59,i=>!occupied.Contains(i));
        Assert.Equal(-1,Find());
        occupied.Remove(8);
        Assert.Equal(8,Find());
        occupied.Remove(49);
        Assert.Equal(49,Find());
    }
}
