using FgoRipper.Core.Crypto;
using FgoRipper.Core.Gamedata;
using FgoRipper.Core.Manifest;
using FgoRipper.Core.Net;

namespace FgoRipper.Core;

/// <summary>
/// A connected view of one FGO release: its manifest, its keys, and a way to pull
/// bundles out of it already decrypted.
/// </summary>
/// <remarks>
/// This is the whole public surface most callers need:
/// <code>
/// using var session = await FgoSession.ConnectAsync(FgoRegion.Jp);
/// var np = session.Manifest.Select(["NoblePhantasm/704000"]).Single();
/// var bundle = await session.DownloadBundleAsync(np);
/// </code>
/// </remarks>
public sealed class FgoSession : IDisposable
{
    private static readonly byte[] UnityFsMagic = "UnityFS\0"u8.ToArray();

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly AssetCipher _cipher;
    private readonly RegionEndpoints _endpoints;

    private FgoSession(
        HttpClient http,
        bool ownsHttpClient,
        RegionEndpoints endpoints,
        FgoRegion region,
        string appVersion,
        GamedataSnapshot gamedata,
        AssetCipher cipher,
        AssetStorage manifest)
    {
        _http = http;
        _ownsHttpClient = ownsHttpClient;
        _endpoints = endpoints;
        _cipher = cipher;
        Region = region;
        AppVersion = appVersion;
        Gamedata = gamedata;
        Manifest = manifest;
    }

    public FgoRegion Region { get; }

    /// <summary>Client version this session is pinned to.</summary>
    public string AppVersion { get; }

    public GamedataSnapshot Gamedata { get; }

    /// <summary>Every file the release can serve.</summary>
    public AssetStorage Manifest { get; }

    /// <summary>Per-type bundle decryption keys.</summary>
    public IReadOnlyDictionary<string, string> BundleKeys => Gamedata.BundleKeys;

    /// <summary>
    /// Resolves the release, unwraps its gamedata, downloads and decrypts the
    /// manifest, and returns a session ready to fetch bundles.
    /// </summary>
    public static async Task<FgoSession> ConnectAsync(
        FgoRegion region = FgoRegion.Jp,
        FgoSessionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new FgoSessionOptions();
        var report = options.Report ?? (_ => { });

        var http = options.HttpClient ?? CreateDefaultClient();
        var ownsHttpClient = options.HttpClient is null;

        try
        {
            // Rejects regions without endpoints.
            var endpoints = RegionEndpoints.For(region);
            var gamedataClient = new GamedataClient(http, endpoints);

            var appVersion = options.AppVersion;
            if (string.IsNullOrWhiteSpace(appVersion))
            {
                if (!endpoints.RevealsVersion)
                {
                    throw new FgoException(
                        $"the {region} server does not reveal its client version; pass --app-ver <version>.");
                }

                report("resolving current client version");
                appVersion = await gamedataClient.GetCurrentAppVersionAsync(cancellationToken).ConfigureAwait(false);
            }

            var snapshot = await ResolveGamedataAsync(gamedataClient, region, appVersion, options, report, cancellationToken)
                .ConfigureAwait(false);

            var cipher = AssetCipher.FromGamedata(region, snapshot.AnimalName, snapshot.ZooName);

            report($"downloading manifest for {snapshot.FolderName}");
            var manifestPayload = await http
                .GetStringAsync(endpoints.AssetStorage(snapshot.FolderName), cancellationToken)
                .ConfigureAwait(false);

            var manifest = AssetStorage.Parse(cipher.DecryptManifest(manifestPayload));
            report($"manifest has {manifest.Entries.Count} entries ({manifest.Bundles.Count()} bundles)");

            return new FgoSession(http, ownsHttpClient, endpoints, region, appVersion, snapshot, cipher, manifest);
        }
        catch
        {
            if (ownsHttpClient)
            {
                http.Dispose();
            }

            throw;
        }
    }

    /// <summary>Downloads one bundle and returns its decrypted <c>UnityFS</c> bytes.</summary>
    public async Task<byte[]> DownloadBundleAsync(
        AssetBundleEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Kind != AssetKind.Bundle)
        {
            throw new FgoException(
                $"'{entry.Path}' is {entry.Kind}, not a Unity bundle. Only bundles can be decrypted to UnityFS.");
        }

        var url = _endpoints.Bundle(Gamedata.FolderName, entry.CdnFileName);
        var raw = await _http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);

        var plain = entry.KeyType is { Length: > 0 } keyType
            ? AssetCipher.DecryptKeyedBundle(raw, ResolveKey(keyType, entry.Path))
            : _cipher.DecryptBundle(raw);

        if (plain.Length < UnityFsMagic.Length || !plain.AsSpan(0, UnityFsMagic.Length).SequenceEqual(UnityFsMagic))
        {
            throw new FgoFormatException(
                $"'{entry.Path}' did not decrypt to a UnityFS bundle ({plain.Length} bytes). " +
                "The release folder may have rotated; run with --no-cache.");
        }

        return plain;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }

    private static async Task<GamedataSnapshot> ResolveGamedataAsync(
        GamedataClient client,
        FgoRegion region,
        string appVersion,
        FgoSessionOptions options,
        Action<string> report,
        CancellationToken cancellationToken)
    {
        if (!options.UseCache)
        {
            report("downloading gamedata (cache disabled)");
            return await client.FetchAsync(appVersion, cancellationToken).ConfigureAwait(false);
        }

        var cache = new GamedataCache(options.CacheDirectory ?? GamedataCache.DefaultDirectory);

        if (cache.TryLoad(region, appVersion, out var cached))
        {
            report($"using cached gamedata for {appVersion}");
            return cached;
        }

        report($"downloading gamedata for {appVersion}");
        var snapshot = await client.FetchAsync(appVersion, cancellationToken).ConfigureAwait(false);
        cache.Save(region, appVersion, snapshot);

        return snapshot;
    }

    private string ResolveKey(string keyType, string path)
    {
        if (BundleKeys.TryGetValue(keyType, out var key))
        {
            return key;
        }

        throw new FgoFormatException(
            $"'{path}' needs decryption key type '{keyType}', which this release's gamedata does not contain. " +
            "The cached gamedata is probably stale; run with --no-cache.");
    }

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10),
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("fgo-ripper/0.1 (+asset extraction)");

        return client;
    }
}
