namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Creates Git repositories of staged MSBuild files and the findings that <see cref="MsBuildOverrideVerifier"/> reports for them.</summary>
internal static class MsBuildOverrideRepository
{
    private const string VersionRemedy =
        "Declare the version in Directory.Packages.props, or justify the exception in a '<!-- version-override: <reason> -->' comment directly above it.";

    /// <summary>Returns the finding for a package version that nothing justifies.</summary>
    /// <param name="path">The repository-relative path of the file.</param>
    /// <param name="line">The line of the element that sets the version.</param>
    /// <param name="identity">The quoted package identity followed by a space, or an empty string when the reference names none.</param>
    /// <param name="setting">The setting, <c>Version</c> or <c>VersionOverride</c>.</param>
    public static VerificationIssue VersionIssue(string path, int line, string identity, string setting) =>
        new(path, $"Line {line}: PackageReference {identity}sets {setting}. {VersionRemedy}");

    /// <summary>Creates a Git repository that holds and stages the files.</summary>
    /// <param name="files">The repository-relative paths and contents of the files.</param>
    public static async Task<TemporaryGitRepository> Create(params (string Path, string Content)[] files)
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new TemporaryGitRepository();
        try
        {
            await repository.Initialize(ct);
            foreach (var (path, content) in files)
            {
                repository.WriteText(path, content);
            }

            await repository.RunGit(["add", "--", .. files.Select(static file => file.Path)], ct);
            return repository;
        }
        catch
        {
            repository.Dispose();
            throw;
        }
    }
}
