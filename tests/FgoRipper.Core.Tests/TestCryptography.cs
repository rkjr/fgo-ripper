using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Paddings;
using Org.BouncyCastle.Crypto.Parameters;

namespace FgoRipper.Core.Tests;

/// <summary>
/// Independent encryption side of the FGO ciphers, used to build fixtures for the
/// production decryption paths. Written directly against BouncyCastle so production
/// wrapper bugs do not affect the fixtures.
/// </summary>
internal static class TestCryptography
{
    public static byte[] Encrypt(byte[] plain, byte[] key, byte[] iv)
    {
        var engine = new PaddedBufferedBlockCipher(
            new CbcBlockCipher(new RijndaelEngine(256)),
            new Pkcs7Padding());

        engine.Init(true, new ParametersWithIV(new KeyParameter(key), iv));

        var output = new byte[engine.GetOutputSize(plain.Length)];
        var written = engine.ProcessBytes(plain, 0, plain.Length, output, 0);
        written += engine.DoFinal(output, written);

        return output[..written];
    }

    /// <summary>Inverts the byte pair swap the bundle format applies after encryption.</summary>
    public static byte[] UnSwap(byte[] data)
    {
        var result = new byte[data.Length];
        for (var i = 0; i + 1 < data.Length; i += 2)
        {
            result[i] = (byte)(data[i + 1] ^ 0xCE);
            result[i + 1] = (byte)(data[i] ^ 0xD2);
        }

        if (data.Length % 2 != 0)
        {
            result[^1] = data[^1];
        }

        return result;
    }

    /// <summary>Inverts the whole-payload complement the manifest format applies.</summary>
    public static byte[] Complement(byte[] data)
    {
        var result = new byte[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            result[i] = (byte)~data[i];
        }

        return result;
    }
}
