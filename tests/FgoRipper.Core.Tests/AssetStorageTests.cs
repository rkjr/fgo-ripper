using FgoRipper.Core.Manifest;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class AssetStorageTests
{
    // Shape taken from a real decrypted manifest: a numeric preamble, the version
    // header, then 5-field bundle rows, 6-field keyed rows, audio and movie rows.
    private const string Sample = """
        ~1283246390
        @FgoDataVersion0066,20160420_1,20261221_05:07
        1,DATA0,2069728,2310183041,Servants/704000
        1,DATA0,970592,3622827621,Effect/weapon/495,8ec573
        1,DATA0,2166920,3806574841,Audio/Servants_704000.cpk.bytes
        1,DATA0,25638944,1510111328,Movie/ops00100.usm
        1,DATA0,62464,2739223784,NoblePhantasm/Sequence/704000
        """;

    [Fact]
    public void ParsesEveryRowAndSkipsThePreamble()
    {
        var storage = AssetStorage.Parse(Sample);

        Assert.Equal("@FgoDataVersion0066,20160420_1,20261221_05:07", storage.Header);
        Assert.Equal(5, storage.Entries.Count);
    }

    [Fact]
    public void ReadsSizeAndCrc()
    {
        var storage = AssetStorage.Parse(Sample);
        var servant = storage.Entries[0];

        Assert.Equal("Servants/704000", servant.Path);
        Assert.Equal(2069728, servant.Size);
        Assert.Equal(2310183041u, servant.Crc32);
        Assert.Null(servant.KeyType);
    }

    [Fact]
    public void ReadsTheOptionalKeyType()
    {
        var storage = AssetStorage.Parse(Sample);
        var keyed = storage.Entries.Single(entry => entry.Path == "Effect/weapon/495");

        Assert.Equal("8ec573", keyed.KeyType);
    }

    [Theory]
    [InlineData("Servants/704000", AssetKind.Bundle)]
    [InlineData("Effect/weapon/495", AssetKind.Bundle)]
    [InlineData("Audio/Servants_704000.cpk.bytes", AssetKind.Audio)]
    [InlineData("Movie/ops00100.usm", AssetKind.Movie)]
    public void ClassifiesEntriesFromTheirPrefix(string path, AssetKind expected)
    {
        var storage = AssetStorage.Parse(Sample);
        Assert.Equal(expected, storage.Entries.Single(entry => entry.Path == path).Kind);
    }

    [Fact]
    public void BundlesExcludeAudioAndMovie()
    {
        var storage = AssetStorage.Parse(Sample);

        Assert.Equal(3, storage.Bundles.Count());
        Assert.DoesNotContain(storage.Bundles, entry => entry.Kind != AssetKind.Bundle);
    }

    [Fact]
    public void MalformedRowsAreSkippedRatherThanThrown()
    {
        const string messy = """
            not,a,valid,row
            1,DATA0,notanumber,1234,Broken/Size
            1,DATA0,1000,notanumber,Broken/Crc
            1,DATA0,1000,1234,
            1,DATA0,1000,1234,Good/Row
            """;

        var storage = AssetStorage.Parse(messy);

        Assert.Single(storage.Entries);
        Assert.Equal("Good/Row", storage.Entries[0].Path);
    }

    [Fact]
    public void SelectsByWildcard()
    {
        var storage = AssetStorage.Parse(Sample);

        var matches = storage.Select(["Effect/*"]);

        Assert.Single(matches);
        Assert.Equal("Effect/weapon/495", matches[0].Path);
    }

    [Fact]
    public void SelectsByLeafIdAcrossFolders()
    {
        var storage = AssetStorage.Parse(Sample);

        var matches = storage.Select(leafIds: ["704000"]);

        Assert.Equal(2, matches.Count);
        Assert.Contains(matches, entry => entry.Path == "Servants/704000");
        Assert.Contains(matches, entry => entry.Path == "NoblePhantasm/Sequence/704000");
    }

    [Fact]
    public void SelectorsCombineAsAUnion()
    {
        var storage = AssetStorage.Parse(Sample);

        var matches = storage.Select(["Movie/*"], ["495"]);

        Assert.Equal(2, matches.Count);
    }

    [Fact]
    public void EmptySelectorKeepsEverything()
    {
        var storage = AssetStorage.Parse(Sample);
        Assert.Equal(5, storage.Select().Count);
    }

    [Fact]
    public void LeafNameAndCdnFileNameFollowTheKind()
    {
        var storage = AssetStorage.Parse(Sample);
        var audio = storage.Entries.Single(entry => entry.Kind == AssetKind.Audio);

        Assert.Equal("Servants_704000.cpk.bytes", audio.LeafName);
        Assert.StartsWith("Servants_704000", audio.LeafName);
        Assert.DoesNotContain(".bin", audio.CdnFileName);
    }
}
