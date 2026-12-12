namespace TerrariaInGameWiki;

/// <summary>
/// Lightweight bilingual helper (Simplified Chinese / English).
/// Follows Terraria's active game culture at runtime and defaults to Chinese
/// in headless unit tests unless explicitly overridden.
/// </summary>
internal static class WikiL10n
{
    internal static Func<bool>? IsChineseProvider { get; set; }

    internal static bool IsChinese => IsChineseProvider?.Invoke() ?? true;

    internal static string T(string zh, string en) => IsChinese ? zh : en;
}
