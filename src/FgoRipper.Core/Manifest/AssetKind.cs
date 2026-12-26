namespace FgoRipper.Core.Manifest;

/// <summary>The kind of file a manifest entry describes.</summary>
public enum AssetKind
{
    /// <summary>A Unity asset bundle. The only kind this tool downloads rendered assets from.</summary>
    Bundle,

    /// <summary>A CRI-packed audio file (<c>.cpk.bytes</c>).</summary>
    Audio,

    /// <summary>A Sofdec video (<c>.usm</c>).</summary>
    Movie,
}
