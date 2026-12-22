using System.CommandLine;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands that pack the files of a built tool for a release and verify a download of them.</summary>
internal static class ToolAssetCommands
{
    /// <summary>Creates <c>pack-tool-assets</c>.</summary>
    public static Command CreatePack(string workingDirectory)
    {
        var inputOption = RepositoryCommandLine.PathOption("--input", "Directory of published tool files, files only. Relative to the current directory.", "directory");
        inputOption.Required = true;
        var outputOption = RepositoryCommandLine.PathOption("--output", $"Directory that receives the archive and {ToolAssets.ManifestFileName}. Relative to the current directory.", "directory");
        outputOption.Required = true;
        var versionOption = new Option<string>("--version") { Description = "Package version of the candidate the tool belongs to.", HelpName = "version", Required = true };
        var revisionOption = new Option<string>("--revision") { Description = "Library commit the tool was built from, as 40 lowercase hexadecimal characters.", HelpName = "sha", Required = true };
        var platformOption = new Option<string>("--platform") { Description = "Runtime identifier of the files, such as linux-x64.", HelpName = "rid", Required = true };
        var command = new Command(
            "pack-tool-assets",
            $"Write the files of a built tool as one reproducible archive and {ToolAssets.ManifestFileName}, which record their SHA-256 hashes, for a release to publish beside a candidate's packages.")
        {
            inputOption,
            outputOption,
            versionOption,
            revisionOption,
            platformOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) => await ToolAssets.Pack(
                Path.GetFullPath(parseResult.GetRequiredValue(inputOption), workingDirectory),
                Path.GetFullPath(parseResult.GetRequiredValue(outputOption), workingDirectory),
                parseResult.GetRequiredValue(versionOption),
                parseResult.GetRequiredValue(revisionOption),
                parseResult.GetRequiredValue(platformOption),
                output,
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-tool-assets</c>.</summary>
    public static Command CreateVerify(string workingDirectory)
    {
        var manifestOption = RepositoryCommandLine.PathOption("--manifest", $"The {ToolAssets.ManifestFileName} of the release. Relative to the current directory.", "file");
        manifestOption.Required = true;
        var archiveOption = RepositoryCommandLine.PathOption("--archive", "The downloaded archive. Relative to the current directory.", "file");
        archiveOption.Required = true;
        var sha256Option = new Option<string>("--sha256") { Description = "SHA-256 hash that the consumer pinned for the archive. Without it the archive is checked against the manifest only.", HelpName = "hash" };
        var command = new Command(
            "verify-tool-assets",
            "Verify that a downloaded tool archive is the one the manifest lists, that each file in it matches its recorded hash, and, with --sha256, that it is the archive the consumer pinned.")
        {
            manifestOption,
            archiveOption,
            sha256Option,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) => await ToolAssets.Verify(
                Path.GetFullPath(parseResult.GetRequiredValue(manifestOption), workingDirectory),
                Path.GetFullPath(parseResult.GetRequiredValue(archiveOption), workingDirectory),
                parseResult.GetValue(sha256Option),
                output,
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }
}
