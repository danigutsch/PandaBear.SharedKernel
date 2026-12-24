using System.CommandLine;
using SharedKernel.CI.Forgejo;
using SharedKernel.CI.GitHub;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands that stage a package candidate, move a repository to one, and pack its archive.</summary>
internal static class CandidateCommands
{
    private const string DefaultPin = ".config/sharedkernel-candidate.json";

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

    /// <summary>Creates <c>adopt-candidate</c>.</summary>
    public static Command CreateAdopt(string workingDirectory, CiToolServices services)
    {
        var versionOption = new Option<string>("--version")
        {
            Description = "Package version of the candidate, without the v of its release tag, such as 1.0.0-alpha.1.1.",
            HelpName = "version",
            Required = true,
        };
        versionOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string>() is { } version && !RepositoryCommandLine.PackageVersion().IsMatch(version))
            {
                result.AddError(
                    $"--version requires a package version without the v of its tag and without build metadata, such as 1.0.0-alpha.1.1: {ControlCharacters.Escape(version)}.");
            }
        });
        var repositoryOption = new RepositoryOption("GitHub repository whose v<version> release supplies candidate.json and the packages.") { Required = true };
        var outputOption = RepositoryCommandLine.PathOption(
            "--output", "Local feed that receives the packages and candidate.json: the one NuGet.Config maps the packages to. Relative to the root.", "directory");
        outputOption.Required = true;
        var pinOption = RepositoryCommandLine.PathOption(
            "--pin", $"Candidate manifest that the repository pins, which receives the release's candidate.json. Relative to the root. Without it, {DefaultPin}.", "file");
        var solutionOption = RepositoryCommandLine.PathOption(
            "--solution", "Solution whose lock files are regenerated. Relative to the root. Without it, the only solution at the root.", "file");
        var forceOption = new Option<bool>("--force")
        {
            Description = "Stage the packages and write the files that the preview lists. Without it the command only previews.",
        };
        var forgejoOption = new ForgejoOption("Forgejo instance, such as https://codeberg.org, whose --repository release supplies the candidate instead of GitHub's.");
        var rootOption = RepositoryCommandLine.CreateRootOption(workingDirectory);
        var command = new Command(
            "adopt-candidate",
            "Move the repository to a published candidate: take the pin from the release, stage the verified packages, set the version in Directory.Packages.props and the SharedKernel tools of .config/dotnet-tools.json, and regenerate the lock files of the solution and of every publish profile. Previews unless --force. Commits nothing.")
        {
            versionOption,
            repositoryOption,
            outputOption,
            pinOption,
            solutionOption,
            forceOption,
            forgejoOption,
            rootOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var repository = parseResult.GetRequiredValue(repositoryOption);
                var forgejo = parseResult.GetValue(forgejoOption);
                var solution = parseResult.GetValue(solutionOption);
                var adopter = new CandidateAdopter(services.Machine, services.CreateDownloadHandler, CiToolServices.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                };
                var release = ReleaseAssets(repository, forgejo, services)!;
                using var disposable = release as IDisposable;
                await adopter.Adopt(
                    new CandidateAdoptionRequest(
                        root,
                        parseResult.GetRequiredValue(versionOption),
                        Path.GetFullPath(parseResult.GetValue(pinOption) ?? DefaultPin, root),
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                        solution is null ? null : Path.GetFullPath(solution, root),
                        RevisionFiles(repository, forgejo),
                        parseResult.GetValue(forceOption)),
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

    /// <summary>
    /// Returns the address under which the forge serves a file of a revision without credentials:
    /// <c>https://raw.githubusercontent.com/&lt;owner&gt;/&lt;name&gt;/</c> on GitHub and
    /// <c>&lt;instance&gt;/&lt;owner&gt;/&lt;name&gt;/raw/commit/</c> on Forgejo.
    /// </summary>
    private static Uri RevisionFiles(string repository, Uri? forgejo) =>
        forgejo is null
            ? new Uri($"https://raw.githubusercontent.com/{repository}/")
            : new Uri($"{forgejo.AbsoluteUri.TrimEnd('/')}/{repository}/raw/commit/");

    // Release lookups on Forgejo are anonymous, like the downloads.
    private static IReleaseAssets? ReleaseAssets(string? repository, Uri? forgejo, CiToolServices services) =>
        repository is null ? null
        : forgejo is null ? new GitHubReleaseAssets(repository)
        : new ForgejoReleaseAssets(services.CreateApiHandler(), forgejo, repository, CiToolServices.UserAgent);
}
