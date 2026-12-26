namespace FgoRipper.Core.Extract;

/// <summary>What to pull out of each bundle.</summary>
public sealed record ExtractionOptions
{
    /// <summary>Export <c>Texture2D</c> assets as PNG.</summary>
    public bool Textures { get; init; } = true;

    /// <summary>Export <c>ParticleSystem</c> assets as JSON, with every module and curve.</summary>
    public bool Vfx { get; init; } = true;

    /// <summary>Export <c>Material</c> assets as JSON, including shader and texture references.</summary>
    public bool Materials { get; init; } = true;

    /// <summary>Export <c>Mesh</c> assets as OBJ.</summary>
    public bool Meshes { get; init; } = true;

    /// <summary>Write the raw payload of each <c>MonoBehaviour</c>, whose layout lives outside the bundle.</summary>
    public bool MonoBehaviourPayloads { get; init; } = true;

    /// <summary>Emit <c>hierarchy.json</c>, the GameObject tree with attached components.</summary>
    public bool Hierarchy { get; init; } = true;
}

/// <summary>One object found in a bundle, as written to <c>assets.json</c>.</summary>
public sealed record ExtractedAsset(
    long PathId,
    int TypeId,
    string ClassName,
    string Name,
    string? File,
    string? Note = null);

/// <summary>How much came out of one bundle.</summary>
public sealed record ExtractionResult(
    int Assets,
    int Textures,
    int Meshes,
    int ParticleSystems,
    int Materials,
    long BytesWritten,
    int Skipped);
