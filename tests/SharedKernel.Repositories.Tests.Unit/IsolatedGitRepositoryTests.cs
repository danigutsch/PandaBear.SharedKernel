using System.Globalization;
using SharedKernel.Processes.Tests.Component;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests work with a repository of which the files cannot be trusted.</summary>
[Collection(GitEnvironmentGroup.Name)]
public sealed class IsolatedGitRepositoryTests
{
    [Fact]
    public async Task A_change_goes_from_the_server_to_a_new_branch()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start("secret", ct, ("readme.md", "one\n"), ("src/a.txt", "a\n"), ("src/old.txt", "old\n"));
        var remote = new GitRemote(server.Address, "secret");

        // Act
        var branch = await work.Repository.DefaultBranch(remote, ct);
        var start = await work.Repository.Fetch(remote, branch, ct);
        await work.Repository.Switch(work.Files, null, start, ct);
        work.Write("src/a.txt", "b\n");
        work.Write("src/new file ü.txt", "new\n");
        File.Delete(work.At("src", "old.txt"));
        var (commit, putBack) = await work.Commit(start, ct);
        await work.Repository.Push(remote, commit, "work/first", ct);

        // Assert
        branch.ShouldBe("trunk");
        Directory.Exists(work.At(".git")).ShouldBeFalse();
        putBack.ShouldBeEmpty();
        var changes = await work.Repository.Changes(start, commit, ct);
        changes.ShouldBe([
            new GitChange("src/a.txt", GitChangeKind.Modified),
            new GitChange("src/new file ü.txt", GitChangeKind.Added),
            new GitChange("src/old.txt", GitChangeKind.Deleted)]);
        var found = await work.Repository.FindBranch(remote, "work/first", ct);
        found.ShouldBe(commit);
        var found2 = await work.Repository.FindBranch(remote, "work/second", ct);
        found2.ShouldBeNull();
        var shown = await TestGit.Run(server.Repository, ["show", "--no-patch", "--format=%an <%ae>|%cn|%P|%B", "work/first"], ct);
        shown.Trim().ShouldBe($"Agent <agent@example.invalid>|Agent|{start}|Change a\n\nAnd more.");
        server.Authorizations.ShouldAllSatisfy(static header => header.ShouldNotBeNull());
    }

    [Fact]
    public async Task Files_that_must_not_change_are_put_back()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("src/a.txt", "a\n"), ("tests/one.txt", "1\n"), ("tests/two.txt", "2\n"));
        work.Write("src/a.txt", "b\n");
        work.Write("tests/one.txt", "changed\n");
        work.Write("tests/new.txt", "new\n");
        File.Delete(work.At("tests", "two.txt"));

        // Act
        var (commit, putBack) = await work.Commit(start, ct, static path => !path.StartsWith("tests/", StringComparison.Ordinal));

        // Assert
        putBack.ShouldBe(["tests/new.txt", "tests/one.txt", "tests/two.txt"]);
        var changes = await work.Repository.Changes(start, commit, ct);
        changes.ShouldBe([new GitChange("src/a.txt", GitChangeKind.Modified)]);
        work.Names.ShouldBe(["src/a.txt", "tests/one.txt", "tests/two.txt"]);
        work.Leftovers.ShouldBeEmpty();
        var text = await File.ReadAllTextAsync(work.At("tests", "one.txt"), ct);
        text.ShouldBe("1\n");
        var text2 = await File.ReadAllTextAsync(work.At("src", "a.txt"), ct);
        text2.ShouldBe("b\n");
    }

    [Fact]
    public async Task Unchanged_files_make_no_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, (".gitignore", "bin/\n"), ("a.txt", "a\n"));
        work.Write("bin/output.txt", "ignored\n");

        // Act
        var (commit, _) = await work.Commit(start, ct);

        // Assert
        commit.ShouldBe(start);
    }

    [Fact]
    public async Task A_directory_switches_between_commits_and_keeps_ignored_files()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, (".gitignore", "bin/\n"), ("a.txt", "a\n"), ("old/b.txt", "b\n"));
        work.Write("a.txt", "changed\n");
        work.Write("new.txt", "new\n");
        Directory.Delete(work.At("old"), recursive: true);
        var (commit, _) = await work.Commit(start, ct);
        using var other = new TemporaryDirectory();
        await work.Repository.Switch(other.Path, null, start, ct);
        other.Write("bin/output.txt", "built\n");
        other.Write("new.txt", "in the way\n");

        // Act
        await work.Repository.Switch(other.Path, start, commit, ct);

        // Assert
        other.Names().ShouldBe([".gitignore", "a.txt", "bin/output.txt", "new.txt"]);
        var text = await File.ReadAllTextAsync(Path.Join(other.Path, "a.txt"), ct);
        text.ShouldBe("changed\n");
        var text2 = await File.ReadAllTextAsync(Path.Join(other.Path, "new.txt"), ct);
        text2.ShouldBe("new\n");
    }

    [Theory]
    [InlineData(".git/config")]
    [InlineData("src/inner/.git/config")]
    [InlineData("src/.GIT")]
    public async Task Files_with_a_repository_of_their_own_are_refused(string path)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(path);
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("a.txt", "a\n"));
        work.Write(path, "[core]\n\tfsmonitor = touch executed\n");

        // Act
        Func<Task> commit = async () => await work.Commit(start, ct);
        Func<Task> change = async () => await work.Repository.Switch(work.Files, start, start, ct);

        // Assert
        var commitException = await commit.ShouldThrow<InvalidOperationException>();
        commitException.Message.ShouldContain(path.Split("/config")[0], StringComparison.Ordinal);
        var changeException = await change.ShouldThrow<InvalidOperationException>();
        changeException.Message.ShouldContain(path.Split("/config")[0], StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsUnix), Skip = PlatformProbes.NotUnixReason)]
    public async Task Links_are_committed_as_links_and_never_followed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        using var outside = new TemporaryDirectory();
        outside.Write("secret.txt", "outside\n");
        outside.Write(".git/config", "[core]\n");
        var start = await work.Start(ct, ("src/a.txt", "a\n"), ("tests/a.txt", "a\n"));
        File.CreateSymbolicLink(work.At("link"), Path.Join(outside.Path, "secret.txt"));
        Directory.Delete(work.At("tests"), recursive: true);
        Directory.CreateSymbolicLink(work.At("tests"), outside.Path);

        // Act
        var (commit, putBack) = await work.Commit(start, ct, static path => !path.StartsWith("tests", StringComparison.Ordinal));

        // Assert
        var diff = await work.Repository.Diff(start, commit, 10_000, ct);
        diff.Text.ShouldContain("new file mode 120000", StringComparison.Ordinal);
        diff.Text.ShouldNotContain("outside\n", StringComparison.Ordinal);
        putBack.ShouldBe(["tests", "tests/a.txt"]);
        new DirectoryInfo(work.At("tests")).LinkTarget.ShouldBeNull();
        outside.Names().ShouldBe([".git/config", "secret.txt"]);
    }

    [Fact]
    public async Task Settings_and_hooks_of_the_machine_are_not_used()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        using var home = new TemporaryDirectory();
        home.Write(".gitconfig", "[core]\n\tautocrlf = true\n[filter \"upper\"]\n\tclean = tr a-z A-Z\n\tsmudge = tr a-z A-Z\n");
        home.Write(".config/git/ignore", "*.txt\n");
        using var homeScope = new EnvironmentVariableScope("HOME", home.Path);
        using var configScope = new EnvironmentVariableScope("XDG_CONFIG_HOME", Path.Join(home.Path, ".config"));
        using var hostile = new HostileGitEnvironment();
        var start = await work.Start(ct, ("a.md", "a\n"), (".gitattributes", "*.md filter=upper\n"));
        work.Write("b.txt", "b\n");

        // Act
        var (commit, _) = await work.Commit(start, ct);

        // Assert
        var changes = await work.Repository.Changes(start, commit, ct);
        changes.ShouldBe([new GitChange("b.txt", GitChangeKind.Added)]);
        var bytes = await File.ReadAllBytesAsync(work.At("a.md"), ct);
        bytes.ShouldBe("a\n"u8.ToArray());
    }

    [Fact]
    public async Task A_long_difference_is_shortened()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("a.txt", "a\n"));
        work.Write("b.txt", string.Concat(Enumerable.Range(0, 1000).Select(static line => line.ToString(CultureInfo.InvariantCulture) + "\n")));
        var (commit, _) = await work.Commit(start, ct);

        // Act
        var whole = await work.Repository.Diff(start, commit, 100_000, ct);
        var part = await work.Repository.Diff(start, commit, 500, ct);

        // Assert
        whole.IsShortened.ShouldBeFalse();
        whole.Text.ShouldContain("+999\n", StringComparison.Ordinal);
        part.IsShortened.ShouldBeTrue();
        part.Text.ShouldBe(whole.Text[..500]);
    }

    [Fact]
    public async Task Changed_files_cannot_hide_their_difference()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("a.txt", "a\n"));
        work.Write(".gitattributes", "* -diff\n");
        work.Write("a.txt", "hidden\n");

        // Act
        var (commit, _) = await work.Commit(start, ct);

        // Assert
        var diff = await work.Repository.Diff(start, commit, 10_000, ct);
        diff.Text.ShouldContain("+hidden\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_existing_branch_is_never_replaced()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        var remote = new GitRemote(server.Address, null);
        var start = await work.Repository.Fetch(remote, "trunk", ct);
        await work.Repository.Switch(work.Files, null, start, ct);
        work.Write("a.txt", "b\n");
        var (first, _) = await work.Commit(start, ct);
        work.Write("a.txt", "c\n");
        var (second, _) = await work.Commit(first, ct);
        await work.Repository.Push(remote, first, "work", ct);

        // Act
        await work.Repository.Push(remote, first, "work", ct);
        Func<Task> replace = async () => await work.Repository.Push(remote, second, "work", ct);

        // Assert
        var replaceException = await replace.ShouldThrow<InvalidOperationException>();
        replaceException.Message.ShouldContain("push", StringComparison.OrdinalIgnoreCase);
        var found = await work.Repository.FindBranch(remote, "work", ct);
        found.ShouldBe(first);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsUnix), Skip = PlatformProbes.NotUnixReason)]
    public async Task A_refused_push_is_reported_without_the_text_of_the_server()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        server.Refuse("text of the server");
        var remote = new GitRemote(server.Address, null);
        var start = await work.Repository.Fetch(remote, "trunk", ct);

        // Act
        Func<Task> push = async () => await work.Repository.Push(remote, start, "work", ct);

        // Assert
        var pushException = await push.ShouldThrow<InvalidOperationException>();
        var message = pushException.Message;
        message.ShouldStartWith("Git could not push the branch: ", StringComparison.Ordinal);
        message.ShouldContain("declined", StringComparison.Ordinal);
        message.ShouldNotContain("text of the server", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_token_is_reported_without_the_token()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start("secret", ct, ("a.txt", "a\n"));

        // Act
        Func<Task> fetch = async () => await work.Repository.Fetch(new GitRemote(server.Address, "wrong-token"), "trunk", ct);

        // Assert
        var fetchException = await fetch.ShouldThrow<InvalidOperationException>();
        var message = fetchException.Message;
        message.ShouldNotContain("wrong-token", StringComparison.Ordinal);
        message.ShouldNotContain("Basic", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_token_does_not_follow_a_redirect()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var other = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        await using var server = await GitServer.Start("secret", ct, ("a.txt", "a\n"));
        server.RedirectTo = other.Address;

        // Act
        Func<Task> fetch = async () => await work.Repository.Fetch(new GitRemote(server.Address, "secret"), "trunk", ct);

        // Assert
        await fetch.ShouldThrow<InvalidOperationException>();
        other.Authorizations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a:b")]
    [InlineData("a..b")]
    [InlineData("*")]
    public async Task A_name_that_is_not_one_of_a_branch_is_refused(string branch)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));

        // Act
        Func<Task> fetch = async () => await work.Repository.Fetch(new GitRemote(server.Address, null), branch, ct);

        // Assert
        await fetch.ShouldThrow<ArgumentException>();
        server.Authorizations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://forge.example/owner/name.git")]
    [InlineData("https://user:password@forge.example/owner/name.git")]
    [InlineData("ssh://git@forge.example/owner/name.git")]
    [InlineData("file:///srv/name.git")]
    public void Only_an_encrypted_address_without_credentials_is_a_remote(string address)
    {
        // Act
        Action create = () => _ = new GitRemote(new Uri(address), "secret");

        // Assert
        create.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("--output=/tmp/x")]
    [InlineData("trunk")]
    public async Task Only_a_full_commit_name_is_a_commit(string commit)
    {
        // Arrange
        using var work = new GitWork();

        // Act
        Func<Task> diff = async () => await work.Repository.Diff(commit, commit, 100, TestContext.Current.CancellationToken);

        // Assert
        await diff.ShouldThrow<ArgumentException>();
    }
}
