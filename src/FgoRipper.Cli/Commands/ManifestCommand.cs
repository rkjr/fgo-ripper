using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using FgoRipper.Core.Manifest;

namespace FgoRipper.Cli.Commands;

internal static class ManifestCommand
{
    public static Command Create()
    {
        var selection = new SelectionOptions();

        var json = new Option<bool>("--json")
        {
            Description = "Emit JSON.",
        };

        var command = new Command(
            "manifest",
            "List manifest entries without downloading bundles.");

        selection.AddTo(command);
        command.Add(json);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            return await CliHost.RunAsync(async () =>
            {
                using var session = await CliHost.ConnectAsync(parseResult, cancellationToken);

                if (selection.IsEmpty(parseResult))
                {
                    return PrintOverview(session, parseResult.GetValue(json));
                }

                var matches = selection.Select(parseResult, session.Manifest);

                return PrintMatches(
                    matches,
                    selection.Patterns(parseResult),
                    selection.Ids(parseResult),
                    parseResult.GetValue(json));
            }, parseResult.GetValue(GlobalOptions.Verbose)).ConfigureAwait(false);
        });

        return command;
    }

    private static int PrintOverview(FgoRipper.Core.FgoSession session, bool json)
    {
        var groups = session.Manifest.Entries
            .GroupBy(entry => TopFolder(entry.Path), StringComparer.Ordinal)
            .Select(group => new
            {
                folder = group.Key,
                entries = group.Count(),
                bytes = group.Sum(entry => entry.Size),
            })
            .OrderByDescending(group => group.bytes)
            .ToList();

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new
                {
                    total = session.Manifest.Entries.Count,
                    totalBytes = session.Manifest.TotalSize,
                    folders = groups,
                },
                CliHost.Json));

            return 0;
        }

        Console.WriteLine($"{Format.Pad("FOLDER", 28)}{Format.Pad("ENTRIES", 10)}SIZE");

        foreach (var group in groups)
        {
            Console.WriteLine($"{Format.Pad(group.folder, 28)}{Format.Pad(group.entries.ToString(CultureInfo.InvariantCulture), 10)}{Format.Size(group.bytes)}");
        }

        Console.WriteLine();
        Console.WriteLine(
            $"{session.Manifest.Entries.Count} entries, {Format.Size(session.Manifest.TotalSize)} total. " +
            "Narrow with --filter or --servant.");

        return 0;
    }

    private static int PrintMatches(
        IReadOnlyList<AssetBundleEntry> matches,
        IReadOnlyList<string> patterns,
        IReadOnlyList<string> ids,
        bool json)
    {
        if (json)
        {
            var payload = matches.Select(entry => new
            {
                path = entry.Path,
                size = entry.Size,
                kind = entry.Kind.ToString().ToLowerInvariant(),
                keyType = entry.KeyType,
                cdnFileName = entry.CdnFileName,
            });

            Console.WriteLine(JsonSerializer.Serialize(payload, CliHost.Json));
            return 0;
        }

        var selector = string.Join(
            ", ",
            patterns.Select(pattern => $"filter '{pattern}'").Concat(ids.Select(id => $"id '{id}'")));

        if (matches.Count == 0)
        {
            Console.Error.WriteLine($"no entries matched {selector}.");
            return 1;
        }

        Console.WriteLine($"{Format.Pad("PATH", 44)}{Format.Pad("KIND", 8)}{Format.Pad("SIZE", 10)}KEY");

        foreach (var entry in matches)
        {
            Console.WriteLine(
                $"{Format.Pad(entry.Path, 44)}{Format.Pad(entry.Kind.ToString().ToLowerInvariant(), 8)}" +
                $"{Format.Pad(Format.Size(entry.Size), 10)}{entry.KeyType ?? "-"}");
        }

        Console.WriteLine();
        Console.WriteLine($"{matches.Count} entries, {Format.Size(matches.Sum(entry => entry.Size))} total.");

        return 0;
    }

    private static string TopFolder(string path)
    {
        var separator = path.IndexOf('/', StringComparison.Ordinal);
        return separator < 0 ? "(root)" : path[..separator];
    }
}
