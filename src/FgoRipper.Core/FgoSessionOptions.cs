namespace FgoRipper.Core;

/// <summary>Optional knobs for <see cref="FgoSession.ConnectAsync"/>.</summary>
public sealed record FgoSessionOptions
{
    /// <summary>
    /// Client to use. When omitted the session creates and owns one.
    /// </summary>
    public HttpClient? HttpClient { get; init; }

    /// <summary>
    /// Client version to request. When omitted, the server is probed for the current
    /// version on regions that support version discovery.
    /// </summary>
    public string? AppVersion { get; init; }

    /// <summary>Reuse cached gamedata across runs. Defaults to true.</summary>
    public bool UseCache { get; init; } = true;

    /// <summary>Where the cache lives. Defaults to the user's local application data directory.</summary>
    public string? CacheDirectory { get; init; }

    /// <summary>Receives short progress messages during connection.</summary>
    public Action<string>? Report { get; init; }
}
