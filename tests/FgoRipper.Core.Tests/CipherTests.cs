using System.IO.Compression;
using System.Text;
using FgoRipper.Core.Crypto;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class CipherTests
{
    private const string JpStage = "kzdMtpmzqCHAfx00saU1gIhTjYCuOD1JstqtisXsGYqRVcqrHRydj3k6vJCySu3g";
    private const string JpBase = "PFBs0eIuunoxKkCcLbqDVerU1rShhS276SAL3A8tFLUfGvtz3F3FFeKELIk3Nvi4";

    private static AssetCipher JpCipher() => AssetCipher.FromGamedata(FgoRegion.Jp, JpStage, JpBase);

    private static KeySet JpKeys() => KeyMaterial.Derive(FgoRegion.Jp, JpStage, JpBase);

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] SamplePlaintext()
    {
        // Needs to be a multiple of the 32-byte block once padded; 64 bytes is plenty.
        var bytes = new byte[64];
        "UnityFS\0"u8.CopyTo(bytes);
        for (var i = 8; i < bytes.Length; i++)
        {
            bytes[i] = (byte)i;
        }

        return bytes;
    }

    [Fact]
    public void ManifestRoundTripsThroughComplementGzipAndEncryption()
    {
        const string manifest = "~1\n@FgoDataVersion0066,20160420_1,20261221_05:07\n1,DATA0,100,200,Servants/704000\n";
        var keys = JpKeys();

        var payload = Convert.ToBase64String(
            TestCryptography.Encrypt(
                Gzip(TestCryptography.Complement(Encoding.UTF8.GetBytes(manifest))),
                keys.StageKey,
                keys.StageIv));

        Assert.Equal(manifest, JpCipher().DecryptManifest(payload));
    }

    [Fact]
    public void BundleRoundTripsThroughUnSwapAndEncryption()
    {
        var plaintext = SamplePlaintext();
        var keys = JpKeys();

        var cipherText = TestCryptography.Encrypt(
            TestCryptography.UnSwap(plaintext),
            keys.BaseKey,
            keys.BaseIv);

        Assert.Equal(plaintext, JpCipher().DecryptBundle(cipherText));
    }

    [Fact]
    public void KeyedBundleRoundTripsWithTheSplitKey()
    {
        var plaintext = SamplePlaintext();
        const string decryptKey = "s4DmVNLgEXFpqIRF6YrQUKxFWI8k3qHE";

        // The key type is used as first byte -> key, remainder -> IV.
        var key = new byte[32];
        var iv = new byte[32];
        var material = Encoding.ASCII.GetBytes(decryptKey);
        key[0] = material[0];
        for (var i = 1; i < 32; i++)
        {
            iv[i] = material[i];
        }

        var cipherText = TestCryptography.Encrypt(plaintext, key, iv);

        Assert.Equal(plaintext, AssetCipher.DecryptKeyedBundle(cipherText, decryptKey));
    }

    [Fact]
    public void GamedataFieldRoundTripsThroughIvPrefixAndEncryption()
    {
        var msgpack =
            new byte[] { 0x82, 0xA1, (byte)'a', 0xA1, (byte)'1', 0xA1, (byte)'b', 0xA1, (byte)'2' };

        var iv = new byte[32];
        for (var i = 0; i < iv.Length; i++)
        {
            iv[i] = (byte)(i + 1);
        }

        var body = TestCryptography.Encrypt(Gzip(msgpack), Encoding.ASCII.GetBytes(KnownKeyMaterial.AssetBundle), iv);

        var payload = Convert.ToBase64String([.. iv, .. body]);

        Assert.Equal(msgpack, ApiFieldCipher.Decrypt(payload, KnownKeyMaterial.AssetBundle));
    }

    [Fact]
    public void UncompressedFieldPayloadIsAcceptedAsIs()
    {
        var msgpack = new byte[] { 0xA1, (byte)'x' };
        var iv = new byte[32];
        var body = TestCryptography.Encrypt(msgpack, Encoding.ASCII.GetBytes(KnownKeyMaterial.AssetBundle), iv);

        var payload = Convert.ToBase64String([.. iv, .. body]);

        Assert.Equal(msgpack, ApiFieldCipher.Decrypt(payload, KnownKeyMaterial.AssetBundle));
    }

    [Fact]
    public void WrongKeyMaterialProducesSomethingOtherThanThePlaintext()
    {
        var plaintext = SamplePlaintext();
        var keys = JpKeys();

        var cipherText = TestCryptography.Encrypt(TestCryptography.UnSwap(plaintext), keys.BaseKey, keys.BaseIv);

        var wrong = AssetCipher.FromGamedata(FgoRegion.Jp, JpStage, new string('a', JpBase.Length));

        Assert.ThrowsAny<Exception>(() => wrong.DecryptBundle(cipherText));
    }

    [Fact]
    public void LongKeyedBundleUsesTheKeyAndIvVerbatim()
    {
        // Real 64-character key type '1c1319': key and IV are its two 32-byte halves.
        const string decryptKey = "YUGZPTppKziaH06nSaAKAJjyQNkkCLYChvliwlj0RRRw1EDMqqFMrl0Ta419rIdj";
        var plaintext = SamplePlaintext();
        var material = Encoding.ASCII.GetBytes(decryptKey);

        var cipherText = TestCryptography.Encrypt(plaintext, material[..32], material[32..64]);

        Assert.Equal(plaintext, AssetCipher.DecryptKeyedBundle(cipherText, decryptKey));
    }

    [Fact]
    public void ShortKeyTypesAreRejected()
        => Assert.Throws<FgoFormatException>(() => AssetCipher.DecryptKeyedBundle(SamplePlaintext(), "tooshort"));

    [Fact]
    public void NonBase64InputIsRejected()
        => Assert.Throws<FgoFormatException>(() => JpCipher().DecryptManifest("not base64 !!"));

    [Fact]
    public void FieldShorterThanTheIvIsRejected()
        => Assert.Throws<FgoFormatException>(() => ApiFieldCipher.Decrypt(
            Convert.ToBase64String(new byte[8]),
            KnownKeyMaterial.AssetBundle));

    [Fact]
    public void TruncatedCiphertextIsRejected()
    {
        var keys = JpKeys();
        var cipherText = TestCryptography.Encrypt(SamplePlaintext(), keys.BaseKey, keys.BaseIv);

        var truncated = cipherText.AsSpan(0, cipherText.Length - 1).ToArray();

        Assert.Throws<FgoFormatException>(() => JpCipher().DecryptBundle(truncated));
    }
}
