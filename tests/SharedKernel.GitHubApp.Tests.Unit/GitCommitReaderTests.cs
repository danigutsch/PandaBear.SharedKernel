using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class GitCommitReaderTests
{
    [Fact]
    public async Task Additions_changes_deletions_and_renames_become_file_changes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        repository.WriteText("old.txt", "old\n");
        await GitHistory.CommitAll(repository, "chore: add old", ct);
        var secondBase = await GitHistory.Head(repository, ct);
        repository.WriteText("new.txt", "new\n");
        repository.WriteText("keep.txt", "changed\n");
        await repository.RunGit(["mv", "old.txt", "moved.txt"], ct);
        await GitHistory.CommitAll(repository, "feat: change files", ct);
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        var head = await reader.Resolve("HEAD", ct);
        var commits = await reader.Read(secondBase, head, ct);
        var all = await reader.Read(baseId, "HEAD", ct);

        // Assert
        all.Count.ShouldBe(2);
        var changes = commits.ShouldHaveSingleItem().Changes.OrderBy(change => change.Path, StringComparer.Ordinal).ToArray();
        changes.Select(change => (change.Path, change.IsDeletion)).ShouldBe([("keep.txt", false), ("moved.txt", false), ("new.txt", false), ("old.txt", true)]);
        var blob = await reader.ReadBlob(changes[0].BlobId!, ct);
        blob.ShouldBe("changed\n"u8.ToArray());
    }

    [Fact]
    public async Task Binary_content_is_read_byte_for_byte()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        byte[] bytes = [0, 255, 10, 13, 200, 0, 1];
        await File.WriteAllBytesAsync(Path.Combine(repository.RootPath, "data.bin"), bytes, ct);
        await GitHistory.CommitAll(repository, "feat: binary", ct);
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        var commits = await reader.Read(baseId, "HEAD", ct);
        var content = await reader.ReadBlob(commits.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem().BlobId!, ct);

        // Assert
        content.ShouldBe(bytes);
    }

    [Fact]
    public async Task The_message_is_split_into_headline_and_body_and_keeps_trailers()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        repository.WriteText("a.txt", "a\n");
        await GitHistory.CommitAll(repository, "feat: first\n\nDetails here.\n\nCo-authored-by: A <a@example.com>", ct);
        repository.WriteText("b.txt", "b\n");
        await GitHistory.CommitAll(repository, "fix: only a headline", ct);
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        var commits = await reader.Read(baseId, "HEAD", ct);

        // Assert
        commits[0].Headline.ShouldBe("feat: first");
        commits[0].Body.ShouldBe("Details here.\n\nCo-authored-by: A <a@example.com>");
        commits[1].Headline.ShouldBe("fix: only a headline");
        commits[1].Body.ShouldBeNull();
    }

    [Fact]
    public async Task An_empty_range_holds_no_commits()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;

        // Act
        var commits = await new GitCommitReader(repository.RootPath).Read(baseId, baseId, ct);

        // Assert
        commits.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_merge_commit_is_refused_naming_the_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var branchName = await repository.RunGit(["rev-parse", "--abbrev-ref", "HEAD"], ct);
        var main = branchName.Trim();
        await repository.RunGit(["checkout", "-b", "side"], ct);
        await repository.Commit("side.txt", "s\n", "feat: side", ct);
        await repository.RunGit(["checkout", main], ct);
        await repository.Commit("main.txt", "m\n", "feat: main", ct);
        await repository.RunGit(["merge", "--no-ff", "side", "-m", "merge side"], ct);
        var merge = await GitHistory.Head(repository, ct);

        // Act
        Func<Task> read = async () => await new GitCommitReader(repository.RootPath).Read(baseId, "HEAD", ct);
        var exception = await read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(merge, StringComparison.Ordinal);
        exception.Message.ShouldContain("merge commit", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_root_commit_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        await repository.RunGit(["checkout", "--orphan", "other"], ct);
        await repository.Commit("o.txt", "o\n", "feat: orphan", ct);

        // Act
        Func<Task> read = async () => await new GitCommitReader(repository.RootPath).Read(baseId, "HEAD", ct);
        var exception = await read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("root commit", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_symlink_is_refused_naming_commit_and_path()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        File.CreateSymbolicLink(Path.Combine(repository.RootPath, "link"), "keep.txt");
        await GitHistory.CommitAll(repository, "feat: link", ct);
        var commit = await GitHistory.Head(repository, ct);

        // Act
        Func<Task> read = async () => await new GitCommitReader(repository.RootPath).Read(baseId, "HEAD", ct);
        var exception = await read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(commit, StringComparison.Ordinal);
        exception.Message.ShouldContain("'link'", StringComparison.Ordinal);
        exception.Message.ShouldContain("symlink", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_submodule_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        await repository.RunGit(["update-index", "--add", "--cacheinfo", "160000," + baseId + ",sub"], ct);
        await repository.RunGit(["commit", "--quiet", "--message", "feat: submodule"], ct);

        // Act
        Func<Task> read = async () => await new GitCommitReader(repository.RootPath).Read(baseId, "HEAD", ct);
        var exception = await read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("'sub'", StringComparison.Ordinal);
        exception.Message.ShouldContain("submodule", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_executable_file_and_an_executable_bit_change_keep_their_modes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var script = Path.Combine(repository.RootPath, "run.sh");
        await File.WriteAllTextAsync(script, "#!/bin/sh\n", ct);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await GitHistory.CommitAll(repository, "feat: script", ct);
        var added = await GitHistory.Head(repository, ct);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await GitHistory.CommitAll(repository, "fix: drop the bit", ct);
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        var addition = await reader.Read(baseId, added, ct);
        var change = await reader.Read(added, "HEAD", ct);

        // Assert
        var first = addition.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem();
        var second = change.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem();
        var tree = await repository.RunGit(["rev-parse", added + "^{tree}"], ct);
        addition[0].TreeId.ShouldBe(tree.Trim());
        (first.WasExecutable, first.IsExecutable).ShouldBe((false, true));
        (second.WasExecutable, second.IsExecutable).ShouldBe((true, false));
    }

    [UnixFact]
    public async Task Deleting_an_executable_file_is_allowed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, _) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var script = Path.Combine(repository.RootPath, "run.sh");
        await File.WriteAllTextAsync(script, "#!/bin/sh\n", ct);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await GitHistory.CommitAll(repository, "feat: script", ct);
        var added = await GitHistory.Head(repository, ct);
        File.Delete(script);
        await GitHistory.CommitAll(repository, "chore: remove script", ct);

        // Act
        var commits = await new GitCommitReader(repository.RootPath).Read(added, "HEAD", ct);

        // Assert
        commits.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem().IsDeletion.ShouldBeTrue();
    }

    [Fact]
    public async Task A_commit_without_file_changes_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        await GitHistory.CommitAll(repository, "chore: empty", ct);

        // Act
        Func<Task> read = async () => await new GitCommitReader(repository.RootPath).Read(baseId, "HEAD", ct);
        var exception = await read.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("no file changes", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_revision_and_an_option_like_revision_are_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, _) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        Func<Task> unknown = async () => await reader.Resolve("nope", ct);
        Func<Task> option = async () => await reader.Resolve("--output=/tmp/x", ct);
        var first = await unknown.ShouldThrow<GitHubAppException>();
        var second = await option.ShouldThrow<GitHubAppException>();

        // Assert
        first.Message.ShouldContain("rev-parse failed", StringComparison.Ordinal);
        second.Message.ShouldContain("rev-parse failed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_git_that_cannot_start_is_reported_as_a_tool_failure()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var reader = new GitCommitReader(Path.Combine(directory.Path, "missing"));

        // Act
        Func<Task> resolve = async () => await reader.Resolve("HEAD", TestContext.Current.CancellationToken);
        var exception = await resolve.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldStartWith("git rev-parse could not run: ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("side.txt", true)]
    [InlineData("keep.txt", false)]
    public async Task A_merge_of_two_commits_returns_its_tree_or_nothing_for_a_conflict(string sideFile, bool clean)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        repository.WriteText("keep.txt", "ours\n");
        await GitHistory.CommitAll(repository, "feat: ours", ct);
        var ours = await GitHistory.Head(repository, ct);
        await repository.RunGit(["checkout", "--quiet", "-b", "side", baseId], ct);
        repository.WriteText(sideFile, "theirs\n");
        await GitHistory.CommitAll(repository, "feat: theirs", ct);
        var theirs = await GitHistory.Head(repository, ct);
        var reader = new GitCommitReader(repository.RootPath);

        // Act
        var tree = await reader.MergeTree(ours, theirs, ct);
        var holdsBase = await reader.IsAncestor(baseId, ours, ct);
        var holdsTheirs = await reader.IsAncestor(theirs, ours, ct);

        // Assert
        holdsBase.ShouldBeTrue();
        holdsTheirs.ShouldBeFalse();
        if (clean)
        {
            var files = await repository.RunGit(["ls-tree", "--name-only", tree!], ct);
            files.Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe(["keep.txt", "side.txt"]);
        }
        else
        {
            tree.ShouldBeNull();
        }
    }

    [Fact]
    public async Task A_merge_or_an_ancestor_check_of_a_commit_that_does_not_exist_fails()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, baseId) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var reader = new GitCommitReader(repository.RootPath);
        var missing = new string('1', 40);

        // Act
        Func<Task> merge = async () => await reader.MergeTree(baseId, missing, ct);
        Func<Task> ancestor = async () => await reader.IsAncestor(missing, baseId, ct);
        var mergeFailure = await merge.ShouldThrow<GitHubAppException>();
        var ancestorFailure = await ancestor.ShouldThrow<GitHubAppException>();

        // Assert
        mergeFailure.Message.ShouldStartWith("git merge-tree failed", StringComparison.Ordinal);
        ancestorFailure.Message.ShouldStartWith("git merge-base failed", StringComparison.Ordinal);
    }
}
