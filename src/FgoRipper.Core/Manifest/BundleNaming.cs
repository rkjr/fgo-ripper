using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FgoRipper.Core.Manifest;

/// <summary>Maps a manifest path to its CDN file name.</summary>
/// <remarks>
/// CDN names are derived, not stored in the manifest. For bundles, replace '/' with
/// '@', append <c>.unity3d</c>, hash with SHA-1, XOR each digest byte with 0xAA, and
/// append <c>.bin</c> to the lowercase hex. Audio and movie names replace '/' with
/// '@', append the salt <c>pN6ds2Bg</c>, hash with MD5, and use lowercase hex without
/// an extension.
/// </remarks>
internal static class BundleNaming
{
    private const byte NameMask = 0xAA;
    private const string MediaSalt = "pN6ds2Bg";

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "The client derives CDN file names with SHA-1; this reproduces the naming, it does not secure anything.")]
    public static string ForBundle(string manifestPath)
    {
        var digest = SHA1.HashData(Encoding.UTF8.GetBytes(manifestPath.Replace('/', '@') + ".unity3d"));

        for (var i = 0; i < digest.Length; i++)
        {
            digest[i] ^= NameMask;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{Convert.ToHexStringLower(digest)}.bin");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5351:Do Not Use Broken Cryptographic Algorithms",
        Justification = "The client derives media file names with salted MD5; this reproduces the naming, it does not secure anything.")]
    public static string ForStreamedMedia(string manifestPath)
    {
        var name = manifestPath.Replace('/', '@') + MediaSalt;
        var digest = MD5.HashData(Encoding.UTF8.GetBytes(name));
        return Convert.ToHexStringLower(digest);
    }
}
