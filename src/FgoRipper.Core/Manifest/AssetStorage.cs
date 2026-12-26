using System.Globalization;

namespace FgoRipper.Core.Manifest;

/// <summary>
/// The parsed, decrypted <c>AssetStorage.txt</c> manifest: every file the current
/// release can serve.
/// </summary>
/// <remarks>
/// The textual format is a version header followed by one CSV record per file:
/// <c>1,DATA0,&lt;size&gt;,&lt;crc32&gt;,&lt;path&gt;[,&lt;keyType&gt;]</c>. Records that do not match
/// that shape are skipped rather than treated as errors, because headers and trailer
/// lines vary across releases.
/// </remarks>
public sealed class AssetStorage
{
    private const int MinimumFieldCount = 5;
    private const int PathIndex = 4;
    private const int KeyTypeIndex = 5;

    private AssetStorage(string? header, IReadOnlyList<AssetBundleEntry> entries)
    {
        Header = header;
        Entries = entries;
    }

    /// <summary>The <c>@FgoDataVersion…</c> header line, if present.</summary>
    public string? Header { get; }

    /// <summary>Every record, in manifest order.</summary>
    public IReadOnlyList<AssetBundleEntry> Entries { get; }

    /// <summary>Only the Unity asset bundles.</summary>
    public IEnumerable<AssetBundleEntry> Bundles =>
        Entries.Where(entry => entry.Kind == AssetKind.Bundle);

    /// <summary>Total size of every record, in bytes.</summary>
    public long TotalSize => Entries.Sum(entry => entry.Size);

    public static AssetStorage Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var entries = new List<AssetBundleEntry>(capacity: 42000);
        string? header = null;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');

            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '~')
            {
                continue;
            }

            if (line[0] == '@')
            {
                // The '@FgoDataVersion…' line; the useful part of the preamble.
                header ??= line;
                continue;
            }

            var fields = line.Split(',');
            if (fields.Length < MinimumFieldCount)
            {
                continue;
            }

            if (!long.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var size))
            {
                continue;
            }

            if (!uint.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var crc32))
            {
                continue;
            }

            var path = fields[PathIndex];
            if (path.Length == 0)
            {
                continue;
            }

            var keyType = fields.Length > KeyTypeIndex && fields[KeyTypeIndex].Length > 0
                ? fields[KeyTypeIndex]
                : null;

            entries.Add(new AssetBundleEntry
            {
                Path = path,
                Size = size,
                Crc32 = crc32,
                KeyType = keyType,
            });
        }

        return new AssetStorage(header, entries);
    }

    /// <summary>
    /// Selects entries by wildcard path and by leaf id. An empty selector matches
    /// everything; otherwise an entry is kept when either selector matches it.
    /// </summary>
    public IReadOnlyList<AssetBundleEntry> Select(
        IReadOnlyCollection<string>? pathPatterns = null,
        IReadOnlyCollection<string>? leafIds = null)
    {
        var patterns = pathPatterns?.Select(GlobPattern.ToRegex).ToArray() ?? [];
        var ids = leafIds is { Count: > 0 } ? new HashSet<string>(leafIds, StringComparer.Ordinal) : null;

        if (patterns.Length == 0 && ids is null)
        {
            return Entries;
        }

        var selected = new List<AssetBundleEntry>();
        foreach (var entry in Entries)
        {
            if (patterns.Any(pattern => pattern.IsMatch(entry.Path)) || (ids is not null && ids.Contains(entry.LeafName)))
            {
                selected.Add(entry);
            }
        }

        return selected;
    }
}
