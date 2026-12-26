using System.IO.Compression;
using Org.BouncyCastle.Utilities.Bzip2;

namespace FgoRipper.Core.Crypto;

internal static class CompressedPayloads
{
    private const byte GzipFirst = 0x1F;
    private const byte GzipSecond = 0x8B;
    private const byte Bzip2First = 0x42;
    private const byte Bzip2Second = 0x5A;

    /// <summary>
    /// Inflates a payload if it carries a compression magic. Payloads without one are
    /// returned unchanged.
    /// </summary>
    /// <remarks>
    /// Both codecs occur in payloads: JP gamedata fields use gzip while the JP manifest
    /// uses bzip2. The codec is detected from the two-byte magic rather than assumed.
    /// </remarks>
    public static byte[] MaybeDecompress(byte[] data)
    {
        if (data.Length < 2)
        {
            return data;
        }

        if (data[0] == GzipFirst && data[1] == GzipSecond)
        {
            using var input = new MemoryStream(data, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            return output.ToArray();
        }

        if (data[0] == Bzip2First && data[1] == Bzip2Second)
        {
            using var input = new MemoryStream(data, writable: false);
            using var bzip2 = new CBZip2InputStream(input);
            using var output = new MemoryStream();
            bzip2.CopyTo(output);
            return output.ToArray();
        }

        return data;
    }
}
