using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>catalog check</c> and <c>catalog show</c>.</summary>
internal static class CatalogCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host) =>
        new("catalog", $"What {BackupCatalog.RelativePath} says about where a new machine gets its files from.")
        {
            CreateCheck(workingDirectory, host),
            CreateShow(workingDirectory, host),
        };

    private static Command CreateCheck(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        var inventory = CreateInventoryOption();
        Command command = new("check", "Compare the catalog with the declared backups and their excludes. Reads no backup.") { root, inventory };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var directory = root.GetExistingDirectory(parseResult);
                var configuration = await BackupsConfiguration.Read(directory, cancellationToken).ConfigureAwait(false);
                var catalog = await Read(directory, host, parseResult.GetValue(inventory), cancellationToken).ConfigureAwait(false);
                var findings = await catalog.Check(directory, configuration, cancellationToken).ConfigureAwait(false);
                return await BackupsCommandLine.Report(output, findings).ConfigureAwait(false);
            }).ConfigureAwait(false));
        return command;
    }

    private static Command CreateShow(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        var inventory = CreateInventoryOption();
        Argument<string> platform = new("platform") { Description = "The platform of the entry. An entry of linux is also for wsl, unless wsl has its own." };
        platform.AcceptOnlyFromAmong("linux", "wsl", "windows", "macos", "android");
        Argument<string> name = new("name") { Description = "The name of the entry." };
        Command command = new("show", "Print what the catalog says about one name.") { platform, name, root, inventory };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var hasInventory = parseResult.GetValue(inventory);
                var catalog = await Read(root.GetExistingDirectory(parseResult), host, hasInventory, cancellationToken).ConfigureAwait(false);
                var (wantedPlatform, wantedName) = (parseResult.GetRequiredValue(platform), parseResult.GetRequiredValue(name));
                var properties = catalog.Describe(wantedPlatform, wantedName);
                if (properties.Count == 0)
                {
                    throw new InvalidOperationException($"{(hasInventory ? "The catalog and the inventory have" : $"{BackupCatalog.RelativePath} has")} no entry {wantedName} for {wantedPlatform}.");
                }

                foreach (var (label, value) in properties)
                {
                    await BackupsCommandLine.WriteLines(output, $"{label}: {value}").ConfigureAwait(false);
                }

                return ToolExitCodes.Success;
            }).ConfigureAwait(false));
        return command;
    }

    private static Option<bool> CreateInventoryOption() => new("--inventory-stdin")
    {
        Description = "Read the private inventory from standard input and add it to the catalog.",
    };

    private static async Task<BackupCatalog> Read(string directory, BackupsHost host, bool hasInventory, CancellationToken cancellationToken)
    {
        var catalog = await BackupCatalog.Read(directory, cancellationToken).ConfigureAwait(false);
        if (!hasInventory)
        {
            return catalog;
        }

        var input = host.OpenInput() ?? throw new InvalidOperationException("--inventory-stdin reads a JSON document from standard input. Pipe it to the command.");
        await using (input.ConfigureAwait(false))
        {
            return await catalog.AddInventory(input, cancellationToken).ConfigureAwait(false);
        }
    }
}
