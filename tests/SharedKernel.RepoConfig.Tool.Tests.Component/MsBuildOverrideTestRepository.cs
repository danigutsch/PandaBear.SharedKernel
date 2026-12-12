namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Creates repositories of MSBuild files and runs the verify-msbuild-overrides command against them.</summary>
internal static class MsBuildOverrideTestRepository
{
    /// <summary>The heading that precedes the findings on the standard error.</summary>
    public const string Heading = "MSBuild override verification failed:";

    /// <summary>Creates a Git repository with a version 1 configuration that holds and stages the files.</summary>
    public static async Task<TemporaryGitRepository> Create(params (string Path, string Content)[] files) =>
        await GherkinTestRepository.Create(TargetFrameworkTestRepository.Files(files), """{ "version": 1 }""");

    /// <summary>Runs <c>verify-msbuild-overrides</c> against the repository.</summary>
    public static async Task<TemporaryGitRepository.CommandResult> Run(TemporaryGitRepository repository) =>
        await repository.RunCommand(["verify-msbuild-overrides", "--root", repository.RootPath], TestContext.Current.CancellationToken);

    /// <summary>Returns the standard error lines of a run.</summary>
    public static string[] ErrorLines(TemporaryGitRepository.CommandResult result) => GherkinTestRepository.ErrorLines(result);
}
