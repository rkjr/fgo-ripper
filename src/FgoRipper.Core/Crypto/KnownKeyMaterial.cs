namespace FgoRipper.Core.Crypto;

/// <summary>Non-secret key material the client ships with, used to unwrap gamedata fields.</summary>
public static class KnownKeyMaterial
{
    /// <summary>Unwraps the <c>assetbundle</c> and <c>assetbundleKey</c> fields of a gamedata response.</summary>
    public const string AssetBundle = "W0Juh4cFJSYPkebJB9WpswNF51oa6Gm7";

    /// <summary>Unwraps the <c>master</c> field of a gamedata response.</summary>
    public const string Master = "pX6q6xK2UymhFKcaGHHUlfXqfTsWF0uH";
}
