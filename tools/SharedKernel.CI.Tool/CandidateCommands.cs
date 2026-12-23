using System.CommandLine;
using SharedKernel.CI.Forgejo;
using SharedKernel.CI.GitHub;
using SharedKernel.CommandLine;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands that stage a package candidate and pack its archive.</summary>
internal static class CandidateCommands
{
    /// <summary>Creates <c>stage-candidate</c>.</summary>
    public static Command CreateStage(string workingDirectory, CiToolServices services)
    {
        var pinOption = RepositoryCommandLine.PathOption(
            "--pin", "Candidate manifest that pins the library revision, the package version, and the package hashes. Relative to the root.", "file");
        pinOption.Required = true;
        var libraryRootOption = RepositoryCommandLine.PathOption(
            "--library-root",
            "Clean SharedKernel checkout, at its top level, of the pinned revision, whose SDK pin must match the root's. Give it when this tool is built from that checkout; a prebuilt tool needs none. Relative to the root.",
            "path");
        var outputOption = RepositoryCommandLine.PathOption("--output", "Local feed that receives the packages and candidate.json. Relative to the root.", "directory");
        outputOption.Required = true;
        var repositoryOption = new RepositoryOption("GitHub repository whose v<version> release supplies the packages.");
        var feedOption = RepositoryCommandLine.PathOption("--feed", "Directory that holds the packages. Relative to the root.", "directory");
        var forgejoOption = new ForgejoOption("Forgejo instance, such as https://codeberg.org, whose --repository release supplies the packages instead of GitHub's.");
        var rootOption = RepositoryCommandLine.CreateRootOption(workingDirectory);
        var command = new Command(
            "stage-candidate",
            "Verify a pinned candidate, against a clean library checkout when --library-root names one, then stage its packages from a release or a directory in a local feed.")
        {
            pinOption,
            libraryRootOption,
            outputOption,
            repositoryOption,
            feedOption,
            forgejoOption,
            rootOption,
        };
        command.Validators.Add(result =>
        {
            var hasRepository = result.GetResult(repositoryOption) is not null;
            if (hasRepository == (result.GetResult(feedOption) is not null))
            {
                result.AddError(hasRepository
                    ? $"Options '{repositoryOption.Name}' and '{feedOption.Name}' cannot be combined."
                    : $"Option '{repositoryOption.Name}' or '{feedOption.Name}' is required.");
            }

            if (result.GetResult(forgejoOption) is not null && !hasRepository)
            {
                result.AddError($"Option '{forgejoOption.Name}' requires '{repositoryOption.Name}'.");
            }
        });
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var feed = parseResult.GetValue(feedOption);
                var libraryRoot = parseResult.GetValue(libraryRootOption);
                var stager = new CandidateStager(services.Machine, services.CreateDownloadHandler, CiToolServices.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                };
                var release = ReleaseAssets(parseResult.GetValue(repositoryOption), parseResult.GetValue(forgejoOption), services);
                using var disposable = release as IDisposable;
                await stager.Stage(
                    new CandidateStagingRequest(
                        root,
                        Path.GetFullPath(parseResult.GetRequiredValue(pinOption), root),
                        libraryRoot is null ? null : Path.GetFullPath(libraryRoot, root),
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                        feed is null ? null : Path.GetFullPath(feed, root)),
                    release,
                    output,
                    error,
                    ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Adds <c>pack-tool-assets</c> and <c>verify-tool-assets</c>, which publish and check the files of a built tool beside a candidate, to <paramref name="root"/>.</summary>
    /// <param name="root">The root command.</param>
    /// <param name="workingDirectory">The directory that relative paths resolve against.</param>
    public static void AddToolAssets(Command root, string workingDirectory)
    {
        root.Subcommands.Add(ToolAssetCommands.CreatePack(workingDirectory));
        root.Subcommands.Add(ToolAssetCommands.CreateVerify(workingDirectory));
    }

    /// <summary>Creates <c>pack-candidate-archive</c>.</summary>
    public static Command CreatePack(string workingDirectory)
    {
        var candidateOption = RepositoryCommandLine.PathOption(
            "--candidate", "Directory that holds candidate.json and the packages it lists. Relative to the current directory.", "directory");
        candidateOption.Required = true;
        var outputOption = RepositoryCommandLine.PathOption(
            "--output",
            $"Archive file to write. Relative to the current directory. Without it, {CandidateArchive.FileName} in the candidate directory.",
            "file");
        var command = new Command(
            "pack-candidate-archive",
            $"Verify the packages of a candidate against candidate.json, then write them as one reproducible archive, {CandidateArchive.FileName}, that a release publishes beside them.")
        {
            candidateOption,
            outputOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) =>
            {
                var candidate = Path.GetFullPath(parseResult.GetRequiredValue(candidateOption), workingDirectory);
                var archive = parseResult.GetValue(outputOption) is { } path
                    ? Path.GetFullPath(path, workingDirectory)
                    : Path.Combine(candidate, CandidateArchive.FileName);
                await CandidateArchive.Pack(candidate, archive, output, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    // Release lookups on Forgejo are anonymous, like the downloads.
    private static IReleaseAssets? ReleaseAssets(string? repository, Uri? forgejo, CiToolServices services) =>
        repository is null ? null
        : forgejo is null ? new GitHubReleaseAssets(repository)
        : new ForgejoReleaseAssets(services.CreateApiHandler(), forgejo, repository, CiToolServices.UserAgent);
}
