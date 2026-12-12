namespace TerrariaInGameWiki;

internal static class WikiKeyboardDefaults
{
    internal const string Toggle = "K";
    internal const string Inspect = "I";
    internal const string QuickSearch = "L";

    internal static bool ApplyForProfile(Dictionary<string,List<string>> keyboard,string toggle,string inspect,string quick,bool legacyInitialized)
    {
        bool changed=!legacyInitialized && Apply(keyboard,toggle,inspect);
        return AssignIfFree(keyboard,quick,QuickSearch) || changed;
    }

    internal static string? Conflict(Dictionary<string,List<string>> keyboard,string action,string key)
    {
        foreach(var (other,bindings) in keyboard)
            if(other!=action && bindings.Contains(key,StringComparer.OrdinalIgnoreCase))return other;
        return null;
    }

    internal static bool TrySave(Dictionary<string,List<string>> keyboard,string action,string? key,
        Func<bool> save,out string? conflict)
    {
        conflict=null;
        if(!keyboard.TryGetValue(action,out var original))return false;
        if(key!=null && (conflict=Conflict(keyboard,action,key))!=null)return false;
        var replacement=key==null?new List<string>():[key];
        if(original.SequenceEqual(replacement))return true;
        keyboard[action]=replacement;
        bool saved=false;
        try
        {
            saved=save();
            return saved;
        }
        finally
        {
            if(!saved)keyboard[action]=original;
        }
    }

    private static bool AssignIfFree(Dictionary<string,List<string>> keyboard,string action,string key)
    {
        if(keyboard[action].Count!=0 || keyboard.Values.Any(keys=>keys.Contains(key))) return false;
        keyboard[action].Add(key);
        return true;
    }

    internal static bool Apply(Dictionary<string,List<string>> keyboard, string toggle, string inspect)
    {
        var inspectKeys = keyboard[inspect];
        bool changed = false;
        if (inspectKeys.SequenceEqual(["H"]) && keyboard.TryGetValue("QuickHeal", out var heal) && heal.Contains("H"))
        {
            inspectKeys.Clear();
            changed = true;
        }
        changed |= AssignIfFree(keyboard,toggle, Toggle);
        changed |= AssignIfFree(keyboard,inspect, Inspect);
        return changed;
    }
}
