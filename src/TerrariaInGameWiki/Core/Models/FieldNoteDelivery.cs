namespace TerrariaInGameWiki;

internal static class FieldNoteDelivery
{
    // Prefer an ordinary backpack slot. Never overwrite coins, ammo or the mouse slot.
    internal static int FindSlot(int length,Func<int,bool> empty)
    {
        int limit=Math.Min(length,50);
        for(int i=10;i<limit;i++)if(empty(i))return i;
        for(int i=0;i<Math.Min(10,limit);i++)if(empty(i))return i;
        return -1;
    }
}
