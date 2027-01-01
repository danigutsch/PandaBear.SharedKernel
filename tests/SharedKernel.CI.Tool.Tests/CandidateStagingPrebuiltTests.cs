using System.Text;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Tests staging without a library checkout, as a prebuilt tool does: no SDK or Git check runs, and the pin still
/// decides which packages are staged.
/// </summary>
[TestScope(TestScope.Component)]
public sealed class CandidateStagingPrebuiltTests
{
    [Fact]
    public async Task Feed_staging_without_a_checkout_compares_no_global_JSON_and_runs_no_git()
    {
        // Arrange
        using var scope = new CandidateStagingScope();

        // WHY: Neither root has a usable SDK pin or checkout, which the checkout path refuses.
        File.Delete(Path.Combine(scope.Root, "global.json"));
        Directory.Delete(scope.LibraryRoot, recursive: true);
        var git = new CandidateGit();
        using var server = new FakeReleaseServer();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.ArgumentsWithoutCheckout(),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(git, server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        git.Calls.ShouldBeEmpty("Without a checkout there is no revision to read.");
        server.Requests.ShouldBeEmpty();
        Directory.GetFiles(scope.Output).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe([.. scope.PackageNames.Append("candidate.json").Order(StringComparer.Ordinal)]);
        var manifest = await File.ReadAllBytesAsync(Path.Combine(scope.Output, "candidate.json"), TestContext.Current.CancellationToken);
        manifest.ShouldBe(scope.Pin, "candidate.json is the pin's exact bytes.");
        result.Output.ShouldBe($"Staged {CandidateStagingScope.Version} in {scope.Output}: 2 packages added, 0 already present.\n");
        scope.ShouldHaveRemovedScratch();
    }

    [Fact]
    public async Task Release_staging_without_a_checkout_matches_the_release_manifest_and_downloads_the_packages()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        File.Delete(Path.Combine(scope.Root, "global.json"));
        var git = new CandidateGit();
        using var server = FakeReleaseServer.For(scope);

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.ArgumentsWithoutCheckout(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(git, server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        git.Calls.ShouldBeEmpty();
        server.Addresses[0].ShouldBe(FakeReleaseServer.ReleaseUrl("candidate.json"), "The release manifest is compared with the pin first.");
        foreach (var (name, content) in scope.Packages)
        {
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(content);
        }

        result.Output.ShouldContain("2 packages added, 0 already present.", StringComparison.Ordinal);
        scope.ShouldHaveRemovedScratch();
    }

    [Fact]
    public async Task Release_staging_without_a_checkout_refuses_a_release_of_another_revision()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var release = scope.CreatePin();
        release["libraryRevision"] = new string('e', 40);
        using var server = FakeReleaseServer.For(scope, Encoding.UTF8.GetBytes(release.ToJsonString()));

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.ArgumentsWithoutCheckout(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "does not match the pin: libraryRevision differs");
        server.Addresses.ShouldBe([FakeReleaseServer.ReleaseUrl("candidate.json")], "No package is downloaded for a mismatched release.");
        scope.ShouldHaveNoOutput();
    }

    [Fact]
    public async Task Feed_staging_without_a_checkout_refuses_a_package_that_differs_from_the_pin()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        await File.AppendAllTextAsync(Path.Combine(scope.Feed, scope.PackageNames[1]), "tampered", TestContext.Current.CancellationToken);

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.ArgumentsWithoutCheckout(),
            new ProcessLog().Run,
            CandidateStagingTestServices.Offline(new CandidateGit()),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, scope.PackageNames[1] + " does not match its pinned SHA-256 hash.");
        scope.ShouldHaveNoOutput("Packages move into the output only after every package is verified.");
        scope.ShouldHaveRemovedScratch();
    }

    [Fact]
    public async Task A_checkout_given_to_a_prebuilt_tool_still_has_its_global_JSON_compared()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        await File.WriteAllTextAsync(
            Path.Combine(scope.LibraryRoot, "global.json"),
            """{ "sdk": { "version": "10.0.401", "rollForward": "disable" } }""",
            TestContext.Current.CancellationToken);
        var git = new CandidateGit();
        using var server = FakeReleaseServer.For(scope);

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(git, server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "The consumer and the library must pin the same SDK");
        git.Calls.ShouldBeEmpty();
        server.Requests.ShouldBeEmpty("The SDK comparison precedes every request.");
        scope.ShouldHaveNoOutput();
    }
}
