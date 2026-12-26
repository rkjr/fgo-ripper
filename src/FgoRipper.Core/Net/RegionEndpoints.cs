namespace FgoRipper.Core.Net;

/// <summary>Hosts and capabilities for one server region.</summary>
internal sealed class RegionEndpoints
{
    private const string Platform = "Android";

    public required string GamedataHost { get; init; }

    public required Uri StorageBase { get; init; }

    /// <summary>
    /// Whether a stale-version request returns the current version in the failure detail.
    /// </summary>
    public required bool RevealsVersion { get; init; }

    /// <summary>Gamedata envelope for a specific client version.</summary>
    public Uri Gamedata(string appVersion)
        => new($"{GamedataHost}/gamedata/top?appVer={Uri.EscapeDataString(appVersion)}");

    /// <summary>
    /// The release manifest. <paramref name="folderName"/> comes from the gamedata
    /// response and already ends with a slash.
    /// </summary>
    public Uri AssetStorage(string folderName)
        => new($"{StorageBase}{folderName}{Platform}/AssetStorage.txt");

    /// <summary>A single downloadable file within the release folder.</summary>
    public Uri Bundle(string folderName, string cdnFileName)
        => new($"{StorageBase}{folderName}{Platform}/{cdnFileName}");

    public static RegionEndpoints For(FgoRegion region) => region switch
    {
        FgoRegion.Jp => new RegionEndpoints
        {
            GamedataHost = "https://game.fate-go.jp",
            StorageBase = new Uri("https://cdn.data.fate-go.jp/AssetStorages/"),
            RevealsVersion = true,
        },

        FgoRegion.Na => new RegionEndpoints
        {
            // The failure detail does not name the current version, so callers must pass --app-ver.
            GamedataHost = "https://game.fate-go.us",
            StorageBase = new Uri("https://cdn.data.fate-go.jp/AssetStorages/"),
            RevealsVersion = false,
        },

        FgoRegion.Cn => throw new FgoException(
            "the CN server is not supported: it is operated separately and its endpoints " +
            "are not publicly resolvable."),

        _ => throw new ArgumentOutOfRangeException(nameof(region), region, "unknown region."),
    };
}
