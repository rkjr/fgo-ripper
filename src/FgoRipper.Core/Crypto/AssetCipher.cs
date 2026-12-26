using System.Text;

namespace FgoRipper.Core.Crypto;

/// <summary>
/// Decrypts asset bundles and the <c>AssetStorage.txt</c> manifest for one release.
/// </summary>
/// <remarks>
/// Two shapes exist. Bundles without a key type are decrypted with the release's
/// base key and then byte-swapped. Bundles carrying a key type use a per-type key
/// from the gamedata key map and no byte swap.
/// </remarks>
public sealed class AssetCipher
{
    private const byte SwapA = 0xD2;
    private const byte SwapB = 0xCE;

    private readonly KeySet _keys;

    private AssetCipher(KeySet keys) => _keys = keys;

    /// <summary>
    /// Builds a cipher from the key material in the current gamedata response. The
    /// material is read from the response rather than embedded in the binary.
    /// </summary>
    public static AssetCipher FromGamedata(FgoRegion region, string animalName, string zooName)
        => new(KeyMaterial.Derive(region, animalName, zooName));

    /// <summary>Decrypts the <c>AssetStorage.txt</c> manifest into its comma-separated text form.</summary>
    public string DecryptManifest(string base64Payload)
    {
        ArgumentNullException.ThrowIfNull(base64Payload);

        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(base64Payload);
        }
        catch (FormatException ex)
        {
            throw new FgoFormatException("manifest is not valid base64.", ex);
        }

        var plain = Rijndael256.Decrypt(blob, _keys.StageKey, _keys.StageIv);
        plain = CompressedPayloads.MaybeDecompress(plain);

        // The stage payload is stored with every byte complemented.
        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)~plain[i];
        }

        return Encoding.UTF8.GetString(plain).TrimEnd('\0');
    }

    /// <summary>Decrypts a bundle that uses the release-wide base key.</summary>
    public byte[] DecryptBundle(ReadOnlySpan<byte> cipherText)
    {
        var plain = Rijndael256.Decrypt(cipherText, _keys.BaseKey, _keys.BaseIv);

        // Swap each adjacent byte pair and XOR it with 0xD2 / 0xCE.
        for (var i = 0; i + 1 < plain.Length; i += 2)
        {
            var lo = plain[i];
            var hi = plain[i + 1];
            plain[i] = (byte)(hi ^ SwapA);
            plain[i + 1] = (byte)(lo ^ SwapB);
        }

        return plain;
    }

    /// <summary>Decrypts a bundle that the manifest marks with a key type.</summary>
    public static byte[] DecryptKeyedBundle(ReadOnlySpan<byte> cipherText, string decryptKey)
    {
        ArgumentNullException.ThrowIfNull(decryptKey);

        var (key, iv) = SplitDecryptKey(decryptKey);
        return Rijndael256.Decrypt(cipherText, key, iv);
    }

    /// <summary>
    /// Splits per-type key material into a 32-byte key and 32-byte IV.
    /// </summary>
    /// <remarks>
    /// A 32-character key carries only key material: the first character seeds the key
    /// and the remaining characters fill the IV, with both arrays zero-padded. A key of
    /// 64 or more characters supplies the key and IV directly as two 32-byte halves.
    /// Releases use both forms; handling only the short form leaves long-form bundles
    /// undecryptable.
    /// </remarks>
    private static (byte[] Key, byte[] Iv) SplitDecryptKey(string decryptKey)
    {
        if (decryptKey.Length >= Rijndael256.KeySizeBytes * 2)
        {
            var material = Encoding.ASCII.GetBytes(decryptKey);
            return (material[..Rijndael256.KeySizeBytes], material[Rijndael256.KeySizeBytes..(Rijndael256.KeySizeBytes * 2)]);
        }

        if (decryptKey.Length < Rijndael256.KeySizeBytes)
        {
            throw new FgoFormatException(
                $"extra decryption key is {decryptKey.Length} characters, expected at least {Rijndael256.KeySizeBytes}.");
        }

        var shortMaterial = Encoding.ASCII.GetBytes(decryptKey);
        var key = new byte[Rijndael256.KeySizeBytes];
        var iv = new byte[Rijndael256.KeySizeBytes];

        key[0] = shortMaterial[0];
        for (var i = 1; i < Rijndael256.KeySizeBytes; i++)
        {
            iv[i] = shortMaterial[i];
        }

        return (key, iv);
    }
}
