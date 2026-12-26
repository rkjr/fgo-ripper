using System.Text;

namespace FgoRipper.Core.Crypto;

/// <summary>
/// Unwraps the encrypted fields embedded in a gamedata response.
/// </summary>
/// <remarks>
/// Wire shape is a base64 string of <c>[32-byte IV][ciphertext]</c>. Unlike asset
/// bundles, the key here is a fixed ASCII string the client ships with
/// (see <see cref="KnownKeyMaterial"/>) rather than material derived per release.
/// The plaintext is MessagePack, usually gzip-compressed.
/// </remarks>
public static class ApiFieldCipher
{
    private const int IvSize = 32;

    public static byte[] Decrypt(string base64Payload, string keyMaterial)
    {
        ArgumentNullException.ThrowIfNull(base64Payload);
        ArgumentNullException.ThrowIfNull(keyMaterial);

        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(base64Payload);
        }
        catch (FormatException ex)
        {
            throw new FgoFormatException("gamedata field is not valid base64.", ex);
        }

        if (blob.Length <= IvSize)
        {
            throw new FgoFormatException($"gamedata field is {blob.Length} bytes, too short to hold a {IvSize}-byte IV.");
        }

        var plain = Rijndael256.Decrypt(
            blob.AsSpan(IvSize),
            Encoding.ASCII.GetBytes(keyMaterial),
            blob.AsSpan(0, IvSize));

        return CompressedPayloads.MaybeDecompress(plain);
    }
}
