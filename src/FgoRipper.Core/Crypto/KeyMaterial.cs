using System.Text;

namespace FgoRipper.Core.Crypto;

/// <summary>The four 32-byte arrays the client derives from its key material.</summary>
internal sealed class KeySet
{
    public KeySet(byte[] baseKey, byte[] baseIv, byte[] stageKey, byte[] stageIv)
    {
        BaseKey = baseKey;
        BaseIv = baseIv;
        StageKey = stageKey;
        StageIv = stageIv;
    }

    /// <summary>Key for downloaded asset bundles.</summary>
    public byte[] BaseKey { get; }

    /// <summary>IV for downloaded asset bundles.</summary>
    public byte[] BaseIv { get; }

    /// <summary>Key for the <c>AssetStorage.txt</c> manifest.</summary>
    public byte[] StageKey { get; }

    /// <summary>IV for the <c>AssetStorage.txt</c> manifest.</summary>
    public byte[] StageIv { get; }
}

/// <summary>
/// Expands the material strings returned by gamedata into the 32-byte key/IV pairs
/// the client uses.
/// </summary>
/// <remarks>
/// Current responses return 64-character material strings, which fill both 32-byte
/// arrays exactly. JP and NA split the base material (<c>zooName</c>) in 4-byte chunks
/// and the stage material (<c>animalName</c>) byte by byte; CN uses the opposite
/// assignment. Unused trailing bytes stay zero when a shorter string is supplied.
/// </remarks>
internal static class KeyMaterial
{
    private const int ArraySize = 32;

    public static KeySet Derive(FgoRegion region, string animalName, string zooName)
    {
        if (string.IsNullOrEmpty(animalName) || string.IsNullOrEmpty(zooName))
        {
            throw new FgoFormatException("key material is missing from the gamedata response.");
        }

        var baseBytes = Encoding.ASCII.GetBytes(zooName);
        var stageBytes = Encoding.ASCII.GetBytes(animalName);

        var splitInChunks = region is FgoRegion.Jp or FgoRegion.Na;
        var baseHalves = splitInChunks ? SplitInChunks(baseBytes) : SplitPerByte(baseBytes);
        var stageHalves = splitInChunks ? SplitPerByte(stageBytes) : SplitInChunks(stageBytes);

        if (region is not (FgoRegion.Jp or FgoRegion.Na or FgoRegion.Cn))
        {
            throw new ArgumentOutOfRangeException(nameof(region), region, "unknown region.");
        }

        return new KeySet(
            baseKey: baseHalves.First,
            baseIv: baseHalves.Second,
            stageKey: stageHalves.First,
            stageIv: stageHalves.Second);
    }

    /// <summary>Walks the source in 4-byte groups, alternating between two arrays.</summary>
    private static (byte[] First, byte[] Second) SplitInChunks(byte[] source)
    {
        var first = new byte[ArraySize];
        var second = new byte[ArraySize];

        for (var i = 0; i < source.Length / 4; i++)
        {
            var target = i % 2 == 0 ? first : second;
            Array.Copy(source, i * 4, target, i / 2 * 4, 4);
        }

        return (first, second);
    }

    /// <summary>Walks the source byte by byte, alternating between two arrays.</summary>
    private static (byte[] First, byte[] Second) SplitPerByte(byte[] source)
    {
        var first = new byte[ArraySize];
        var second = new byte[ArraySize];

        for (var i = 0; i < source.Length; i++)
        {
            if (i % 2 == 0)
            {
                first[i / 2] = source[i];
            }
            else
            {
                second[i / 2] = source[i];
            }
        }

        return (first, second);
    }
}
