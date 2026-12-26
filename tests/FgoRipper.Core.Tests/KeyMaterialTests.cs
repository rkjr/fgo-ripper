using System.Text;
using FgoRipper.Core.Crypto;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class KeyMaterialTests
{
    // The strings the JP server hands back in the gamedata 'assetbundle' field.
    private const string JpStage = "kzdMtpmzqCHAfx00saU1gIhTjYCuOD1JstqtisXsGYqRVcqrHRydj3k6vJCySu3g";
    private const string JpBase = "PFBs0eIuunoxKkCcLbqDVerU1rShhS276SAL3A8tFLUfGvtz3F3FFeKELIk3Nvi4";

    [Fact]
    public void JpKeyMaterialSplitsIntoTheExpectedArrays()
    {
        var keys = KeyMaterial.Derive(FgoRegion.Jp, JpStage, JpBase);

        // Vectors taken from the reference implementation and confirmed against the
        // live CDN: these derivations successfully decrypt real bundles.
        Assert.Equal("50464273756e6f784c627144317253683653414c464c5566334633464c496b33", Convert.ToHexStringLower(keys.BaseKey));
        Assert.Equal("306549754b6b43635665725568533237334138744776747a46654b454e766934", Convert.ToHexStringLower(keys.BaseIv));
        Assert.Equal("6b64746d71486630735567686a434f31737169584771567148796a6b76435333", Convert.ToHexStringLower(keys.StageKey));
        Assert.Equal("7a4d707a43417830613149545975444a7474737359526372526433364a797567", Convert.ToHexStringLower(keys.StageIv));
    }

    [Fact]
    public void BaseKeyComesFromTheZooNameAndStageKeyFromTheAnimalName()
    {
        var keys = KeyMaterial.Derive(FgoRegion.Jp, JpStage, JpBase);

        // Swapping the inputs must change the outputs: they are not the same derivation.
        var swapped = KeyMaterial.Derive(FgoRegion.Jp, JpBase, JpStage);

        Assert.NotEqual(Convert.ToHexString(keys.BaseKey), Convert.ToHexString(swapped.BaseKey));
        Assert.NotEqual(Convert.ToHexString(keys.StageKey), Convert.ToHexString(swapped.StageKey));
    }

    [Fact]
    public void BothArraysEndUpFullyPopulatedForTheServersMaterial()
    {
        var keys = KeyMaterial.Derive(FgoRegion.Jp, JpStage, JpBase);

        // The material strings are 64 characters, so 16 four-byte groups alternate
        // into two complete 32-byte arrays with no padding left over.
        Assert.Equal(32, keys.BaseKey.Length);
        Assert.Equal(32, keys.BaseIv.Length);
        Assert.DoesNotContain((byte)0, keys.BaseKey);
        Assert.DoesNotContain((byte)0, keys.BaseIv);
        Assert.Equal(Encoding.ASCII.GetBytes("Nvi4"), keys.BaseIv[^4..]);
    }

    [Fact]
    public void ShorterMaterialIsZeroPadded()
    {
        // Defensive: a truncated string must not throw or overrun the 32-byte arrays.
        var keys = KeyMaterial.Derive(FgoRegion.Jp, "abcdefgh", "ijklmnop");

        Assert.Equal(32, keys.BaseKey.Length);
        Assert.Equal(new byte[4], keys.StageIv[^4..]);
    }

    [Fact]
    public void MissingKeyMaterialIsRejected()
    {
        Assert.Throws<FgoFormatException>(() => KeyMaterial.Derive(FgoRegion.Jp, string.Empty, JpBase));
        Assert.Throws<FgoFormatException>(() => KeyMaterial.Derive(FgoRegion.Jp, JpStage, string.Empty));
    }
}
