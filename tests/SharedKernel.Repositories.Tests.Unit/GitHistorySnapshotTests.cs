using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Checks a disposable scanner's Git history independently of the source working tree and refs.</summary>
public sealed class GitHistorySnapshotTests
{
    private static string Git => PathExecutableResolver.Default.Find("git")!;

    [Fact]
    public async Task Archived_tag_and_remote_tips_survive_in_an_isolated_working_tree()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("ordinary", "clean", "Base", ct);
        var basisOutput = await repository.RunGit(["rev-parse", "HEAD"], ct);
        var basis = basisOutput.Trim();
        await repository.RunGit(["checkout", "-b", "temporary"], ct);
        await repository.Commit("historical", "historical fixture", "Recorded fixture", ct);
        var archivedOutput = await repository.RunGit(["rev-parse", "HEAD"], ct);
        var archived = archivedOutput.Trim();
        await repository.RunGit(["tag", "-a", "fixture", "-m", "Retained history"], ct);
        await repository.RunGit(["checkout", "--detach", basis], ct);
        await repository.RunGit(["branch", "-D", "temporary"], ct);
        await repository.RunGit(["replace", archived, basis], ct);

        string temporary;

        // Act
        using (var all = await GitHistorySnapshot.OpenAll(repository.RootPath, Git, ct))
        {
            all.Revision.ShouldBe("--all");
            all.CommitCount.ShouldBe(2);
            all.UsedFullHistoryFallback.ShouldBeFalse();
            temporary = all.DirectoryPath;
            File.Exists(Path.Join(temporary, "ordinary")).ShouldBeFalse();
            var content = await TestGit.TryRun(temporary, ["show", archived + ":historical"], ct);
            content.ExitCode.ShouldBe(0);
            content.StandardOutput.ShouldBe("historical fixture");
        }

        // Assert
        Directory.Exists(temporary).ShouldBeFalse();
        await repository.RunGit(["tag", "-d", "fixture"], ct);
        await repository.RunGit(["update-ref", "refs/remotes/origin/secondary", archived], ct);
        using var fallback = await GitHistorySnapshot.OpenPush(repository.RootPath, Git, new string('a', 40), basis, ct);
        fallback.CommitCount.ShouldBe(2);
        fallback.UsedFullHistoryFallback.ShouldBeTrue();
        using var newBranch = await GitHistorySnapshot.OpenPush(repository.RootPath, Git, new string('0', 40), basis, ct);
        newBranch.Revision.ShouldBe(basis);
        newBranch.CommitCount.ShouldBe(1);
    }

    [Fact]
    public async Task Event_ranges_bind_the_checkout_and_refuse_missing_or_non_commit_bases()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("tracked", "before", "Base", ct);
        var basisOutput = await repository.RunGit(["rev-parse", "HEAD"], ct);
        var basis = basisOutput.Trim();
        await repository.Commit("tracked", "after", "Head", ct);
        var headOutput = await repository.RunGit(["rev-parse", "HEAD"], ct);
        var head = headOutput.Trim();
        var blobOutput = await repository.RunGit(["rev-parse", "HEAD:tracked"], ct);
        var blob = blobOutput.Trim();

        // Act
        using var range = await GitHistorySnapshot.OpenRange(repository.RootPath, Git, basis, head, ct);

        // Assert
        range.Revision.ShouldBe(basis + ".." + head);
        range.CommitCount.ShouldBe(1);
        using var unchanged = await GitHistorySnapshot.OpenRange(repository.RootPath, Git, head, head, ct);
        unchanged.CommitCount.ShouldBe(0);

        Func<Task> absent = async () => await GitHistorySnapshot.OpenRange(repository.RootPath, Git, new string('a', 40), head, ct);
        Func<Task> wrongCheckout = async () => await GitHistorySnapshot.OpenPush(repository.RootPath, Git, head, basis, ct);
        Func<Task> wrongType = async () => await GitHistorySnapshot.OpenPush(repository.RootPath, Git, blob, head, ct);
        Func<Task> invalidRange = async () => await GitHistorySnapshot.OpenRange(repository.RootPath, Git, new string('0', 40), head, ct);
        await absent.ShouldThrow<InvalidDataException>();
        await wrongCheckout.ShouldThrow<InvalidDataException>();
        await wrongType.ShouldThrow<InvalidDataException>();
        await invalidRange.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("shallow")]
    [InlineData("objects/info/alternates")]
    [InlineData("objects/pack/fixture.promisor")]
    public async Task Incomplete_or_externalized_object_stores_are_refused(string marker)
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("tracked", "fixture", "Base", ct);
        var head = await repository.RunGit(["rev-parse", "HEAD"], ct);
        await File.WriteAllTextAsync(Path.Join(repository.RootPath, ".git", marker), marker == "shallow" ? head : "", ct);

        // Act
        Func<Task> open = async () => await GitHistorySnapshot.OpenAll(repository.RootPath, Git, ct);

        // Assert
        await open.ShouldThrow<InvalidDataException>();
    }
}
