using SharedKernel.Testing.Packaging;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Packs <c>PandaBear.SharedKernel.GovernedLiterals.Build</c> into a temporary local NuGet feed for package consumption tests.
/// </summary>
public sealed class GovernedLiteralsPackageFeedFixture : IAsyncLifetime
{
    private const string PackageProject = "src/SharedKernel/SharedKernel.GovernedLiterals.Build/SharedKernel.GovernedLiterals.Build.csproj";

    private readonly TemporaryDirectory _directory = new();
    private string _repositoryRoot = null!;
    private string _feedPath = null!;

    /// <summary>
    /// Gets the unique prerelease version of the packed package.
    /// </summary>
    public string PackageVersion { get; } = $"1.0.0-test-{Guid.NewGuid():N}";

    /// <summary>
    /// Creates a consumption workspace for the named project that restores the package from this feed.
    /// </summary>
    /// <param name="projectName">The project name used inside the workspace.</param>
    /// <returns>The workspace; dispose it after the test.</returns>
    internal PackageConsumptionWorkspace CreateWorkspace(string projectName) =>
        new(_repositoryRoot, _feedPath, PackageVersion, projectName);

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        _repositoryRoot = RepositoryRoot.Locate("SharedKernel.slnx");
        _feedPath = Path.Combine(_directory.Path, "feed");
        Directory.CreateDirectory(_feedPath);
        _ = await DotNetCli.Pack(_repositoryRoot, Path.Combine(_repositoryRoot, PackageProject), PackageVersion, _feedPath, Path.Combine(_directory.Path, "artifacts"));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _directory.Dispose();
        return ValueTask.CompletedTask;
    }
}
