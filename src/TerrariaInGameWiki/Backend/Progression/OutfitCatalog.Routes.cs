namespace TerrariaInGameWiki;

internal static partial class OutfitCatalog
{
    internal const string Cal="CalamityMod", ThoriumId="ThoriumMod", Souls="FargowiltasSouls", SpiritId="SpiritMod";
    internal static readonly (string Id,string Title)[] Sources=[
        (Cal,"灾厄"),(Souls,"法狗之魂"),(ThoriumId,"瑟银"),(SpiritId,"魂灵"),("Terraria","原版")];
    internal static readonly (string Mod,string Role,string Label)[] ExtraRoles=[
        (Cal,"Rogue","盗贼"),(ThoriumId,"Bard","吟游诗人"),(ThoriumId,"Healer","治疗师"),(ThoriumId,"Thrower","投手")];
    internal static (string Id,string Title)[] LoadedSources(bool allowMods,Func<string,bool> loaded)=>
        Sources.Where(x=>x.Id=="Terraria" || allowMods && loaded(x.Id)).ToArray();

    internal static bool SpecialRole(string role)=>ExtraRoles.Any(x=>x.Role==role);
    internal static string? HeldRole(string? mod,string damage)
    {
        if(mod==ThoriumId)
        {
            if(damage.StartsWith("Healer",StringComparison.Ordinal))return "Healer";
            if(damage.StartsWith("Bard",StringComparison.Ordinal))return "Bard";
            if(damage.StartsWith("Throwing",StringComparison.Ordinal))return "Thrower";
        }
        return damage.Contains("Rogue",StringComparison.OrdinalIgnoreCase)?"Rogue":null;
    }

    internal static OutfitPreset ForSource(string source,WorldProgressSnapshot world,string role,
        Func<string,bool> downed,bool expert)
    {
        if(SpecialRole(role) && !ExtraRoles.Any(x=>x.Mod==source && x.Role==role))
            throw new ArgumentException("职业与方案不匹配",nameof(role));
        return source switch {
            Cal=>Calamity(world,role,downed,expert),
            ThoriumId=>Thorium(world,role,downed,expert),
            Souls=>Fargo(world,role,downed,expert),
            SpiritId=>Spirit(world,role,expert),
            "Terraria"=>Standard(world,role,false,downed,expert),
            _=>throw new ArgumentOutOfRangeException(nameof(source))
        };
    }

    // Group order in OutfitCatalog.Standard (the armor triplet is one group).
    private const int MainHand=0, Reserve=1, Boots=3, Flight=4, Focus=5, Defense=6, Utility=7;

    // A route edits a fresh vanilla set. Only general movement and utility slots
    // carry over to non-vanilla classes. All item names belong to the selected mod.
    private sealed class Route
    {
        private readonly OutfitPreset basis;
        private readonly string mod,role;
        private readonly bool special;
        internal readonly int Job;
        internal Route(string mod,WorldProgressSnapshot world,string role,bool expert)
        {
            this.mod=mod;this.role=role;special=SpecialRole(role);
            string fallback=special?"Mixed":role;
            Job=fallback=="Mixed"?0:(int)Enum.Parse<PlayerClassRole>(fallback);
            basis=Standard(world,fallback,false,_=>false,expert);
        }
        internal void Gear(int group,string names,bool keep=true)
        {
            var previous=basis.Groups[group];
            var keys=names.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(n=>mod+"/"+n);
            if(keep && !(special && group is MainHand or Reserve or Focus or Utility))
                keys=keys.Concat(previous.Options.Select(a=>a[0]));
            basis.Groups[group]=OutfitPreset.Single(previous.Slot,keys.Distinct().ToArray());
        }
        internal void Set(string set,bool keep=true)
        {
            var prior=basis.Groups[2];
            var added=set.Split('|').Select(a=>a.Split(' ',StringSplitOptions.RemoveEmptyEntries)
                .Select(n=>mod+"/"+n).ToArray());
            if(keep && !special)added=added.Concat(prior.Options);
            basis.Groups[2]=new(OutfitSlot.Head,added.ToArray());
        }
        internal void Hallow(string hat)=>basis.Groups[2]=new(OutfitSlot.Head,
            [[mod+"/"+hat,"Terraria/HallowedPlateMail","Terraria/HallowedGreaves"],..basis.Groups[2].Options]);
        internal OutfitPreset SingleAccessory(string name,string advice)=>Done(name,advice) with
            {Groups=[basis.Groups[MainHand],basis.Groups[Reserve],basis.Groups[2],basis.Groups[Focus]]};
        internal OutfitPreset Done(string name,string advice)=>basis with {Mod=mod,Role=role,Name=name,Advice=advice};
    }
}
