using System.CommandLine;
using FgoRipper.Cli;
using FgoRipper.Cli.Commands;

var root = new RootCommand("Download and decrypt Fate/Grand Order asset bundles from the public CDN.")
{
    HelpName = "fgo-ripper",
};

GlobalOptions.AddTo(root);

root.Add(GamedataCommand.Create());
root.Add(ManifestCommand.Create());
root.Add(FetchCommand.Create());
root.Add(ExtractCommand.Create());

return await root.Parse(args).InvokeAsync();
