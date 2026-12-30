namespace TerrariaInGameWiki;

// Compact projection of the planner forest for a narrow reading column.
internal static class TrailColumnLayout
{
    internal readonly record struct Card(string Key, string? Parent, float Height, float? PinnedTop = null, float Before=0);
    internal readonly record struct Position(float X, float Y);
    internal const float Gap = 12f;

    internal static float Width(float panel, float? manual)
    {
        float limit = Math.Clamp(panel - 602f, 200f, 640f);
        return Math.Clamp(manual ?? Math.Clamp(MathF.Round(panel * .25f), 324f, 560f), 200f, limit);
    }

    // Iterative pre-order keeps a branch together even when it is extended later.
    // Manual cards reserve their rows, including the extra space needed when scaled up.
    internal static Dictionary<string,Position> Arrange(IReadOnlyList<Card> cards)=>Arrange(cards,out _);
    internal static Dictionary<string,Position> Arrange(IReadOnlyList<Card> cards,out List<int> productFirst)
    {
        var result = new Dictionary<string,Position>(cards.Count);
        var tree = PlannerLayout.Hierarchy(cards.Select(x=>x.Key).ToArray(),
            cards.Where(x=>x.Parent!=null).Select(x=>(x.Key,x.Parent!)));
        productFirst=tree.Order;
        var pins = cards.Where(x=>x.PinnedTop.HasValue).OrderBy(x=>x.PinnedTop).ToArray();
        int pin = 0;
        float y = 16;
        var stack = new Stack<(int Index,int Depth)>();
        foreach (int root in tree.Roots)
        {
            stack.Push((root,0));
            while (stack.TryPop(out var pair))
            {
                var (index,depth) = pair;
                var card=cards[index];
                if (!card.PinnedTop.HasValue)
                {
                    y+=card.Before;
                    while (pin < pins.Length && y + card.Height + Gap > pins[pin].PinnedTop!.Value)
                    {
                        var p = pins[pin++];
                        y = Math.Max(y,p.PinnedTop!.Value + p.Height + Gap);
                    }
                    result.Add(card.Key,new(36 + Math.Min(depth,4)*18,y));
                    y += card.Height + Gap;
                }
                var children=tree.Children[index];
                for(int j=children.Count-1;j>=0;j--)stack.Push((children[j],depth+1));
            }
        }
        return result;
    }
}
