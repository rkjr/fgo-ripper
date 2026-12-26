using FgoRipper.Core.Net;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class RegionTests
{
    [Fact]
    public void JpAndNaAreSupportedWithDifferentCapabilities()
    {
        Assert.True(RegionEndpoints.For(FgoRegion.Jp).RevealsVersion);
        Assert.False(RegionEndpoints.For(FgoRegion.Na).RevealsVersion);
    }

    [Fact]
    public void CnIsRejectedInsteadOfSilentlyFallingBackToJp()
    {
        var error = Assert.Throws<FgoException>(() => RegionEndpoints.For(FgoRegion.Cn));

        Assert.Contains("not supported", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EndpointsComposeTheExpectedUris()
    {
        var jp = RegionEndpoints.For(FgoRegion.Jp);

        Assert.Equal("https://game.fate-go.jp/gamedata/top?appVer=2.142.1", jp.Gamedata("2.142.1").ToString());
        Assert.Equal(
            "https://cdn.data.fate-go.jp/AssetStorages/KGrQf5HSMA6d/Android/AssetStorage.txt",
            jp.AssetStorage("KGrQf5HSMA6d/").ToString());
        Assert.Equal(
            "https://cdn.data.fate-go.jp/AssetStorages/KGrQf5HSMA6d/Android/abc.bin",
            jp.Bundle("KGrQf5HSMA6d/", "abc.bin").ToString());
    }

    [Fact]
    public void NaRequestsTheNorthAmericanGamedataHost()
    {
        Assert.Equal(
            "https://game.fate-go.us/gamedata/top?appVer=1.0.0",
            RegionEndpoints.For(FgoRegion.Na).Gamedata("1.0.0").ToString());
    }

    [Fact]
    public async Task NaWithoutAVersionFailsBeforeTouchingTheNetwork()
    {
        var error = await Assert.ThrowsAsync<FgoException>(() => FgoSession.ConnectAsync(FgoRegion.Na, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("--app-ver", error.Message, StringComparison.Ordinal);
    }
}
