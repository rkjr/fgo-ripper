using System.CommandLine;
using FgoRipper.Core.Manifest;

namespace FgoRipper.Cli.Commands;

internal static class FetchCommand
{
    public static Command Create()
    {
        var output = new Option<string>("--out", ["-o"])
        {
            Description = "Directory to write decrypted .unity3d bundles into.",
            Required = true,
        };

        var selection = new SelectionOptions();

        var all = new Option<bool>("--all")
        {
            Description = "Allow an empty selector to fetch every bundle in the manifest (tens of GB).",
        };

        var concurrency = new Option<int>("--concurrency", ["-c"])
        {
            Description = "Parallel downloads.",
            DefaultValueFactory = _ => 16,
        };

        var force = new Option<bool>("--force")
        {
            Description = "Overwrite files that already exist.",
        };

        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "List what would be fetched and exit.",
        };

        var command = new Command("fetch", "Download and decrypt asset bundles.");

        command.Add(output);
        selection.AddTo(command);
        command.Add(all);
        command.Add(concurrency);
        command.Add(force);
        command.Add(dryRun);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            return await CliHost.RunAsync(async () =>
            {
                if (selection.IsEmpty(parseResult) && !parseResult.GetValue(all))
                {
                    throw new CliUsageException(
                        "refusing to fetch the whole manifest silently; pass --filter, --servant, or --all.");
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

                var totalBytes = selected.Sum(entry => entry.Size);
                reporter.Phase($"{selected.Count} bundles, {Format.Size(totalBytes)} to fetch");

                if (parseResult.GetValue(dryRun))
                {
                    foreach (var entry in selected)
                    {
                        Console.WriteLine($"{Format.Pad(entry.Path, 44)}{Format.Pad(Format.Size(entry.Size), 10)}{entry.CdnFileName}");
                    }

                    Console.WriteLine();
                    Console.WriteLine($"{selected.Count} bundles, {Format.Size(totalBytes)} total. Nothing was written.");
                    return 0;
                }

                Directory.CreateDirectory(destination);

                var counters = new Counters();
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
                        var target = ResolveTarget(destination, entry);

                        if (!parseResult.GetValue(force) && File.Exists(target) && new FileInfo(target).Length > 0)
                        {
                            Interlocked.Increment(ref counters.Skipped);
                            return;
                        }

                        try
                        {
                            var data = await session.DownloadBundleAsync(entry, token).ConfigureAwait(false);

                            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                            await File.WriteAllBytesAsync(target, data, token).ConfigureAwait(false);

                            Interlocked.Add(ref counters.Bytes, data.Length);
                            var done = Interlocked.Increment(ref counters.Completed);
                            reporter.Detail($"[{done}/{selected.Count}] {entry.Path} ({Format.Size(data.Length)})");
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            failures.Add(entry.Path, ex.Message);
                            Reporter.Warn($"{entry.Path}: {ex.Message}");
                        }
                    }).ConfigureAwait(false);

                Console.WriteLine(
                    $"wrote {counters.Completed} bundles ({Format.Size(Interlocked.Read(ref counters.Bytes))}), " +
                    $"skipped {counters.Skipped} existing, {failures.Count} failed");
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

    private static string ResolveTarget(string destination, AssetBundleEntry entry)
    {
        var relative = entry.Path.Replace('/', Path.DirectorySeparatorChar) + ".unity3d";
        var target = Path.GetFullPath(Path.Combine(destination, relative));

        // Manifest paths are server-controlled text; never let one escape the output directory.
        if (!target.StartsWith(destination, StringComparison.Ordinal))
        {
            throw new FgoRipper.Core.FgoFormatException(
                $"manifest path '{entry.Path}' resolves outside the output directory.");
        }

        return target;
    }

    private sealed class Counters
    {
        public long Completed;
        public long Bytes;
        public long Skipped;
    }
}
