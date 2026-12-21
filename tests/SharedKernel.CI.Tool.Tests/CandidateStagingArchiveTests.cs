using System.Formats.Tar;
using System.Net;
using System.Security.Cryptography;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Tests that staging from a release takes the packages from the release's one archive first, treats the archive as
/// untrusted input, and downloads each package that the archive did not supply.
/// </summary>
public sealed class CandidateStagingArchiveTests
{
    [Fact]
    public async Task An_archive_supplies_every_missing_package_in_one_download()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(CandidateTar.Of(scope));

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        server.Addresses.ShouldBe(
            [
                FakeReleaseServer.ReleaseUrl("candidate.json"),
                FakeReleaseServer.ReleaseUrl(CandidateArchive.FileName),
                FakeReleaseServer.AssetUrl(CandidateArchive.FileName),
            ],
            "The archive is one download, and no package is requested on its own.");
        server.Requests.ShouldAllSatisfy(static request => request.HasAuthorization.ShouldBeFalse("The archive download never sends credentials."));
        foreach (var name in scope.PackageNames)
        {
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(scope.Packages[name]);
        }

        var manifest = await File.ReadAllBytesAsync(Path.Combine(scope.Output, "candidate.json"), TestContext.Current.CancellationToken);
        manifest.ShouldBe(scope.Pin);
        File.Exists(Path.Combine(scope.Output, CandidateArchive.FileName)).ShouldBeFalse("The archive itself never enters the feed.");
        result.Output.ShouldContain("2 packages added, 0 already present.", StringComparison.Ordinal);
        result.Error.ShouldBe(string.Empty);
        scope.ScratchDirectories().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_is_not_requested_when_no_package_is_missing()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        Directory.CreateDirectory(scope.Output);
        foreach (var (name, content) in scope.Packages)
        {
            await File.WriteAllBytesAsync(Path.Combine(scope.Output, name), content, TestContext.Current.CancellationToken);
        }

        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(CandidateTar.Of(scope));

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        server.Addresses.ShouldBe([FakeReleaseServer.ReleaseUrl("candidate.json")], "Only the manifest is fetched for a complete feed.");
        result.Output.ShouldContain("0 packages added, 2 already present.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_archive_leaves_a_package_that_is_already_in_the_feed_alone()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var cached = scope.PackageNames[0];
        var missing = scope.PackageNames[1];
        Directory.CreateDirectory(scope.Output);
        await File.WriteAllBytesAsync(Path.Combine(scope.Output, cached), scope.Packages[cached], TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(Path.Combine(scope.Output, cached));
        using var server = FakeReleaseServer.For(scope);

        // WHY: The archive holds other bytes for the cached package, which would fail verification if they were taken.
        server.ServeArchive(new CandidateTar().File(cached, RandomNumberGenerator.GetBytes(4096)).File(missing, scope.Packages[missing]).Build());

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var kept = await File.ReadAllBytesAsync(Path.Combine(scope.Output, cached), TestContext.Current.CancellationToken);
        kept.ShouldBe(scope.Packages[cached]);
        File.GetLastWriteTimeUtc(Path.Combine(scope.Output, cached)).ShouldBe(written, "The cached package is not rewritten.");
        var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, missing), TestContext.Current.CancellationToken);
        staged.ShouldBe(scope.Packages[missing]);
        result.Output.ShouldContain("1 package added, 1 already present.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Packages_that_the_archive_lacks_are_downloaded_one_by_one()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var absent = scope.PackageNames[0];
        var archived = scope.PackageNames[1];
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(new CandidateTar().File(archived, scope.Packages[archived]).Build());

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        server.Addresses.ShouldBe(
            [
                FakeReleaseServer.ReleaseUrl("candidate.json"),
                FakeReleaseServer.ReleaseUrl(CandidateArchive.FileName),
                FakeReleaseServer.AssetUrl(CandidateArchive.FileName),
                FakeReleaseServer.ReleaseUrl(absent),
                FakeReleaseServer.AssetUrl(absent),
            ],
            "Only the package that the archive lacks is downloaded on its own.");
        foreach (var name in scope.PackageNames)
        {
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(scope.Packages[name]);
        }

        result.Output.ShouldContain("2 packages added, 0 already present.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task An_archive_that_cannot_be_downloaded_is_reported_and_each_package_is_downloaded(HttpStatusCode status)
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        using var server = FakeReleaseServer.For(scope);
        var archive = FakeReleaseServer.ReleaseUrl(CandidateArchive.FileName);
        server.Set(archive, () => FakeReleaseServer.Status(status));
        var timeProvider = new ImmediateTimeProvider(TimeSpan.FromMinutes(1));
        var attempts = status == HttpStatusCode.InternalServerError ? CandidateDownloadLimits.Default.MaxAttempts : 1;

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server, timeProvider),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        server.Addresses.Count(address => address == archive).ShouldBe(attempts, "The archive is retried like every other asset, then given up.");
        result.Error.ShouldContain(CandidateArchive.FileName + " was not used, so each missing package is downloaded on its own: GET " + archive, StringComparison.Ordinal);
        result.Error.ShouldContain($"returned {(int)status} {status}", StringComparison.Ordinal);
        foreach (var name in scope.PackageNames)
        {
            server.Addresses.ShouldContain(FakeReleaseServer.AssetUrl(name));
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(scope.Packages[name]);
        }

        File.Exists(Path.Combine(scope.Output, "candidate.json")).ShouldBeTrue();
        scope.ScratchDirectories().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("unlisted")]
    [InlineData("subdirectory")]
    [InlineData("parent")]
    [InlineData("absolute")]
    [InlineData("symbolic-link")]
    [InlineData("hard-link")]
    [InlineData("directory")]
    public async Task An_archive_entry_that_is_not_a_listed_package_file_is_never_written(string kind)
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var target = scope.PackageNames[0];
        var archived = scope.PackageNames[1];
        var content = scope.Packages[target];
        var tar = new CandidateTar();
        switch (kind)
        {
            case "unlisted":
                tar.File("PandaBear.SharedKernel.Unpinned." + CandidateStagingScope.Version + ".nupkg", content);
                break;
            case "subdirectory":
                tar.File("packages/" + target, content);
                break;
            case "parent":
                tar.File("../" + target, content);
                break;
            case "absolute":
                tar.File(Path.Combine(scope.Base, "escaped.nupkg").Replace('\\', '/'), content);
                break;
            case "symbolic-link":
                tar.Entry(TarEntryType.SymbolicLink, target, scope.PinPath);
                break;
            case "hard-link":
                tar.Entry(TarEntryType.HardLink, target, scope.PinPath);
                break;
            default:
                tar.Entry(TarEntryType.Directory, target);
                break;
        }

        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(tar.File(archived, scope.Packages[archived]).Build());
        var before = scope.Entries();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        string[] created = [.. scope.Entries().Except(before, StringComparer.Ordinal)];
        created.ShouldBe(
            [
                "consumer/.local",
                "consumer/.local/sharedkernel-feed",
                "consumer/.local/sharedkernel-feed/" + target,
                "consumer/.local/sharedkernel-feed/" + archived,
                "consumer/.local/sharedkernel-feed/candidate.json",
            ],
            "The run creates the feed and nothing else, wherever the entry names point.");
        server.Addresses.ShouldContain(FakeReleaseServer.AssetUrl(target), userMessage: "The package that the archive did not hold as a plain file is downloaded.");
        server.Addresses.ShouldNotContain(FakeReleaseServer.AssetUrl(archived), userMessage: "The package that the archive held is not downloaded again.");
        foreach (var name in scope.PackageNames)
        {
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(scope.Packages[name]);
        }

