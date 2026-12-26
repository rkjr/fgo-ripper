using FgoRipper.Core.Extract;
using FgoRipper.Core.Unity;
using Xunit;

namespace FgoRipper.Core.Tests;

/// <summary>
/// Tests that touch the live game servers. Each one returns early unless
/// <c>FGO_RIPPER_LIVE=1</c>, so the default <c>dotnet test</c> run stays offline and
/// deterministic.
/// </summary>
public sealed class LiveServerTests
{
    private static bool Enabled =>
        Environment.GetEnvironmentVariable("FGO_RIPPER_LIVE") == "1";

    [Fact]
    public async Task ConnectsAndDownloadsADecryptableBundle()
    {
        if (!Enabled)
        {
            return;
        }

        using var session = await FgoSession.ConnectAsync(
            FgoRegion.Jp,
            new FgoSessionOptions { Report = Console.WriteLine },
            TestContext.Current.CancellationToken);

        Assert.NotEmpty(session.Manifest.Entries);
        Assert.NotEmpty(session.Gamedata.FolderName);

        var entry = session.Manifest.Select(["NoblePhantasm/704000"]).Single();
        var bundle = await session.DownloadBundleAsync(entry, TestContext.Current.CancellationToken);

        Assert.True(bundle.Length > 0);
        Assert.Equal("UnityFS\0"u8.ToArray(), bundle[..8]);
    }

    [Fact]
    public async Task DownloadsAKeyedBundle()
    {
        if (!Enabled)
        {
            return;
        }

        using var session = await FgoSession.ConnectAsync(FgoRegion.Jp, cancellationToken: TestContext.Current.CancellationToken);

        // Effect/weapon/495 is a real example of a bundle that needs an extra key type.
        var entry = session.Manifest.Select(["Effect/weapon/495"]).Single();

        Assert.NotNull(entry.KeyType);
        Assert.True(session.BundleKeys.ContainsKey(entry.KeyType));

        var bundle = await session.DownloadBundleAsync(entry, TestContext.Current.CancellationToken);
        Assert.Equal("UnityFS\0"u8.ToArray(), bundle[..8]);
    }

    [Fact]
    public async Task ExtractsAMorganNoblePhantasmBundle()
    {
        if (!Enabled)
        {
            return;
        }

        using var session = await FgoSession.ConnectAsync(FgoRegion.Jp, cancellationToken: TestContext.Current.CancellationToken);
        var entry = session.Manifest.Select(["NoblePhantasm/704000"]).Single();
        var bytes = await session.DownloadBundleAsync(entry, TestContext.Current.CancellationToken);

        using var bundle = UnityAssetBundle.Open(bytes, entry.Path);

        var directory = Path.Combine(Path.GetTempPath(), "fgo-ripper-test-" + Guid.NewGuid().ToString("N"));

        try
        {
            var result = BundleExtractor.Extract(bundle, directory, new ExtractionOptions());

            // Counts verified against UnityPy on the same bundle.
            Assert.Equal(10, result.Textures);
            Assert.Equal(57, result.Meshes);
            Assert.Equal(593, result.ParticleSystems);
            Assert.Equal(14, result.Materials);
            Assert.Equal(3098, result.Assets);

            // Mesh geometry, checked against the vertex data UnityPy reports for the
            // servant body mesh: 5461 vertices and a 23982/3 = 7994 triangle split.
            var servantEntry = session.Manifest.Select(["Servants/704000"]).Single();
            var servantBytes = await session.DownloadBundleAsync(servantEntry, TestContext.Current.CancellationToken);
            using (var servantBundle = UnityAssetBundle.Open(servantBytes, servantEntry.Path))
            {
                var servantDirectory = Path.Combine(directory, "servant");
                var servantResult = BundleExtractor.Extract(servantBundle, servantDirectory, new ExtractionOptions());

                Assert.Equal(2, servantResult.Meshes);

                var bodyPath = Path.Combine(servantDirectory, "meshes", "body_level_1.obj");
                Assert.True(File.Exists(bodyPath));

                var obj = File.ReadAllLines(bodyPath);
                Assert.Equal(5461, obj.Count(line => line.StartsWith("v ", StringComparison.Ordinal)));
                Assert.Equal(7994, obj.Count(line => line.StartsWith("f ", StringComparison.Ordinal)));

                // The script class behind each MonoBehaviour is recoverable from the
                // bundle's MonoScript objects even though the body is not.
                var assets = File.ReadAllText(Path.Combine(servantDirectory, "assets.json"));
                Assert.Contains("chr.SimpleAnimation", assets, StringComparison.Ordinal);
            }

            var pngs = Directory.GetFiles(Path.Combine(directory, "textures"), "*.png");
            Assert.Equal(10, pngs.Length);
            Assert.Equal(
                new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
                File.ReadAllBytes(pngs[0])[..8]);

            var vfx = Directory.GetFiles(Path.Combine(directory, "vfx"), "*.json");
            Assert.Equal(593, vfx.Length);
            Assert.Contains(vfx, path => Path.GetFileName(path) == "704000_isu_aura.json");

            Assert.True(File.Exists(Path.Combine(directory, "hierarchy.json")));
            Assert.True(File.Exists(Path.Combine(directory, "assets.json")));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
