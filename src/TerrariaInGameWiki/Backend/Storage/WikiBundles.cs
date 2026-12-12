using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TerrariaInGameWiki;

public static class WikiBundles
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static WikiBundleFile Read(Stream stream, bool gzip = false)
    {
        using var unpacked = gzip ? new GZipStream(stream, CompressionMode.Decompress, leaveOpen:true) : null;
        var bundle = JsonSerializer.Deserialize<WikiBundleFile>(unpacked ?? stream, Json);
        if (bundle is null || bundle.SchemaVersion != 1 || bundle.Entries is null)
            throw new InvalidDataException("Unsupported Wiki bundle or missing entries.");
        if (bundle.Entries.Any(e => string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Title)))
            throw new InvalidDataException("Every Wiki entry needs an ID and title.");
        return bundle;
    }
}
