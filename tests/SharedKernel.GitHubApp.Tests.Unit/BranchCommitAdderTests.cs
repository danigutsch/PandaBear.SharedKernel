using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests <see cref="BranchCommitAdder"/> against local repositories, whose remote is a local bare repository.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class BranchCommitAdderTests
{
    [Theory]
    [InlineData("HEAD")]
    [InlineData("--help")]
    [InlineData("abc123")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task A_commit_that_is_not_a_full_ID_is_refused_before_git_runs(string id)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, _) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var adder = new BranchCommitAdder(repository.RootPath);

        Func<Task> addAct = async () => await adder.Add("origin", "feature/a", [new LocalCommit(id, "x", ["x"])], ct);
        Func<Task> readAct = async () => await adder.ReadSignature(id, ct);

        // Act
        var add = await addAct.ShouldThrow<GitHubAppException>();
        var read = await readAct.ShouldThrow<GitHubAppException>();

        // Assert
        add.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        read.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
    }

    [Fact]
    public async Task Missing_arguments_are_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var adder = new BranchCommitAdder("unused");
        LocalCommit[] commits = [new(new string('a', 40), "x", ["x"])];
        Func<Task> readAct = async () => await adder.Read(null!, false, ct);
        Func<Task> remoteAct = async () => await adder.Add(null!, "feature/a", commits, ct);
        Func<Task> branchAct = async () => await adder.Add("origin", null!, commits, ct);
        Func<Task> commitsAct = async () => await adder.Add("origin", "feature/a", null!, ct);
        Func<Task> emptyAct = async () => await adder.Add("origin", "feature/a", [], ct);
        Func<Task> signatureAct = async () => await adder.ReadSignature(null!, ct);

        // Act
        var read = await readAct.ShouldThrow<ArgumentNullException>();
        var remote = await remoteAct.ShouldThrow<ArgumentNullException>();
        var branch = await branchAct.ShouldThrow<ArgumentNullException>();
        var missing = await commitsAct.ShouldThrow<ArgumentNullException>();
        var empty = await emptyAct.ShouldThrow<ArgumentOutOfRangeException>();
        var signature = await signatureAct.ShouldThrow<ArgumentNullException>();

        // Assert
        read.ParamName.ShouldBe("revisions");
        remote.ParamName.ShouldBe("remote");
        branch.ParamName.ShouldBe("branch");
        missing.ParamName.ShouldBe("commits");
        empty.ParamName.ShouldBe("commits");
        signature.ParamName.ShouldBe("commitId");
    }

    [Fact]
    public async Task Read_describes_the_commits_in_the_given_order_and_changes_nothing()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var workflow = await repository.CommitWorkflow();
        var rename = await repository.CommitRename(".github/moved.yml");
        var before = await repository.LocalState();

        // Act
        var commits = await new BranchCommitAdder(repository.RootPath).Read(["HEAD", workflow], false, TestContext.Current.CancellationToken);

        // Assert
        commits.Select(static commit => commit.Id).ShouldBe([rename, workflow]);
        commits.Select(static commit => commit.Headline).ShouldBe(["ci: rename .github/shared.yml", "ci: change .github/workflows/ci.yml"]);
        commits[0].Paths.ShouldBe([".github/moved.yml", ".github/shared.yml"]);
        commits[1].Paths.ShouldBe([".github/workflows/ci.yml"]);
        var after = await repository.LocalState();
        after.ShouldBe(before);
        var fetched = await repository.HasFetched();
        fetched.ShouldBeFalse();
    }

    [Fact]
    public async Task Read_refuses_a_file_outside_the_default_directory_unless_the_caller_allows_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.Commit("src.txt", "s\n");
        var adder = new BranchCommitAdder(repository.RootPath);
        Func<Task> refusedAct = async () => await adder.Read([commit], false, ct);

        // Act
        var refused = await refusedAct.ShouldThrow<GitHubAppException>();
        var allowed = await adder.Read([commit], true, ct);

        // Assert
        refused.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        refused.Message.ShouldBe($"Commit {commit} changes 'src.txt', which is outside .github/.");
        allowed.ShouldHaveSingleItem().Paths.ShouldBe(["src.txt"]);
    }

    [Fact]
    public async Task Read_refuses_a_root_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, root) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        Func<Task> readAct = async () => await new BranchCommitAdder(repository.RootPath).Read([root], true, ct);

        // Act
        var exception = await readAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe($"Commit {root} is a merge, a root commit or a commit without file changes, which cannot be added.");
    }

    [Fact]
    public async Task Add_puts_the_commits_on_top_of_the_remote_branch_in_the_given_order()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var first = await repository.CommitWorkflow();
        var second = await repository.Commit(".github/dependabot.yml", "version: 2\n");
        var oldTip = await repository.RemoteTip();
        var before = await repository.LocalState();

        // Act
        var added = await repository.Add(first, second);

        // Assert
        var history = await repository.RemoteHistory();
        history[..3].ShouldBe([added[1], added[0], oldTip]);
        var workflow = await repository.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: pull_request");
        var dependabot = await repository.RemoteFile(".github/dependabot.yml");
        dependabot.ShouldBe("version: 2");
        var published = await repository.RemoteFile("feature.txt");
        published.ShouldBe("feature");
        var after = await repository.LocalState();
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Add_keeps_the_author_and_the_message_and_makes_the_caller_the_committer()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitAsAnotherAuthor();

        // Act
        var added = await repository.Add(commit);

        // Assert
        var tip = added.ShouldHaveSingleItem();
        var expected = await repository.Authorship(commit);
        var actual = await repository.Authorship(tip);
        actual.ShouldBe(expected);
        var committer = await repository.Committer(tip);
        committer.ShouldBe("Test Author <test@example.invalid>");
    }

    [Fact]
    public async Task Add_refuses_a_conflict_and_names_the_file()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        await repository.PublishConflictingWorkflow();
        var commit = await repository.CommitWorkflow();
        var oldTip = await repository.RemoteTip();
        Func<Task> addAct = async () => await repository.Add(commit);

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe($"Commit {commit} conflicts with origin/feature/a in '.github/workflows/ci.yml'. Nothing was pushed.");
        var tip = await repository.RemoteTip();
        tip.ShouldBe(oldTip);
    }

    [Fact]
    public async Task Add_refuses_a_commit_whose_changes_the_branch_already_has()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();
        await repository.PublishTheChangesOf(commit);
        var oldTip = await repository.RemoteTip();
        Func<Task> addAct = async () => await repository.Add(commit);

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe($"The branch already has the changes of commit {commit}. Nothing was pushed.");
        var tip = await repository.RemoteTip();
        tip.ShouldBe(oldTip);
    }

    [Fact]
    public async Task Add_reports_a_commit_that_git_does_not_know_and_pushes_nothing()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var oldTip = await repository.RemoteTip();
        Func<Task> addAct = async () => await repository.Add(new string('a', 40));

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldStartWith("git merge-tree failed with exit code ", StringComparison.Ordinal);
        var tip = await repository.RemoteTip();
        tip.ShouldBe(oldTip);
    }

    [UnixFact]
    public async Task Add_reports_a_signing_program_that_fails_and_pushes_nothing()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();
        await repository.FailToSignCommits();
        var oldTip = await repository.RemoteTip();
        Func<Task> addAct = async () => await repository.Add(commit);

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldStartWith("git commit-tree failed with exit code ", StringComparison.Ordinal);
        var tip = await repository.RemoteTip();
        tip.ShouldBe(oldTip);
    }

    [UnixFact]
    public async Task Add_keeps_the_commit_that_another_writer_pushed_after_the_fetch()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();
        await repository.MoveTheBranchAfterTheFetch();
        Func<Task> addAct = async () => await repository.Add(commit);

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldStartWith("git push failed with exit code ", StringComparison.Ordinal);
        var workflow = await repository.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: schedule");
    }

    [Theory]
    [InlineData("ext::sh", "feature/a")]
    [InlineData("origin", "a..b")]
    public async Task Add_refuses_a_name_outside_the_rules_before_the_fetch(string remote, string branch)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();
        Func<Task> addAct = async () => await new BranchCommitAdder(repository.RootPath).Add(remote, branch, [new LocalCommit(commit, "x", ["x"])], ct);

        // Act
        var exception = await addAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldStartWith("The remote and the branch must be plain names", StringComparison.Ordinal);
        var fetched = await repository.HasFetched();
        fetched.ShouldBeFalse();
    }

    [Fact]
    public async Task A_commit_without_a_signature_has_none()
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();

        // Act
        var signature = await new BranchCommitAdder(repository.RootPath).ReadSignature(commit, TestContext.Current.CancellationToken);

        // Assert
        signature.ShouldBe("none");
    }

    [UnixTheory]
    [InlineData("GOODSIG 1234567890ABCDEF Test Signer\\n[GNUPG:] TRUST_FULLY 0 pgp", "good, by Test Signer")]
    [InlineData("GOODSIG 1234567890ABCDEF Test Signer", "good, of unknown validity, by Test Signer")]
    [InlineData("BADSIG 1234567890ABCDEF Test Signer", "bad, by Test Signer")]
    [InlineData("EXPSIG 1234567890ABCDEF Test Signer", "expired, by Test Signer")]
    [InlineData("EXPKEYSIG 1234567890ABCDEF Test Signer", "expired, by Test Signer")]
    [InlineData("REVKEYSIG 1234567890ABCDEF Test Signer", "made by a revoked key, by Test Signer")]
    [InlineData("ERRSIG 1234567890ABCDEF 1 8 00 0 9", "present, but this machine cannot verify it")]
    public async Task Add_signs_as_configured_and_the_signature_is_described(string status, string expected)
    {
        // Arrange
        using var repository = await PublishedBranchRepository.Create();
        var commit = await repository.CommitWorkflow();
        await repository.SignCommits(status);

        // Act
        var added = await repository.Add(commit);
        var signature = await new BranchCommitAdder(repository.RootPath).ReadSignature(added[0], TestContext.Current.CancellationToken);

        // Assert
        signature.ShouldBe(expected);
        var tip = await repository.RemoteTip();
        tip.ShouldBe(added[0]);
    }
}
