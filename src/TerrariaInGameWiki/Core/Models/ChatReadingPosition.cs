namespace TerrariaInGameWiki;

// Keep a message and its local offset as the reading anchor across reflow.
internal readonly record struct ChatReadingPosition(bool Follow,int Message,float Offset,float Fallback)
{
    internal static ChatReadingPosition Capture(IReadOnlyList<(int Message,float Top)> rows,float position,
        bool atEnd,bool jump,bool keepReading,float fallback)
    {
        if(jump || rows.Count==0 && fallback<0 || rows.Count>0 && atEnd && !keepReading)
            return new(true,-1,0,0);
        if(rows.Count==0)return new(false,-1,0,Math.Max(0,fallback));
        var anchor=rows.LastOrDefault(row=>row.Top<=position,rows[0]);
        return new(false,anchor.Message,Math.Max(0,position-anchor.Top),position);
    }

    internal float Restore(IReadOnlyList<(int Message,float Top)> rows,float contentHeight)
    {
        if(Follow)return contentHeight;
        for(int i=0;i<rows.Count;i++)
        {
            if(rows[i].Message!=Message)continue;
            float end=i+1<rows.Count?rows[i+1].Top:contentHeight;
            return Math.Clamp(rows[i].Top+Offset,rows[i].Top,Math.Max(rows[i].Top,end-1));
        }
        return Message>=0?0:Fallback;
    }
}
