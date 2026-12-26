using System.CommandLine;
using FgoRipper.Core.Extract;
using FgoRipper.Core.Manifest;
using FgoRipper.Core.Unity;

namespace FgoRipper.Cli.Commands;

internal static class ExtractCommand
{
    public static Command Create()
    {
        var output = new Option<string>("--out", ["-o"])
        {
            Description = "Directory to write extracted assets into.",
            Required = true,
        };

        var selection = new SelectionOptions();

        var concurrency = new Option<int>("--concurrency", ["-c"])
        {
            Description = "Bundles to process in parallel. Defaults to the core count.",
            DefaultValueFactory = _ => Environment.ProcessorCount,
        };

        var noTextures = new Option<bool>("--no-textures")
        {
            Description = "Skip Texture2D export.",
        };

        var noMeshes = new Option<bool>("--no-meshes")
        {
            Description = "Skip Mesh export.",
        };

        var noVfx = new Option<bool>("--no-vfx")
        {
            Description = "Skip ParticleSystem export.",
        };

        var noMaterials = new Option<bool>("--no-materials")
        {
            Description = "Skip Material export.",
        };

        var keepBundles = new Option<bool>("--bundles")
        {
            Description = "Also write the decrypted .unity3d bundles.",
        };

        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "List the bundles that would be extracted and exit.",
        };

        var command = new Command(
            "extract",
            "Download bundles and extract textures, meshes, particle systems, materials, MonoBehaviours, and hierarchies.");

        command.Add(output);
        selection.AddTo(command);
        command.Add(concurrency);
        command.Add(noTextures);
        command.Add(noMeshes);
        command.Add(noVfx);
        command.Add(noMaterials);
        command.Add(keepBundles);
        command.Add(dryRun);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            return await CliHost.RunAsync(async () =>
            {
                if (selection.IsEmpty(parseResult))
                {
                    throw new CliUsageException("pass --servant <id> or --filter <glob> to choose what to extract.");
                }

                var destination = Path.GetFullPath(parseResult.GetValue(output)
                    ?? throw new CliUsageException("--out is required."));

                var parallelism = parseResult.GetValue(concurrency);
                if (parallelism < 1)
                {
                    throw new CliUsageException("--concurrency must be at least 1.");
                }

                var reporter = CliHost.CreateReporter(parseResult);
                using var session = await CliHost.ConnectAsync(parseResult, cancellationToken);

                var selected = selection.Select(parseResult, session.Manifest)
                    .Where(entry => entry.Kind == AssetKind.Bundle)
                    .ToList();

                if (selected.Count == 0)
                {
                    Console.Error.WriteLine("no bundles matched the given selectors.");
                    return 1;
                }

                reporter.Phase($"{selected.Count} bundles to extract ({Format.Size(selected.Sum(e => e.Size))} encrypted)");

                if (parseResult.GetValue(dryRun))
                {
                    foreach (var entry in selected)
                    {
                        Console.WriteLine(entry.Path);
                    }

                    return 0;
                }

                Directory.CreateDirectory(destination);

                var options = new ExtractionOptions
                {
                    Textures = !parseResult.GetValue(noTextures),
                    Meshes = !parseResult.GetValue(noMeshes),
                    Vfx = !parseResult.GetValue(noVfx),
                    Materials = !parseResult.GetValue(noMaterials),
                };

                var writeBundles = parseResult.GetValue(keepBundles);
                var totals = new Totals();
                var failures = new FailureLog();

                await Parallel.ForEachAsync(
                    selected,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = parallelism,
                        CancellationToken = cancellationToken,
                    },
                    async (entry, token) =>
                    {
                        var bundleDirectory = Path.Combine(
                            destination,
                            entry.Path.Replace('/', Path.DirectorySeparatorChar));

                        try
                        {
                            var bundleBytes = await session.DownloadBundleAsync(entry, token).ConfigureAwait(false);

                            if (writeBundles)
                            {
                                Directory.CreateDirectory(bundleDirectory);
                                await File.WriteAllBytesAsync(
                                    Path.Combine(bundleDirectory, entry.LeafName + ".unity3d"),
                                    bundleBytes,
                                    token).ConfigureAwait(false);
                            }

                            using var bundle = UnityAssetBundle.Open(bundleBytes, entry.Path);
                            var result = BundleExtractor.Extract(bundle, bundleDirectory, options, reporter.Detail);

                            Interlocked.Add(ref totals.Textures, result.Textures);
                            Interlocked.Add(ref totals.Meshes, result.Meshes);
                            Interlocked.Add(ref totals.ParticleSystems, result.ParticleSystems);
                            Interlocked.Add(ref totals.Materials, result.Materials);
                            Interlocked.Add(ref totals.Bytes, result.BytesWritten);

                            reporter.Detail(
                                $"{entry.Path}: {result.Assets} assets, {result.Textures} textures, " +
                                $"{result.Meshes} meshes, {result.ParticleSystems} particle systems, " +
                                $"{result.Materials} materials");
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            failures.Add(entry.Path, ex.Message);
                            Reporter.Warn($"{entry.Path}: {ex.Message}");
                        }
                    }).ConfigureAwait(false);

                Console.WriteLine(
                    $"extracted {totals.Textures} textures, {totals.Meshes} meshes, " +
                    $"{totals.ParticleSystems} particle systems, {totals.Materials} materials " +
                    $"from {selected.Count} bundles ({Format.Size(totals.Bytes)})");
                Console.WriteLine($"output: {destination}");

                if (failures.Count > 0)
                {
                    failures.Print(Console.Error);
                    return 1;
                }

                return 0;
            }, parseResult.GetValue(GlobalOptions.Verbose)).ConfigureAwait(false);
        });

        return command;
    }

    private sealed class Totals
    {
        public int Textures;
        public int Meshes;
        public int ParticleSystems;
        public int Materials;
        public long Bytes;
    }
}
