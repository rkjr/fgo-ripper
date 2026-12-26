using System.Text.Json;
using System.Text.Json.Serialization;

namespace FgoRipper.Core.Gamedata;

/// <summary>
/// Caches the unwrapped gamedata for a release.
/// </summary>
/// <remarks>
/// Fetching gamedata requires downloading and decrypting the envelope. The snapshot
/// changes only when the client version changes, so it is cached per region and
/// version; repeat runs then fetch only the manifest.
/// </remarks>
internal sealed class GamedataCache
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Bumped whenever the cached shape changes, so an old file is ignored instead of
    /// silently producing half-populated snapshots.
    /// </summary>
    private const int SchemaVersion = 2;

    private readonly string _directory;

    public GamedataCache(string directory) => _directory = directory;

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "fgo-ripper",
        "cache");

    public bool TryLoad(FgoRegion region, string appVersion, out GamedataSnapshot snapshot)
    {
        snapshot = null!;
        var path = GetPath(region, appVersion);

        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var dto = JsonSerializer.Deserialize<CacheDto>(File.ReadAllBytes(path), SerializerOptions);
            if (dto is null || dto.Schema != SchemaVersion)
            {
                return false;
            }

            snapshot = new GamedataSnapshot(
                FolderName: dto.FolderName,
                AnimalName: dto.AnimalName,
                ZooName: dto.ZooName,
                DataVersion: dto.DataVersion,
                UpdatedAt: dto.UpdatedAt,
                BundleKeys: dto.BundleKeys ?? new Dictionary<string, string>(StringComparer.Ordinal));

            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt or unreadable cache is never fatal; fall back to the network.
            return false;
        }
    }

    public void Save(FgoRegion region, string appVersion, GamedataSnapshot snapshot)
    {
        var path = GetPath(region, appVersion);

        try
        {
            Directory.CreateDirectory(_directory);

            var dto = new CacheDto(
                SchemaVersion,
                snapshot.FolderName,
                snapshot.AnimalName,
                snapshot.ZooName,
                snapshot.DataVersion,
                snapshot.UpdatedAt,
                snapshot.BundleKeys.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));

            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(dto, SerializerOptions));

            // Write-then-rename so a killed run cannot leave a half-written cache entry.
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Caching is an optimisation; failing to persist it must not fail the run.
        }
    }

    private string GetPath(FgoRegion region, string appVersion)
        => Path.Combine(_directory, $"gamedata-{region.ToString().ToLowerInvariant()}-{appVersion}.json");

    private sealed record CacheDto(
        int Schema,
        string FolderName,
        string AnimalName,
        string ZooName,
        int? DataVersion,
        DateTimeOffset? UpdatedAt,
        Dictionary<string, string>? BundleKeys);
}
