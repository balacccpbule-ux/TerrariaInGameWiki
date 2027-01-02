using System.Text.Json;

namespace TerrariaInGameWiki;

public sealed class ModWikiRegistry
{
    private const string Community="terrariamods";
    private static readonly Dictionary<string,string> Prefixes=new(StringComparer.OrdinalIgnoreCase)
    {
        ["CatalystMod"]="Catalyst", ["CalamityHunt"]="Hunt of the Old God", ["HuntOfTheOldGod"]="Hunt of the Old God",
        ["NoxusBoss"]="Wrath of the Gods", ["SOTS"]="Secrets Of The Shadows", ["Spooky"]="Spooky Mod",
        ["SpookyMod"]="Spooky Mod", ["Aequus"]="Aequus", ["Consolaria"]="Consolaria", ["Remnants"]="Remnants",
        ["VitalityMod"]="Vitality Mod", ["HomewardJourney"]="Homeward Journey", ["ContinentOfJourney"]="Homeward Journey",
        ["Gensokyo"]="Gensokyo"
    };
    public static ModWikiRegistry BuiltIn { get; }=new(BuildRoutes());
    private readonly Dictionary<string,IReadOnlyList<string>> sites;

    private ModWikiRegistry(Dictionary<string,IReadOnlyList<string>> sites)=>this.sites=sites;
    private static Dictionary<string,IReadOnlyList<string>> BuildRoutes()
    {
        var result=new Dictionary<string,IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        void Register(string mods,params string[] paths)
        {
            var urls=Array.AsReadOnly(paths.Select(path=>{
                var parts=path.Split('/',2);
                return $"https://{parts[0]}.wiki.gg/{(parts.Length==2 ? parts[1]+"/" : "")}api.php";
            }).ToArray());
            foreach(var mod in mods.Split('|')) result.Add(mod,urls);
        }
        Register("Terraria","terraria/zh","terraria");
        Register("CalamityMod","calamitymod/zh","calamitymod");
        Register("InfernumMode","infernummod","calamitymod");
        Register("CalamityHunt|HuntOfTheOldGod",Community,"calamitymod");
        Register("ThoriumMod","thoriummod/zh","thoriummod");
        Register("Fargowiltas|FargowiltasSouls","fargosmods/zh","fargosmods");
        Register("SpiritMod|SpiritReforged","spiritmod");
        Register("Redemption|ModOfRedemption","modofredemption");
        Register("StarsAbove","starsabovemod");
        Register("CatalystMod|NoxusBoss|SOTS|Spooky|SpookyMod|Aequus|Consolaria|Remnants|VitalityMod|HomewardJourney|ContinentOfJourney|Gensokyo",Community);
        Register("CalamityFables","calamityfables");
        Register("StarlightRiver","starlightrivermod");
        Register("SacredTools|ShadowsOfAbaddon","shadowsofabaddon");
        return result;
    }

    // Original static API remains available to existing callers.
    public static IReadOnlyList<string> Endpoints(string mod)=>BuiltIn.GetEndpoints(mod);
    public IReadOnlyList<string> GetEndpoints(string mod)=>sites.TryGetValue(mod,out var endpoints)?endpoints:[];
    internal static string? Prefix(string mod,Uri api)
    {
        if(api.Host=="terrariamods.wiki.gg") return Prefixes.GetValueOrDefault(mod);
        return api.Host=="spiritmod.wiki.gg" && mod.Equals("SpiritReforged",StringComparison.OrdinalIgnoreCase) ? "Spirit Reforged" : null;
    }

    public static ModWikiRegistry Load(string path,Action<string>? warn=null)
    {
        if(!File.Exists(path)) return BuiltIn;
        try
        {
            using var stream=File.OpenRead(path);
            using var document=JsonDocument.Parse(stream);
            var routes=new Dictionary<string,IReadOnlyList<string>>(BuiltIn.sites,StringComparer.OrdinalIgnoreCase);
            foreach(var property in document.RootElement.EnumerateObject())
            {
                if(string.IsNullOrWhiteSpace(property.Name) || property.Value.ValueKind!=JsonValueKind.Array) continue;
                var custom=new List<string>();
                foreach(var value in property.Value.EnumerateArray())
                {
                    if(value.ValueKind!=JsonValueKind.String || !TryEndpoint(value.GetString(),out var endpoint)) continue;
                    custom.Add(endpoint);
                }
                if(custom.Count==0) continue;
                var mod=property.Name.Trim();
                routes[mod]=Array.AsReadOnly(custom.Concat(BuiltIn.GetEndpoints(mod)).Distinct(StringComparer.Ordinal).ToArray());
            }
            return new(routes);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            warn?.Invoke("自定义 Wiki 站点表读取失败，已使用内置站点。");
            return BuiltIn;
        }
    }

    private static bool TryEndpoint(string? text,out string endpoint)
    {
        endpoint="";
        if(!Uri.TryCreate(text,UriKind.Absolute,out var uri) || uri.Scheme!=Uri.UriSchemeHttps ||
           !uri.IsDefaultPort || uri.UserInfo.Length!=0 || uri.Query.Length!=0 || uri.Fragment.Length!=0 ||
           uri.HostNameType!=UriHostNameType.Dns || uri.IsLoopback) return false;
        var host=uri.IdnHost.TrimEnd('.');
        if(!host.Contains('.') || host.EndsWith(".localhost",StringComparison.OrdinalIgnoreCase) ||
           host.EndsWith(".local",StringComparison.OrdinalIgnoreCase) || host.EndsWith(".internal",StringComparison.OrdinalIgnoreCase))
            return false;
        if(uri.AbsolutePath.EndsWith("/api.php",StringComparison.Ordinal)) endpoint=uri.AbsoluteUri;
        else if(host.EndsWith(".wiki.gg",StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath=="/")
            endpoint=new Uri(uri,"api.php").AbsoluteUri;
        return endpoint.Length!=0;
    }
}
