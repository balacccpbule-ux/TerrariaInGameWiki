namespace TerrariaInGameWiki;

public enum KeywordAction { Preview, Place, Encyclopedia }

public static class WikiInteraction
{
    // Hotbar slots animate independently. Width is rounded down before the four-pixel gap.
    internal static int HotbarSlot(int screenX, int screenY, float uiScale,
        ReadOnlySpan<float> scales, int width, int height)
    {
        if (uiScale <= 0 || width <= 0 || height <= 0) return -1;
        int x = (int)(screenX / uiScale), y = (int)(screenY / uiScale);
        int left = 20;
        for (int slot = 0; slot < Math.Min(10, scales.Length); slot++)
        {
            float scale = scales[slot];
            int top = (int)(20 + 22 * (1 - scale));
            int right = left + (int)(width * scale);
            if (x < left) break;
            if (scale > 0 && x <= right && y >= top && y <= top + (int)(height * scale))
                return slot;
            left = right + 4;
        }
        return -1;
    }

    public static KeywordAction Keyword(bool planner,bool shift)=>shift?KeywordAction.Encyclopedia:
        planner?KeywordAction.Place:KeywordAction.Preview;

    public static string KeyLabel(IEnumerable<string>? keys)
    {
        var labels=(keys??[]).Where(k=>!string.IsNullOrWhiteSpace(k)).Distinct().ToArray();
        return labels.Length==0?"未绑定":string.Join(" / ",labels);
    }

    public static HashSet<string> Upstream(PlannerBoard board,string nodeId)
    {
        var children=board.Edges.Where(e=>e.Style==PlannerEdgeStyle.Arrow).ToLookup(e=>e.ToNodeId,e=>e.FromNodeId);
        var visited=new HashSet<string>();var pending=new Stack<string>();pending.Push(nodeId);
        while(pending.TryPop(out var id))if(visited.Add(id))foreach(var child in children[id])pending.Push(child);
        return visited;
    }
}

internal sealed class WikiInputFilter
{
    private readonly HashSet<string> held=[];
    public void Clear()=>held.Clear();
    public void Apply(Dictionary<string,bool> current,Dictionary<string,bool> pressed,
        Dictionary<string,bool> released,Dictionary<string,bool> old,bool shield,bool typing)
    {
        if(!shield && !typing && held.Count==0)return;
        foreach(var key in current.Keys)
        {
            bool down=current[key];
            if(!down && !pressed.GetValueOrDefault(key) && !released.GetValueOrDefault(key) && !held.Contains(key))continue;
            bool foreign=key.Contains('/') && !key.StartsWith("TerrariaInGameWiki/",StringComparison.Ordinal);
            bool pointer=key is "MouseLeft" or "MouseRight" or "SmartInteract";
            bool block=held.Contains(key) || (pointer ? shield : typing || (shield && foreign));
            if(!block)continue;
            if(down)held.Add(key);else held.Remove(key);
            current[key]=false;pressed[key]=false;released[key]=false;old[key]=false;
        }
    }
}

internal sealed class WikiPointerShield
{
    public bool Active { get; private set; }
    public bool Captured { get; private set; }

    public void Clear()
    {
        Active = false;
        Captured = false;
    }

    public bool Update(bool hit, bool pressed)
    {
        Active = hit || Captured;
        Captured = pressed && Active;
        return Active;
    }

    public bool ShouldGuardLayer(string? layerName, bool inGameMenu, bool hitNow) =>
        IsGuardedVanillaLayer(layerName) && !inGameMenu && (Active || hitNow);

    // tML draws world NPC and item names after the cursor, separately from inventory tooltips.
    internal static bool IsWorldTooltipLayer(string name)=>name is "Vanilla: Mouse Text" or "Vanilla: Mouse Over";
    internal static bool VisibleInFullscreen(string? name) => name is "Vanilla: Cursor" or
        "TerrariaInGameWiki: Main Panel" or "TerrariaInGameWiki: Quick Search" or
        "TerrariaInGameWiki: AI Planner" or "TerrariaInGameWiki: Activity and Tooltip" or
        "TerrariaInGameWiki: Text Input" or "TerrariaInGameWiki: Field Note" or
        "TerrariaInGameWiki: Translation";

    public static bool IsGuardedVanillaLayer(string? layerName) => layerName is
        "Vanilla: Inventory" or
        "Vanilla: Hotbar" or
        "Vanilla: Builder Accessories Bar" or
        "Vanilla: Info Accessories Bar" or
        "Vanilla: Radial Hotbars" or
        "Vanilla: Settings Button" or
        "Vanilla: Map / Minimap" or
        "Vanilla: NPC / Sign Dialog" or
        "Vanilla: Hair Window" or
        "Vanilla: Dresser Window";
}
