using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Paddings;
using Org.BouncyCastle.Crypto.Parameters;

namespace FgoRipper.Core.Crypto;

/// <summary>
/// Rijndael with a 256-bit block, a 256-bit key, CBC mode and PKCS#7 padding.
/// </summary>
/// <remarks>
/// This is Rijndael-256, not AES: AES fixes the block at 128 bits, so hardware AES
/// paths and standard-library AES classes cannot decrypt FGO payloads. BouncyCastle's
/// <see cref="RijndaelEngine"/> implements the 256-bit block variant.
/// </remarks>
internal static class Rijndael256
{
    public const int BlockSizeBytes = 32;

    private const int BlockSizeBits = BlockSizeBytes * 8;
    /// <summary>Key length in bytes (256 bits).</summary>
    public const int KeySizeBytes = 32;

    public static byte[] Decrypt(ReadOnlySpan<byte> cipherText, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
    {
        if (key.Length != KeySizeBytes)
        {
            throw new FgoFormatException($"expected a {KeySizeBytes}-byte key, got {key.Length}.");
        }

        if (iv.Length != BlockSizeBytes)
        {
            throw new FgoFormatException($"expected a {BlockSizeBytes}-byte IV, got {iv.Length}.");
        }

        if (cipherText.Length == 0 || cipherText.Length % BlockSizeBytes != 0)
        {
            throw new FgoFormatException(
                $"ciphertext length {cipherText.Length} is not a positive multiple of the {BlockSizeBytes}-byte block.");
        }

        var engine = new PaddedBufferedBlockCipher(
            new CbcBlockCipher(new RijndaelEngine(BlockSizeBits)),
            new Pkcs7Padding());

        engine.Init(false, new ParametersWithIV(new KeyParameter(key.ToArray()), iv.ToArray()));

        var input = cipherText.ToArray();
        var output = new byte[engine.GetOutputSize(input.Length)];

        var written = engine.ProcessBytes(input, 0, input.Length, output, 0);
        written += engine.DoFinal(output, written);

        return output.AsSpan(0, written).ToArray();
    }
}
