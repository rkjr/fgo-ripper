using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace FgoRipper.Cli.Commands;

internal static class GamedataCommand
{
    public static Command Create()
    {
        var json = new Option<bool>("--json")
        {
            Description = "Emit JSON instead of a summary.",
        };

        var command = new Command(
            "gamedata",
            "Resolve the current release and report what was recovered from it.")
        {
            json,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            return await CliHost.RunAsync(async () =>
            {
                using var session = await CliHost.ConnectAsync(parseResult, cancellationToken);

                var summary = new
                {
                    region = session.Region.ToString().ToUpperInvariant(),
                    appVersion = session.AppVersion,
                    folderName = session.Gamedata.FolderName,
                    dataVersion = session.Gamedata.DataVersion,
                    updatedAt = session.Gamedata.UpdatedAt,
                    bundleKeyTypes = session.BundleKeys.Count,
                    manifestHeader = session.Manifest.Header,
                    entries = session.Manifest.Entries.Count,
                    bundles = session.Manifest.Bundles.Count(),
                    totalBytes = session.Manifest.TotalSize,
                };

                if (parseResult.GetValue(json))
                {
                    Console.WriteLine(JsonSerializer.Serialize(summary, CliHost.Json));
                    return 0;
                }

                Console.WriteLine($"region         {summary.region}");
                Console.WriteLine($"app version    {summary.appVersion}");
                Console.WriteLine($"release folder {summary.folderName}");
                var dataVersion = summary.dataVersion?.ToString(CultureInfo.InvariantCulture);
                var updated = summary.updatedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
                var stamp = dataVersion is null && updated is null
                    ? "unknown"
                    : $"{dataVersion ?? "unknown"}  ({updated ?? "unknown"})";

                Console.WriteLine($"data version   {stamp}");
                Console.WriteLine($"key types      {summary.bundleKeyTypes}");
                Console.WriteLine($"manifest       {summary.entries} entries, {summary.bundles} bundles, {Format.Size(summary.totalBytes)}");
                if (summary.manifestHeader is not null)
                {
                    Console.WriteLine($"manifest hdr   {summary.manifestHeader}");
                }

                return 0;
            }, parseResult.GetValue(GlobalOptions.Verbose)).ConfigureAwait(false);
        });

        return command;
    }
}
