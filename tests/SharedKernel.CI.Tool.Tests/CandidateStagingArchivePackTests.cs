using System.Formats.Tar;
using System.Security.Cryptography;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests <c>pack-candidate-archive</c>, which writes the one archive of a candidate's packages that a release publishes.</summary>
public sealed class CandidateStagingArchivePackTests
{
    [Fact]
    public async Task Packing_the_same_candidate_twice_gives_the_same_bytes()
    {
        // Arrange
        using var scope = new CandidateStagingScope();

        // WHY: A name longer than the 100 bytes of a classic tar header still has to round-trip.
        var longName = "PandaBear.SharedKernel." + new string('A', 120) + "." + CandidateStagingScope.Version + ".nupkg";
        scope.AddListedPackage(longName);
        await File.WriteAllBytesAsync(Path.Combine(scope.Feed, "candidate.json"), scope.Pin, TestContext.Current.CancellationToken);
        var first = Path.Combine(scope.Feed, CandidateArchive.FileName);
        var second = Path.Combine(scope.Base, "again", "packages.tar");
        var firstRun = await RepositoryToolInvocation.Run(
            scope.Base, ["pack-candidate-archive", "--candidate", scope.Feed], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // WHY: File times and an existing archive in the directory do not reach the archive.
        File.SetLastWriteTimeUtc(Path.Combine(scope.Feed, longName), new DateTime(2020, 5, 17, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base,
            ["pack-candidate-archive", "--candidate", "feed", "--output", Path.Combine("again", "packages.tar")],
            new ProcessLog().Run,
            TestContext.Current.CancellationToken);

        // Assert
        firstRun.ExitCode.ShouldBe(0, firstRun.Error);
        result.ExitCode.ShouldBe(0, result.Error);
        var firstBytes = await File.ReadAllBytesAsync(first, TestContext.Current.CancellationToken);
        var secondBytes = await File.ReadAllBytesAsync(second, TestContext.Current.CancellationToken);
        secondBytes.ShouldBe(firstBytes, "The same candidate gives the same archive, byte for byte.");
        result.Output.ShouldContain("Wrote " + second + ": 3 packages, ", StringComparison.Ordinal);
        var entries = CandidateTarEntries.Read(secondBytes);
        string[] names = [.. entries.Select(static entry => entry.Name)];
        names.ShouldBe(scope.PackageNames, "The archive holds exactly the listed packages, in ordinal name order.");
        foreach (var entry in entries)
        {
            entry.Content.ShouldBe(scope.Packages[entry.Name]);
            entry.Type.ShouldBe(TarEntryType.RegularFile);
            entry.Mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            entry.Uid.ShouldBe(0);
            entry.Gid.ShouldBe(0);
            entry.ModificationTime.ShouldBe(new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero));
        }

        Directory.GetFiles(scope.Feed, "*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_packed_archive_stages_every_package_in_one_download()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        await File.WriteAllBytesAsync(Path.Combine(scope.Feed, "candidate.json"), scope.Pin, TestContext.Current.CancellationToken);
        var archive = Path.Combine(scope.Base, CandidateArchive.FileName);
        using var packOutput = new InvariantStringWriter();
        await CandidateArchive.Pack(scope.Feed, archive, packOutput, TestContext.Current.CancellationToken);
        using var server = FakeReleaseServer.For(scope);
        server.ServeArchive(await File.ReadAllBytesAsync(archive, TestContext.Current.CancellationToken));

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
            "The packed archive supplies every package.");
        foreach (var name in scope.PackageNames)
        {
            var staged = await File.ReadAllBytesAsync(Path.Combine(scope.Output, name), TestContext.Current.CancellationToken);
            staged.ShouldBe(scope.Packages[name]);
        }
    }

    [Theory]
    [InlineData("hash", " does not match its SHA-256 hash in candidate.json")]
    [InlineData("missing", ", which candidate.json lists")]
    [InlineData("manifest", "The candidate directory has no candidate.json")]
    [InlineData("invalid-manifest", "is not a valid candidate manifest")]
    public async Task Packing_refuses_a_candidate_that_does_not_match_its_manifest(string problem, string expectedError)
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        var manifest = Path.Combine(scope.Feed, "candidate.json");
        await File.WriteAllBytesAsync(manifest, scope.Pin, TestContext.Current.CancellationToken);
        var package = Path.Combine(scope.Feed, scope.PackageNames[1]);
        switch (problem)
        {
            case "hash":
                await File.WriteAllBytesAsync(package, RandomNumberGenerator.GetBytes(4096), TestContext.Current.CancellationToken);
                break;
            case "missing":
                File.Delete(package);
                break;
            case "manifest":
                File.Delete(manifest);
                break;
            default:
                await File.WriteAllTextAsync(manifest, "{", TestContext.Current.CancellationToken);
                break;
        }

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base, ["pack-candidate-archive", "--candidate", scope.Feed], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(expectedError, StringComparison.Ordinal);
        Directory.GetFiles(scope.Feed, "*.tar*").ShouldBeEmpty();
    }
}
