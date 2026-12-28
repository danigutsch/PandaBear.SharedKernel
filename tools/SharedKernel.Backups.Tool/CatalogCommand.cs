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
            CreateShow(workingDirectory),
        };

    private static Command CreateCheck(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Command command = new("check", "Compare the catalog with the declared backups and their excludes. Reads no backup.") { root };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var directory = root.GetExistingDirectory(parseResult);
                var configuration = await BackupsConfiguration.Read(directory, cancellationToken).ConfigureAwait(false);
                var catalog = await BackupCatalog.Read(directory, cancellationToken).ConfigureAwait(false);
                var findings = await catalog.Check(directory, configuration, host.Checks.Home, cancellationToken).ConfigureAwait(false);
                return await BackupsCommandLine.Report(output, findings).ConfigureAwait(false);
            }).ConfigureAwait(false));
        return command;
    }

    private static Command CreateShow(string workingDirectory)
    {
        RootOption root = new(workingDirectory);
        Argument<string> platform = new("platform") { Description = "The platform of the entry." };
        platform.AcceptOnlyFromAmong("linux", "windows");
        Argument<string> name = new("name") { Description = "The name of the entry." };
        Command command = new("show", "Print one entry of the catalog.") { platform, name, root };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var catalog = await BackupCatalog.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var (wantedPlatform, wantedName) = (parseResult.GetRequiredValue(platform), parseResult.GetRequiredValue(name));
                var entry = catalog.Entries.FirstOrDefault(entry => entry.Platform == wantedPlatform && entry.Name == wantedName)
                    ?? throw new InvalidOperationException($"{BackupCatalog.RelativePath} has no entry {wantedName} for {wantedPlatform}.");
                await Write(output, entry).ConfigureAwait(false);
                return ToolExitCodes.Success;
            }).ConfigureAwait(false));
        return command;
    }

    private static async Task Write(TextWriter output, BackupCatalogEntry entry)
    {
        (string Label, string? Value)[] properties =
        [
            ("name", entry.Name),
            ("platform", entry.Platform),
            ("path", entry.Path),
            ("source", entry.Source),
            ("recovery", entry.Recovery),
            ("declaration", entry.Declaration),
        ];
        foreach (var (label, value) in properties.Where(static property => property.Value is not null))
        {
            await BackupsCommandLine.WriteLines(output, $"{label}: {value}").ConfigureAwait(false);
        }
    }
}
