namespace FgoRipper.Core.Gamedata;

/// <summary>
/// Everything needed to talk to one release, recovered from the gamedata envelope.
/// </summary>
/// <param name="FolderName">Release folder on the CDN, taken from the gamedata response.</param>
/// <param name="AnimalName">Stage key material; decrypts the manifest.</param>
/// <param name="ZooName">Base key material; decrypts bundles.</param>
/// <param name="DataVersion">Master data revision number.</param>
/// <param name="UpdatedAt">When the master data was published, when provided.</param>
/// <param name="BundleKeys">Per-type decryption keys, keyed by <c>AssetBundleEntry.KeyType</c>.</param>
public sealed record GamedataSnapshot(
    string FolderName,
    string AnimalName,
    string ZooName,
    int? DataVersion,
    DateTimeOffset? UpdatedAt,
    IReadOnlyDictionary<string, string> BundleKeys);
