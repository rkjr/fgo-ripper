namespace FgoRipper.Core;

/// <summary>
/// Server region. Determines the key-material layout and which endpoints are used.
/// </summary>
public enum FgoRegion
{
    /// <summary>Japanese server.</summary>
    Jp,

    /// <summary>North American / English server.</summary>
    Na,

    /// <summary>Chinese server. Key-material layout differs from JP/NA; endpoints are unsupported.</summary>
    Cn,
}
