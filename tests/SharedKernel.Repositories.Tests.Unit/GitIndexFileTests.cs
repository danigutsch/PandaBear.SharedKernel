namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Exercises the staged file contract in disposable Git repositories.</summary>
public sealed class GitIndexFileTests
{
    [Theory]
    [InlineData("120000", "HEAD:policy.txt")]
    [InlineData("160000", "HEAD")]
    public async Task A_staged_link_is_refused_when_regular_files_are_required(string mode, string source)
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("policy.txt", "committed", "Initial file", ct);
        var blobOutput = await repository.RunGit(["rev-parse", source], ct);
        var blob = blobOutput.Trim();
        await repository.RunGit(["update-index", "--add", "--cacheinfo", $"{mode},{blob},link"], ct);

        // Act
        Func<Task> read = async () => await GitIndexFile.List(repository.RootPath, ["link"], ct);

        // Assert
        await read.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task Blob_bytes_survive_a_changed_index_and_working_tree_and_respect_the_size_bound()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("policy.txt", "committed", "Initial file", ct);
        var path = Path.Join(repository.RootPath, "policy.txt");
        byte[] binary = [0, 0xFF, 0x42, 0x0A];
        await File.WriteAllBytesAsync(path, binary, ct);
        await repository.RunGit(["add", "--", "policy.txt"], ct);

        // Act
        var files = await GitIndexFile.List(repository.RootPath, ["policy.txt"], ct);

        // Assert
        var file = files.ShouldHaveSingleItem();
        var stagedOutput = await repository.RunGit(["rev-parse", ":policy.txt"], ct);
        var stagedId = stagedOutput.Trim();
        await File.WriteAllTextAsync(path, "replacement", ct);
        await repository.RunGit(["add", "--", "policy.txt"], ct);
        var replacementOutput = await repository.RunGit(["rev-parse", ":policy.txt"], ct);
        var replacement = replacementOutput.Trim();
        await repository.RunGit(["replace", stagedId, replacement], ct);
        await File.WriteAllTextAsync(path, "unstaged", ct);

        file.Path.ShouldBe("policy.txt");
        var bytes = await file.Read(binary.Length, ct);
        bytes.ToArray().ShouldBe(binary);
        Func<Task> tooLarge = async () => await file.Read(binary.Length - 1, ct);
        await tooLarge.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task An_unmerged_selection_is_refused_before_any_file_is_returned()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("policy.txt", "base", "Base", ct);
        await repository.RunGit(["checkout", "-b", "side"], ct);
        await repository.Commit("policy.txt", "side", "Side", ct);
        await repository.RunGit(["checkout", "-"], ct);
        await repository.Commit("policy.txt", "main", "Main", ct);

        // Act
        var merge = await repository.TryRunGit(["merge", "side"], ct);

        // Assert
        merge.ExitCode.ShouldNotBe(0);

        Func<Task> read = async () => await GitIndexFile.List(repository.RootPath, ["policy.txt"], ct);

        await read.ShouldThrow<InvalidDataException>();
        using var error = new InvariantStringWriter();
        var result = await PublicationGuard.Run(repository.RootPath, TextWriter.Null, error, ct);
        result.ShouldBe(1);
        error.ToString().Trim().ShouldBe("Publication guard failed: resolve unmerged paths before checking publication.");
    }

    [Fact]
    public async Task Publication_guard_uses_the_staged_policy_after_the_working_copy_changes()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        const string policy = ".config/publication-guard.json";
        await repository.Commit(policy, """{"version":1,"neverTrack":[":(top,glob)private/**"],"patterns":[],"allowlist":[]}""", "Stage policy", ct);
        repository.WriteText(policy, "invalid working copy");
        using var output = new InvariantStringWriter();

        // Act
        var result = await PublicationGuard.Run(repository.RootPath, output, TextWriter.Null, ct);

        // Assert
        result.ShouldBe(0);
        output.ToString().ShouldContain("Publication guard passed.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_regular_index_mode_requires_an_actual_blob_object()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("file.txt", "base", "Base", ct);
        var commitOutput = await repository.RunGit(["rev-parse", "HEAD"], ct);
        var commit = commitOutput.Trim();
        await repository.RunGit(["update-index", "--add", "--cacheinfo", $"100644,{commit},nonblob"], ct);

        // Act
        var files = await GitIndexFile.List(repository.RootPath, ["nonblob"], ct);

        // Assert
        var file = files.ShouldHaveSingleItem();

        Func<Task> read = async () => await file.Read(4096, ct);

        await read.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task A_partial_commit_checks_the_index_selected_by_its_hook()
    {
        // Arrange
        using var repository = new TemporaryGitRepository();
        var ct = TestContext.Current.CancellationToken;
        await repository.Initialize(ct);
        await repository.Commit("policy.txt", "default", "Base", ct);
        var path = Path.Join(repository.RootPath, "policy.txt");
        await File.WriteAllTextAsync(path, "partial", ct);
        await repository.RunGit(["add", "--", "policy.txt"], ct);
        var alternate = Path.Join(repository.RootPath, ".git", "partial-index");
        File.Copy(Path.Join(repository.RootPath, ".git", "index"), alternate);
        await repository.RunGit(["reset", "HEAD", "--", "policy.txt"], ct);
        await File.WriteAllTextAsync(path, "unstaged", ct);

        var files = await GitIndexFile.List(repository.RootPath, ["policy.txt"], ".git/partial-index", ct);

        // Act
        var bytes = await files.ShouldHaveSingleItem().Read(64, ct);

        // Assert
        System.Text.Encoding.UTF8.GetString(bytes.Span).ShouldBe("partial");
    }
}
