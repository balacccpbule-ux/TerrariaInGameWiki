namespace TerrariaInGameWiki;

public enum OnlineLookupStatus { Success, AlreadyHasContent, Disabled, UnsupportedMod, NotFound, NetworkOrRateLimited }
public sealed record OnlineLookupResult(OnlineLookupStatus Status, WikiEntry? Entry, string Message)
{
    internal bool FromCache {get;init;}
    internal bool FallbackPreserved {get;init;}
}
