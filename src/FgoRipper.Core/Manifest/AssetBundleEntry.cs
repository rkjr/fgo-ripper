namespace FgoRipper.Core.Manifest;

/// <summary>One line of the asset manifest: a single downloadable file.</summary>
public sealed record AssetBundleEntry
{
    /// <summary>Manifest path, for example <c>NoblePhantasm/704000</c>.</summary>
    public required string Path { get; init; }

    /// <summary>Size on the CDN in bytes, as reported by the manifest.</summary>
    public required long Size { get; init; }

    /// <summary>CRC-32 of the served file, as reported by the manifest.</summary>
    public required uint Crc32 { get; init; }

    /// <summary>
    /// Key type for bundles not wrapped with the release-wide key. Looks up an entry
    /// in the gamedata key map (<c>GamedataSnapshot.BundleKeys</c>).
    /// </summary>
    public string? KeyType { get; init; }

    /// <summary>Classifies the entry from its path prefix.</summary>
    public AssetKind Kind
    {
        get
        {
            if (Path.StartsWith("Audio", StringComparison.Ordinal))
            {
                return AssetKind.Audio;
            }

            return Path.StartsWith("Movie", StringComparison.Ordinal) ? AssetKind.Movie : AssetKind.Bundle;
        }
    }

    /// <summary>Last path segment; selectors match leaf ids against this value.</summary>
    public string LeafName
    {
        get
        {
            var separator = Path.LastIndexOf('/', StringComparison.Ordinal);
            return separator < 0 ? Path : Path[(separator + 1)..];
        }
    }

    /// <summary>File name to request from the CDN.</summary>
    public string CdnFileName => Kind == AssetKind.Bundle
        ? BundleNaming.ForBundle(Path)
        : BundleNaming.ForStreamedMedia(Path);

    public override string ToString() => $"{Path} ({Size} bytes)";
}
