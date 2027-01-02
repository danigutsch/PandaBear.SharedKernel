using System.CommandLine;
using SharedKernel.Forge;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the command that stages pinned candidates.</summary>
internal static class StageCandidateCommand
{
    /// <summary>Creates <c>stage-candidate</c>.</summary>
    public static Command Create(string workingDirectory, CiServices services)
    {
        var pinOption = CreatePinOption();
        var libraryRootOption = RepositoryCommandLine.PathOption(
            "--library-root",
            "Clean SharedKernel checkout, at its top level, of the pinned revision, whose SDK pin must match the root's. Give it when this tool is built from that checkout; a prebuilt tool needs none. Relative to the root.",
            "path");
        var outputOption = RepositoryCommandLine.PathOption("--output", "Local feed that receives the packages and candidate.json. Relative to the root.", "directory");
        outputOption.Required = true;
        var repositoryOption = new RepositoryOption("Repository on --forge whose v<version> release supplies the packages. Without it and --feed, the libraryRepository of each pin.");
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
        CandidateCommands.RequireSource(command, repositoryOption, feedOption, forgeOption);
        RefuseOneSourceForSeveralPins(command, pinOption, repositoryOption, libraryRootOption);
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var feed = parseResult.GetValue(feedOption);
                var libraryRoot = parseResult.GetValue(libraryRootOption);
                var pins = parseResult.GetRequiredValue(pinOption).Select(pin => Path.GetFullPath(pin, root)).ToArray();
                if (pins.Length > 1)
                {
                    await CandidateStager.VerifyTogether(pins, ct).ConfigureAwait(false);
                }

                var stager = new CandidateStager(services.Machine, services.CreateDownloadHandler, services.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                };
                foreach (var pin in pins)
                {
                    var repository = feed is null ? parseResult.GetValue(repositoryOption) ?? await CandidateCommands.PinnedRepository(pin, ct).ConfigureAwait(false) : null;
                    var release = CandidateCommands.ReleaseAssets(repository, parseResult.GetValue(forgeOption), services);
                    using var disposable = release as IDisposable;
                    var request = new CandidateStagingRequest(
                        root,
                        pin,
                        libraryRoot is null ? null : Path.GetFullPath(libraryRoot, root),
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), root),
                        feed is null ? null : Path.GetFullPath(feed, root));
                    await stager.Stage(
                        pins.Length == 1 ? request : request with { ManifestName = Path.GetFileName(pin) }, release, output, error, ct).ConfigureAwait(false);
                }
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string[]> CreatePinOption()
    {
        var option = new Option<string[]>("--pin")
        {
            Description = "Candidate manifest that pins the library revision, the package version, and the package hashes. Repeat it to stage several candidates, none of which may provide a package of another. Relative to the root.",
            HelpName = "file",
            Required = true,
        };
        option.Validators.Add(static result =>
        {
            if (result.Tokens.Any(static token => string.IsNullOrWhiteSpace(token.Value)))
            {
                result.AddError($"{result.Option.Name} requires a path.");
            }
        });
        return option;
    }

    /// <summary>Refuses an option that names the source of one candidate beside several pins.</summary>
    private static void RefuseOneSourceForSeveralPins(Command command, Option<string[]> pinOption, params Option[] sources) =>
        command.Validators.Add(result =>
        {
            if (result.GetResult(pinOption) is { Tokens.Count: > 1 })
            {
                foreach (var option in sources.Where(option => result.GetResult(option) is not null))
                {
                    result.AddError($"Option '{option.Name}' names the source of one candidate and cannot be combined with several '{pinOption.Name}'.");
                }
            }
        });
}
