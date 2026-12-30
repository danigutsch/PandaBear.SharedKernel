using System.CommandLine;
using SharedKernel.Forge;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the command that installs the tools of a manifest from a pinned candidate.</summary>
internal static class CandidateToolCommand
{
    private const string DefaultManifest = ".config/dotnet-tools.json";

    /// <summary>The exit code of a plan with a pending change.</summary>
    private const int PendingExitCode = 1;

    /// <summary>Creates <c>install-candidate-tools</c>.</summary>
    public static Command Create(string workingDirectory, CiToolServices services)
    {
        var pinOption = RepositoryCommandLine.PathOption(
            "--pin", $"Candidate manifest that pins the packages. Relative to the root. Without it, {CandidateCommands.DefaultPin}.", "file");
        var manifestOption = RepositoryCommandLine.PathOption(
            "--manifest", $"Tool manifest that names the tools and their versions. Relative to the root. Without it, {DefaultManifest}.", "file");
        var toolOption = new Option<string[]>("--tool")
        {
            Description = "Package ID of a tool to install. Repeat it for more tools. Without it, every PandaBear.SharedKernel tool of the manifest.",
            HelpName = "package-id",
        };
        var toolPathOption = RepositoryCommandLine.PathOption(
            "--tool-path", "Directory that receives the tools. Relative to the root. Without it, the directory of the account's global tools, ~/.dotnet/tools.", "directory");
        var outputOption = RepositoryCommandLine.PathOption("--output", "Local feed that receives the packages and candidate.json. Relative to the root.", "directory");
        outputOption.Required = true;
        var repositoryOption = new RepositoryOption("Repository on --forge whose v<version> release supplies the packages. Without it and --feed, the libraryRepository of the pin.");
        var feedOption = RepositoryCommandLine.PathOption("--feed", "Directory that holds the packages. Relative to the root.", "directory");
        var forgeOption = new ForgeOption("Forge that hosts --repository: github, or the address of a Forgejo instance, such as https://codeberg.org. Required unless --feed is given.");
        var forceOption = new Option<bool>("--force")
        {
            Description = "Stage the packages and install the tools. Without it the command only previews and exits with 1 when a tool differs.",
        };
        var rootOption = RepositoryCommandLine.CreateRootOption(workingDirectory);
        var command = new Command(
            "install-candidate-tools",
            "Install or update the tools of a .NET tool manifest from the packages of a pinned candidate, each verified against its pinned SHA-256 hash. Previews unless --force.")
        {
            pinOption,
            manifestOption,
            toolOption,
            toolPathOption,
            outputOption,
            repositoryOption,
            feedOption,
            forgeOption,
            forceOption,
            rootOption,
        };
        CandidateCommands.RequireSource(command, repositoryOption, feedOption, forgeOption);
        command.SetAction(async (parseResult, ct) =>
        {
            var current = true;
            var exitCode = await RepositoryCommandLine.Execute(
                parseResult,
                async (output, error) =>
                {
                    var root = rootOption.GetExistingDirectory(parseResult);
                    var feed = parseResult.GetValue(feedOption);
                    var pin = Path.GetFullPath(parseResult.GetValue(pinOption) ?? CandidateCommands.DefaultPin, root);
                    var repository = feed is null
                        ? parseResult.GetValue(repositoryOption) ?? await CandidateCommands.PinnedRepository(pin, ct).ConfigureAwait(false)
                        : null;
                    var stager = new CandidateStager(services.Machine, services.CreateDownloadHandler, CiToolServices.UserAgent)
                    {
                        Limits = services.DownloadLimits,
                        DownloadTimeProvider = services.DownloadTimeProvider,
                    };
                    var release = CandidateCommands.ReleaseAssets(repository, parseResult.GetValue(forgeOption), services);
                    using var disposable = release as IDisposable;
                    current = await new CandidateToolInstaller(services.Machine, stager).Install(
                        new CandidateToolRequest(
                            new CandidateStagingRequest(
                                root,
                                pin,
                                null,
                                Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                                feed is null ? null : Path.GetFullPath(feed, root)),
                            Path.GetFullPath(parseResult.GetValue(manifestOption) ?? DefaultManifest, root),
                            Path.GetFullPath(parseResult.GetValue(toolPathOption) ?? GlobalTools(), root),
                            parseResult.GetValue(toolOption) ?? [],
                            parseResult.GetValue(forceOption)),
                        release, output, error, ct).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false);
            return exitCode == 0 && !current ? PendingExitCode : exitCode;
        });
        return command;
    }

    private static string GlobalTools() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "tools");
}
