using System.CommandLine;

namespace FgoRipper.Cli;

/// <summary>Options that apply to every subcommand.</summary>
internal static class GlobalOptions
{
    public static readonly Option<string> Region = new("--region", ["-r"])
    {
        Description = "Server region to talk to: jp, na or cn.",
        DefaultValueFactory = _ => "jp",
        Recursive = true,
    };

    public static readonly Option<string?> AppVersion = new("--app-ver", [])
    {
        Description = "Client version to request instead of discovering it.",
        Recursive = true,
    };

    public static readonly Option<bool> Verbose = new("--verbose", ["-v"])
    {
        Description = "Show per-item progress and extra detail.",
        Recursive = true,
    };

    public static readonly Option<bool> NoCache = new("--no-cache", [])
    {
        Description = "Ignore the cached gamedata and re-download it (roughly 18 MB).",
        Recursive = true,
    };

    public static readonly Option<bool> Quiet = new("--quiet", ["-q"])
    {
        Description = "Suppress progress output; results still go to stdout.",
        Recursive = true,
    };

    public static void AddTo(Command command)
    {
        command.Add(Region);
        command.Add(AppVersion);
        command.Add(Verbose);
        command.Add(NoCache);
        command.Add(Quiet);
    }
}
