using System.Text.Json;
using System.Text.RegularExpressions;
using FgoRipper.Core.Crypto;
using FgoRipper.Core.Net;
using FgoRipper.Core.Serialization;

namespace FgoRipper.Core.Gamedata;

/// <summary>Talks to the gamedata endpoint and unwraps what it returns.</summary>
internal sealed partial class GamedataClient
{
    private readonly HttpClient _http;
    private readonly RegionEndpoints _endpoints;

    public GamedataClient(HttpClient http, RegionEndpoints endpoints)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _endpoints = endpoints ?? throw new ArgumentNullException(nameof(endpoints));
    }

    /// <summary>Reads the current client version from the server's rejection of a stale request.</summary>
    /// <remarks>
    /// The endpoint has no version-discovery call, so this requests <c>appVer=0.0</c>.
    /// The server's failure detail names the current version.
    /// </remarks>
    public async Task<string> GetCurrentAppVersionAsync(CancellationToken cancellationToken = default)
    {
        var body = await _http.GetStringAsync(_endpoints.Gamedata("0.0"), cancellationToken)
            .ConfigureAwait(false);

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("response", out var responses)
            || responses.ValueKind != JsonValueKind.Array)
        {
            throw new FgoFormatException("gamedata probe returned no response array.");
        }

        foreach (var entry in responses.EnumerateArray())
        {
            if (!entry.TryGetProperty("fail", out var fail) || !fail.TryGetProperty("detail", out var detail))
            {
                continue;
            }

            var text = detail.GetString();
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            var match = AppVersionPattern.Match(text);
            if (match.Success)
            {
                return match.Value;
            }
        }

        throw new FgoFormatException("could not read the current app version from the gamedata probe.");
    }

    /// <summary>Downloads and unwraps the gamedata envelope for one release.</summary>
    public async Task<GamedataSnapshot> FetchAsync(
        string appVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appVersion);

        var body = await _http.GetStringAsync(_endpoints.Gamedata(appVersion), cancellationToken)
            .ConfigureAwait(false);

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("response", out var responses)
            || responses.ValueKind != JsonValueKind.Array
            || responses.GetArrayLength() == 0)
        {
            throw new FgoFormatException("gamedata response contained no entries.");
        }

        var entry = responses[0];
        var resCode = entry.TryGetProperty("resCode", out var code) ? code.GetString() : null;

        if (!string.Equals(resCode, "00", StringComparison.Ordinal))
        {
            var detail = entry.TryGetProperty("fail", out var fail) && fail.TryGetProperty("detail", out var value)
                ? value.GetString()
                : null;

            throw new FgoServerException(
                $"gamedata request for appVer {appVersion} was rejected: {detail ?? "no detail provided"}");
        }

        if (!entry.TryGetProperty("success", out var success))
        {
            throw new FgoFormatException("gamedata response had no success payload.");
        }

        var bundleMap = ReadBundleConfig(success);
        var keys = ReadBundleKeys(success);

        return new GamedataSnapshot(
            FolderName: RequireString(bundleMap, "folderName"),
            AnimalName: RequireString(bundleMap, "animalName"),
            ZooName: RequireString(bundleMap, "zooName"),
            DataVersion: OptionalInt(success, "dataVer"),
            UpdatedAt: OptionalUnixTimestamp(success, "dateVer"),
            BundleKeys: keys);
    }

    private static Dictionary<string, object?> ReadBundleConfig(JsonElement success)
    {
        var payload = OptionalString(success, "assetbundle")
            ?? throw new FgoFormatException("gamedata response had no 'assetbundle' field.");

        var plain = ApiFieldCipher.Decrypt(payload, KnownKeyMaterial.AssetBundle);

        return MsgPack.ReadDocument(plain) as Dictionary<string, object?>
            ?? throw new FgoFormatException("'assetbundle' did not decode to a map.");
    }

    private static Dictionary<string, string> ReadBundleKeys(JsonElement success)
    {
        var payload = OptionalString(success, "assetbundleKey");
        if (payload is null)
        {
            // Releases without keyed bundles omit the field.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var plain = ApiFieldCipher.Decrypt(payload, KnownKeyMaterial.AssetBundle);

        if (MsgPack.ReadDocument(plain) is not List<object?> entries)
        {
            throw new FgoFormatException("'assetbundleKey' did not decode to an array.");
        }

        var keys = new Dictionary<string, string>(entries.Count, StringComparer.Ordinal);

        foreach (var item in entries)
        {
            if (item is not Dictionary<string, object?> map)
            {
                continue;
            }

            var id = OptionalString(map, "id");
            var decryptKey = OptionalString(map, "decryptKey");

            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(decryptKey))
            {
                keys[id] = decryptKey;
            }
        }

        return keys;
    }

    private static string RequireString(Dictionary<string, object?> map, string name)
        => OptionalString(map, name)
           ?? throw new FgoFormatException($"gamedata is missing the required '{name}' field.");

    private static string? OptionalString(Dictionary<string, object?> map, string name)
        => map.TryGetValue(name, out var value) && value is string text && text.Length > 0 ? text : null;

    private static string? OptionalString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? OptionalInt(JsonElement element, string name)
        => element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt32(out var number)
            ? number
            : null;

    /// <summary>Reads a field holding a Unix timestamp in seconds.</summary>
    private static DateTimeOffset? OptionalUnixTimestamp(JsonElement element, string name)
        => element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    /// <summary>First semantic version in a string; the gamedata probe reports it in prose.</summary>
    [GeneratedRegex("[0-9]+\\.[0-9]+\\.[0-9]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AppVersionPattern { get; }
}
