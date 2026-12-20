using SharedKernel.Processes.Tests.Component;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests files that try to get past the rules for a commit, or to make Git fail.</summary>
[Collection(GitEnvironmentGroup.Name)]
public sealed class IsolatedGitHostileFilesTests
{
    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("echo evil > \"$(printf 'tests/x\\377.cs')\"")]
    [InlineData("d=\"$(printf 'd\\377')/n/.git\"; mkdir -p \"$d\"; echo evil > \"$d/config\"")]
    public async Task A_name_that_is_not_utf8_is_refused(string script)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("tests/a.txt", "a\n"));
        await work.Shell(script, ct);
        Func<Task> commit = async () => await work.Commit(start, ct, static path => !path.StartsWith("tests/", StringComparison.Ordinal));

        // Act
        var exception = await commit.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("UTF-8", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_deleted_file_whose_name_is_not_utf8_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        var blob = await TestGit.Run(server.Repository, ["rev-parse", "trunk:a.txt"], ct);
        await GitWork.Shell(server.Repository, $"export GIT_INDEX_FILE=index.new; git read-tree trunk; printf '100644 {blob.Trim()}\\tx\\377.txt\\0' | git update-index -z --index-info; git update-ref refs/heads/trunk $(git -c user.name=a -c user.email=a@example.invalid commit-tree -p trunk -m odd $(git write-tree))", ct);
        var start = await work.Repository.Fetch(new GitRemote(server.Address, null), "trunk", ct);
        await work.Repository.Switch(work.Files, null, start, ct);
        await work.Shell("rm x*", ct);
        Func<Task> commit = async () => await work.Commit(start, ct);

        // Act
        var exception = await commit.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("UTF-8", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_behind_an_ignore_file_that_is_put_back_are_checked_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("a.txt", "a\n"));
        work.Write(".gitignore", "evil.txt\nok.txt\n");
        work.Write("tests/evil.txt", "evil\n");
        work.Write("src/ok.txt", "ok\n");

        // Act
        var (commit, putBack) = await work.Commit(start, ct, static path => path.StartsWith("src/", StringComparison.Ordinal));

        // Assert
        putBack.ShouldBe([".gitignore", "tests/evil.txt"]);
        work.Names.ShouldBe(["a.txt", "src/ok.txt"]);
        var changes = await work.Repository.Changes(start, commit, ct);
        changes.ShouldBe([new GitChange("src/ok.txt", GitChangeKind.Added)]);
    }

    [Fact]
    public async Task New_attributes_do_not_change_how_files_are_compared_or_put_back()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("tests/one.txt", "1\n"), ("tests/two.txt", "$Id$\n"));
        work.Write(".gitattributes", "tests/one.txt text eol=crlf\ntests/two.txt ident\n");
        work.Write("tests/one.txt", "changed\n");
        work.Write("tests/two.txt", "$Id: hidden $\n");

        // Act
        var (commit, putBack) = await work.Commit(start, ct, static path => path == ".gitattributes");

        // Assert
        putBack.ShouldBe(["tests/one.txt", "tests/two.txt"]);
        var one = await File.ReadAllTextAsync(work.At("tests", "one.txt"), ct);
        one.ShouldBe("1\n");
        var two = await File.ReadAllTextAsync(work.At("tests", "two.txt"), ct);
        two.ShouldBe("$Id$\n");
        var changes = await work.Repository.Changes(start, commit, ct);
        changes.ShouldBe([new GitChange(".gitattributes", GitChangeKind.Added)]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsUnprivilegedUnix), Skip = PlatformProbes.PermissionsNotBindingReason)]
    public async Task A_file_that_cannot_be_removed_is_an_error()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        var start = await work.Start(ct, ("a.txt", "a\n"), ("tests/one.txt", "1\n"));
        work.Write("tests/new.txt", "new\n");
        await work.Shell("chmod 555 tests", ct);
        Func<Task> commit = async () => await work.Commit(start, ct, static path => path == "a.txt");

        // Act
        var exception = await commit.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("tests/new.txt", StringComparison.Ordinal);
        await work.Shell("chmod 755 tests", ct);
    }

    [Fact]
    public async Task Locks_of_a_download_that_was_stopped_do_not_block_the_next_one()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        var remote = new GitRemote(server.Address, null);
        var first = await work.Repository.Fetch(remote, "trunk", ct);
        var second = await server.Add(ct, ("a.txt", "b\n"));
        work.Lock("shallow.lock");
        work.Lock("refs/fetched.lock");

        // Act
        var fetched = await work.Repository.Fetch(remote, "trunk", ct);

        // Assert
        fetched.ShouldBe(second);
        fetched.ShouldNotBe(first);
    }

    [Fact]
    public async Task A_commit_with_a_submodule_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        await server.AddSubmodule(ct);
        var start = await work.Repository.Fetch(new GitRemote(server.Address, null), "trunk", ct);
        Func<Task> change = async () => await work.Repository.Switch(work.Files, null, start, ct);
        Func<Task> commit = async () => await work.Commit(start, ct);

        // Act
        var onSwitch = await change.ShouldThrow<InvalidOperationException>();
        var onCommit = await commit.ShouldThrow<InvalidOperationException>();

        // Assert
        onSwitch.Message.ShouldContain("inner", StringComparison.Ordinal);
        onCommit.Message.ShouldContain("inner", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_login_in_the_home_directory_is_not_used()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var home = new TemporaryDirectory();
        home.Write(".netrc", "machine localhost login person password private\n");
        using var variable = new EnvironmentVariableScope("HOME", home.Path);
        using var work = new GitWork();
        await using var server = await GitServer.Start("secret", ct, ("a.txt", "a\n"));
        Func<Task> fetch = async () => await work.Repository.Fetch(new GitRemote(server.Address, null), "trunk", ct);

        // Act
        await fetch.ShouldThrow<InvalidOperationException>();

        // Assert
        server.Authorizations.ShouldAllSatisfy(static header => header.ShouldBeNull());
    }

    [Fact]
    public async Task A_proxy_never_sees_the_token_for_this_machine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var proxy = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        await using var server = await GitServer.Start("secret", ct, ("a.txt", "a\n"));
        using var variable = new EnvironmentVariableScope("http_proxy", proxy.Address.GetLeftPart(UriPartial.Authority));
        using var work = new GitWork();

        // Act
        await work.Repository.Fetch(new GitRemote(server.Address, "secret"), "trunk", ct);

        // Assert
        proxy.Authorizations.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_address_keeps_its_escapes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var work = new GitWork();
        await using var server = await GitServer.Start(null, ct, ("a.txt", "a\n"));
        Directory.Move(server.Repository, Path.Join(Path.GetDirectoryName(server.Repository), "a name.git"));
        var remote = new GitRemote(new Uri(server.Address, "a%20name.git"), null);

        // Act
        var branch = await work.Repository.DefaultBranch(remote, ct);

        // Assert
        branch.ShouldBe("trunk");
    }
}