        var pin = await File.ReadAllBytesAsync(scope.PinPath, TestContext.Current.CancellationToken);
        pin.ShouldBe(scope.Pin, "A link entry does not reach the file it names.");
    }

    [Fact]
    public async Task An_archive_package_must_match_the_pinned_hash()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var tampered = scope.PackageNames[0];
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(
            new CandidateTar()
                .File(tampered, RandomNumberGenerator.GetBytes(4096))
                .File(scope.PackageNames[1], scope.Packages[scope.PackageNames[1]])
                .Build());

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(tampered + " from " + CandidateArchive.FileName + " does not match its pinned SHA-256 hash", StringComparison.Ordinal);
        server.Addresses.ShouldNotContain(
            FakeReleaseServer.ReleaseUrl(tampered),
            userMessage: "A package that fails verification is refused, as a downloaded one is, instead of being fetched again.");
        Directory.Exists(scope.Output).ShouldBeFalse();
        scope.ScratchDirectories().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_first_archive_entry_of_a_package_counts()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var repeated = scope.PackageNames[0];
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(
            new CandidateTar()
                .File(repeated, scope.Packages[repeated])
                .File(repeated, RandomNumberGenerator.GetBytes(4096))
                .File(scope.PackageNames[1], scope.Packages[scope.PackageNames[1]])
                .Build());

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, repeated), TestContext.Current.CancellationToken);
        staged.ShouldBe(scope.Packages[repeated], "A later entry of the same name does not replace the first.");
    }

    [Fact]
    public async Task An_archive_over_the_total_limit_stops_while_it_streams()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        using var server = FakeReleaseServer.For(scope);
        var archive = CandidateTar.Of(scope);
        server.Set(FakeReleaseServer.ReleaseUrl(CandidateArchive.FileName), () => FakeReleaseServer.Redirect(FakeReleaseServer.AssetUrl(CandidateArchive.FileName)));
        server.Set(
            FakeReleaseServer.AssetUrl(CandidateArchive.FileName),
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new UnsizedStream(archive)) });
        var limits = CandidateStagingTestServices.SmallLimits with
        {
            MaxTotalBytes = 5000
        };

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server, limits: limits),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(
            FakeReleaseServer.ReleaseUrl(CandidateArchive.FileName) + " exceeds the total download limit of 5000 bytes", StringComparison.Ordinal);
        Directory.Exists(scope.Output).ShouldBeFalse();
        scope.ScratchDirectories().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_counts_toward_the_total_limit_of_the_packages_downloaded_after_it()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var absent = scope.PackageNames[0];
        var archived = scope.PackageNames[1];
        using var server = FakeReleaseServer.For(scope);
        var archive = new CandidateTar().File(archived, scope.Packages[archived]).Build();
        server.ServeArchive(archive);
        var limits = CandidateStagingTestServices.SmallLimits with
        {
            MaxTotalBytes = archive.Length + 1000
        };

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server, limits: limits),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(FakeReleaseServer.ReleaseUrl(absent) + " exceeds the total download limit of", StringComparison.Ordinal);
        Directory.Exists(scope.Output).ShouldBeFalse();
    }

    [Fact]
    public async Task An_archive_package_over_the_package_limit_is_refused()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(new CandidateTar().File(scope.PackageNames[0], RandomNumberGenerator.GetBytes(7000)).Build());

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server, limits: CandidateStagingTestServices.SmallLimits),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(
            scope.PackageNames[0] + " in " + CandidateArchive.FileName + " exceeds the per-package limit of 6000 bytes", StringComparison.Ordinal);
        Directory.Exists(scope.Output).ShouldBeFalse();
        scope.ScratchDirectories().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_that_is_not_a_tar_file_is_refused()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        using var server = FakeReleaseServer.For(scope);
        var notTar = new byte[2048];
        Array.Fill(notTar, (byte)'x');
        server.ServeArchive(notTar);

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            scope.Arguments(CandidateStagingScope.Repository),
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(CandidateArchive.FileName + " is not a valid tar archive", StringComparison.Ordinal);
        Directory.Exists(scope.Output).ShouldBeFalse();
        scope.ScratchDirectories().ShouldBeEmpty();
    }
}
