using System.Collections.Concurrent;
using System.CommandLine;
using System.Text.Json;
using FgoRipper.Core;
using FgoRipper.Core.Manifest;

namespace FgoRipper.Cli;

/// <summary>Bad command-line input. Reported as a usage error rather than a failure.</summary>
internal sealed class CliUsageException(string message) : Exception(message);

/// <summary>Progress goes to stderr so stdout stays machine-readable.</summary>
internal sealed class Reporter(bool quiet, bool verbose)
{
    public void Phase(string message)
    {
        if (!quiet)
        {
            Console.Error.WriteLine($"==> {message}");
        }
    }

    public void Detail(string message)
    {
        if (!quiet && verbose)
        {
            Console.Error.WriteLine($"    {message}");
        }
    }

    public static void Warn(string message) => Console.Error.WriteLine($"warning: {message}");
}

internal static class Format
{
    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024.0):0.0} MB",
        _ => $"{bytes / (1024.0 * 1024.0 * 1024.0):0.00} GB",
    };

    public static string Pad(string text, int width)
        => text.Length >= width ? text : text.PadRight(width);
}

internal static class CliHost
{
    public static JsonSerializerOptions Json { get; } = new()
    {
        WriteIndented = true,
    };

    /// <summary>Runs a command body, turning known failures into exit codes and messages.</summary>
    public static async Task<int> RunAsync(Func<Task<int>> body, bool verbose = false)
    {
        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (CliUsageException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            Console.Error.WriteLine("run 'fgo-ripper --help' for usage.");
            return 2;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("cancelled.");
            return 130;
        }
        catch (FgoException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
        catch (HttpRequestException ex)
        {
            Console.Error.WriteLine($"error: network request failed: {ex.Message}");
            return 1;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            // Stack traces are diagnostics; print them only with --verbose.
            Console.Error.WriteLine($"error: unexpected failure: {ex.Message}");

            if (verbose)
            {
                Console.Error.WriteLine(ex);
            }

            return 1;
        }
    }

    public static FgoRegion ParseRegion(System.CommandLine.ParseResult parseResult)
    {
        var raw = parseResult.GetValue(GlobalOptions.Region) ?? "jp";

        return raw.ToLowerInvariant() switch
        {
            "jp" or "japan" => FgoRegion.Jp,
            "na" or "en" or "usa" => FgoRegion.Na,
            "cn" or "china" => FgoRegion.Cn,
            _ => throw new CliUsageException($"unknown region '{raw}'; expected jp, na or cn."),
        };
    }

    public static Reporter CreateReporter(System.CommandLine.ParseResult parseResult) => new(
        quiet: parseResult.GetValue(GlobalOptions.Quiet),
        verbose: parseResult.GetValue(GlobalOptions.Verbose));

    public static Task<FgoSession> ConnectAsync(
        System.CommandLine.ParseResult parseResult,
        CancellationToken cancellationToken)
    {
        var reporter = CreateReporter(parseResult);
        var region = ParseRegion(parseResult);

        var options = new FgoSessionOptions
        {
            AppVersion = parseResult.GetValue(GlobalOptions.AppVersion),
            UseCache = !parseResult.GetValue(GlobalOptions.NoCache),
            Report = reporter.Phase,
        };

        reporter.Phase($"connecting to {region} server");

        return FgoSession.ConnectAsync(region, options, cancellationToken);
    }
}

/// <summary>The <c>--filter</c>/<c>--servant</c> pair every selection command accepts.</summary>
internal sealed class SelectionOptions
{
    private readonly Option<string[]> _filter = new("--filter", ["-f"])
    {
        Description = "Wildcard over manifest paths, e.g. 'NoblePhantasm/*'. Repeatable.",
    };

    private readonly Option<string[]> _servant = new("--servant", ["-s"])
    {
        Description = "Match entries whose last path segment is this id, e.g. 704000. Repeatable.",
    };

    public void AddTo(Command command)
    {
        command.Add(_filter);
        command.Add(_servant);
    }

    public string[] Patterns(ParseResult parseResult) => parseResult.GetValue(_filter) ?? [];

    public string[] Ids(ParseResult parseResult) => parseResult.GetValue(_servant) ?? [];

    public bool IsEmpty(ParseResult parseResult)
        => Patterns(parseResult).Length == 0 && Ids(parseResult).Length == 0;

    public IReadOnlyList<AssetBundleEntry> Select(ParseResult parseResult, AssetStorage manifest)
        => manifest.Select(Patterns(parseResult), Ids(parseResult));
}

/// <summary>Collects per-bundle failures from parallel workers so they report once, at the end.</summary>
internal sealed class FailureLog
{
    private readonly ConcurrentQueue<(string Path, string Error)> _items = new();

    public int Count => _items.Count;

    public void Add(string path, string error) => _items.Enqueue((path, error));

    public void Print(TextWriter writer)
    {
        writer.WriteLine($"{_items.Count} bundle(s) failed:");
        foreach (var (path, error) in _items)
        {
            writer.WriteLine($"  {path}: {error}");
        }
    }
}
