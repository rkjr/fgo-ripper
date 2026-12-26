using FgoRipper.Core.Manifest;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class BundleNamingTests
{
    // Confirmed against the live CDN: these are the names the server actually serves.
    [Theory]
    [InlineData("Servants/704000", "282f0c3c91d84f11634a42a4b42875593921fa45.bin")]
    [InlineData("NoblePhantasm/704000", "8ba877258260a635449086d33663f639fd73e051.bin")]
    [InlineData("Effect/weapon/495", "17fa2396322a798b6f27ac17b0f77059fd86e92b.bin")]
    public void BundleNamesMatchTheCdn(string path, string expected)
        => Assert.Equal(expected, BundleNaming.ForBundle(path));

    [Theory]
    [InlineData("Audio/ChrVoice_704000.cpk.bytes", "1431ab826650b6b2f3a88c612d2e7c95")]
    [InlineData("Movie/ops00100.usm", "b0822c95a63a53a9aa6d802d3173d26d")]
    public void StreamedMediaNamesMatchTheCdn(string path, string expected)
        => Assert.Equal(expected, BundleNaming.ForStreamedMedia(path));

    [Fact]
    public void SlashEscapingIsLossy()
    {
        // Documented quirk of the scheme, not a bug here: escaping '/' to '@' means a
        // path that already contains '@' hashes identically. No manifest path does.
        Assert.Equal(BundleNaming.ForBundle("Effect/weapon/495"), BundleNaming.ForBundle("Effect@weapon@495"));
    }
}
