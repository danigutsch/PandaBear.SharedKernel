using System.CommandLine;
using SharedKernel.CI.Forgejo;
using SharedKernel.CI.GitHub;
using SharedKernel.Forge;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands that stage a package candidate, move a repository to one, and pack its archive.</summary>
internal static class CandidateCommands
{
    /// <summary>The pin of a repository that follows the convention.</summary>
    public const string DefaultPin = ".config/sharedkernel-candidate.json";

    /// <summary>Adds the commands of a package candidate to <paramref name="root"/>.</summary>
    public static void Add(RootCommand root, string workingDirectory, CiToolServices services)
    {
        root.Subcommands.Add(CreateStage(workingDirectory, services));
        root.Subcommands.Add(CreateAdopt(workingDirectory, services));
        root.Subcommands.Add(CandidateToolCommand.Create(workingDirectory, services));
        root.Subcommands.Add(CreatePack(workingDirectory));
        AddToolAssets(root, workingDirectory);
    }

    /// <summary>Creates <c>stage-candidate</c>.</summary>
    private static Command CreateStage(string workingDirectory, CiToolServices services)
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
        var repositoryOption = new RepositoryOption("Repository on --forge whose v<version> release supplies the packages. Without it and --feed, the libraryRepository of the pin.");
        var feedOption = RepositoryCommandLine.PathOption("--feed", "Directory that holds the packages. Relative to the root.", "directory");
        var forgeOption = new ForgeOption("Forge that hosts --repository: github, or the address of a Forgejo instance, such as https://codeberg.org. Required unless --feed is given.");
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
            forgeOption,
            rootOption,
        };
        RequireSource(command, repositoryOption, feedOption, forgeOption);
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var feed = parseResult.GetValue(feedOption);
                var libraryRoot = parseResult.GetValue(libraryRootOption);
                var pin = Path.GetFullPath(parseResult.GetRequiredValue(pinOption), root);
                var repository = feed is null ? parseResult.GetValue(repositoryOption) ?? await PinnedRepository(pin, ct).ConfigureAwait(false) : null;
                var stager = new CandidateStager(services.Machine, services.CreateDownloadHandler, CiToolServices.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                };
                var release = ReleaseAssets(repository, parseResult.GetValue(forgeOption), services);
                using var disposable = release as IDisposable;
                await stager.Stage(
                    new CandidateStagingRequest(
                        root,
                        pin,
                        libraryRoot is null ? null : Path.GetFullPath(libraryRoot, root),
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                        feed is null ? null : Path.GetFullPath(feed, root)),
                    release, output, error, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Requires that <paramref name="command"/> names one source of the packages: a release of a forge, or a directory.</summary>
    public static void RequireSource(Command command, RepositoryOption repositoryOption, Option<string> feedOption, ForgeOption forgeOption) =>
        command.Validators.Add(result =>
        {
            var hasRepository = result.GetResult(repositoryOption) is not null;
            var hasFeed = result.GetResult(feedOption) is not null;
            var hasForge = result.GetResult(forgeOption) is not null;
            if (hasRepository && hasFeed)
            {
                result.AddError($"Options '{repositoryOption.Name}' and '{feedOption.Name}' cannot be combined.");
            }
            else if (!hasRepository && !hasFeed && !hasForge)
            {
                result.AddError($"Option '{repositoryOption.Name}' or '{feedOption.Name}' is required.");
            }

            if (hasRepository && !hasForge)
            {
                result.AddError($"Option '{repositoryOption.Name}' requires '{forgeOption.Name}'.");
            }
            else if (hasForge && hasFeed && !hasRepository)
            {
                result.AddError($"Option '{forgeOption.Name}' requires '{repositoryOption.Name}'.");
            }
        });

    /// <summary>Creates <c>adopt-candidate</c>.</summary>
    private static Command CreateAdopt(string workingDirectory, CiToolServices services)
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
        var repositoryOption = new RepositoryOption("Repository on --forge whose v<version> release supplies candidate.json and the packages. Without it, the libraryRepository of the current pin.");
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
        var forgeOption = new ForgeOption("Forge that hosts --repository: github, or the address of a Forgejo instance, such as https://codeberg.org.") { Required = true };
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
            forgeOption,
            rootOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var pin = Path.GetFullPath(parseResult.GetValue(pinOption) ?? DefaultPin, root);
                var repository = parseResult.GetValue(repositoryOption) ?? await PinnedRepository(pin, ct).ConfigureAwait(false);
                var forge = parseResult.GetRequiredValue(forgeOption);
                var solution = parseResult.GetValue(solutionOption);
                var adopter = new CandidateAdopter(services.Machine, services.CreateDownloadHandler, CiToolServices.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                };
                var release = ReleaseAssets(repository, forge, services)!;
                using var disposable = release as IDisposable;
                await adopter.Adopt(
                    new CandidateAdoptionRequest(
                        root,
                        parseResult.GetRequiredValue(versionOption),
                        pin,
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                        solution is null ? null : Path.GetFullPath(solution, root),
                        RevisionFiles(repository, forge),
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
    private static void AddToolAssets(Command root, string workingDirectory)
    {
        root.Subcommands.Add(ToolAssetCommands.CreatePack(workingDirectory));
        root.Subcommands.Add(ToolAssetCommands.CreateVerify(workingDirectory));
    }

    /// <summary>Creates <c>pack-candidate-archive</c>.</summary>
    private static Command CreatePack(string workingDirectory)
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
    private static Uri RevisionFiles(string repository, ForgeAddress forge) =>
        forge.Kind == ForgeKind.GitHub
            ? new Uri($"https://raw.githubusercontent.com/{repository}/")
            : new Uri($"{forge.Server.AbsoluteUri.TrimEnd('/')}/{repository}/raw/commit/");

    /// <summary>Returns the repository that the pin names.</summary>
    /// <exception cref="InvalidOperationException">The pin is missing or names no repository.</exception>
    public static async Task<string> PinnedRepository(string pin, CancellationToken ct) =>
        (File.Exists(pin) ? await CandidateStager.ReadRepository(pin, ct).ConfigureAwait(false) : null)
        ?? throw new InvalidOperationException($"The pin {pin} does not name libraryRepository. Name the repository with --repository.");

    /// <summary>Returns the release assets of a repository, or <see langword="null"/> without one. Lookups on Forgejo are anonymous, like the downloads.</summary>
    /// <exception cref="InvalidOperationException">A repository has no forge.</exception>
    public static IReleaseAssets? ReleaseAssets(string? repository, ForgeAddress? forge, CiToolServices services) =>
        repository is null ? null
        : forge switch
        {
            { Kind: ForgeKind.GitHub } => new GitHubReleaseAssets(repository),
            { Kind: ForgeKind.Forgejo } => new ForgejoReleaseAssets(services.CreateApiHandler(), forge.Server, repository, CiToolServices.UserAgent),
            _ => throw new InvalidOperationException("--repository requires --forge."),
        };
}
