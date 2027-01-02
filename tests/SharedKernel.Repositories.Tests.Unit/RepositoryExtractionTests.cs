namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests the extraction of some paths of a repository with their history.</summary>
public static class RepositoryExtractionTests
{
    private static readonly string[] Kept = ["src/Kept/"];

    [Fact(SkipUnless = nameof(ExtractionClone.HasFilterRepo), SkipType = typeof(ExtractionClone), Skip = "git-filter-repo is not installed.")]
    public static async Task An_extracted_repository_keeps_the_history_of_a_moved_file_and_drops_other_paths()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = new RepositoryExtraction();
        var source = await ExtractionClone.Git(clone.Source, ct, "rev-parse", "HEAD");

        // Act
        var record = await extraction.Run(clone.Root, "Kept", "owner/source", await extraction.Plan(clone.Root, Kept, ct), null, ct);
        await clone.Shell("git add provenance; git commit -qm provenance", ct);
        var problems = await extraction.Verify(clone.Root, ct);
        var moved = await ExtractionClone.Git(clone.Root, ct, "log", "--follow", "--format=%s", "--", "src/Kept/A.cs");
        var other = await ExtractionClone.Git(clone.Root, ct, "log", "--all", "--format=%h", "--", "src/Other");
        var untouched = await ExtractionClone.Git(clone.Source, ct, "rev-parse", "HEAD");

        // Assert
        problems.ShouldBeEmpty();
        record.SourceRevision.ShouldBe(source);
        moved.ShouldBe($"fourth (owner/source#{4})\nthird\nsecond other/repo#{2}\nfirst");
        other.ShouldBe(string.Empty);
        untouched.ShouldBe(source, "The source repository is not touched.");
    }

    [UnixFact]
    public static async Task The_filter_receives_the_kept_paths_and_every_earlier_name_and_the_record_holds()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = await clone.UseFakeFilter(ct);

        // Act
        var plan = await extraction.Plan(clone.Root, Kept, ct);
        var record = await extraction.Run(clone.Root, "Kept", "owner/source", plan, null, ct);
        var problems = await extraction.Verify(clone.Root, ct);

        // Assert
        clone.Kept().ShouldBe("literal:src/Kept/\nregex:^old\\/First\\.cs$\nregex:^old\\/Middle\\.cs$\n");
        record.Cluster.ShouldBe("Kept");
        record.SourceRepository.ShouldBe("owner/source");
        record.FilterRepoVersion.ShouldBe("fake");
        problems.ShouldBeEmpty();
    }

    [Fact(SkipUnless = nameof(ExtractionClone.HasFilterRepo), SkipType = typeof(ExtractionClone), Skip = "git-filter-repo is not installed.")]
    public static async Task A_mailmap_replaces_the_address_of_every_author_and_committer()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = new RepositoryExtraction();
        var mailmap = await clone.WriteMailmap(ct);

        // Act
        await extraction.Run(clone.Root, "Kept", "owner/source", await extraction.Plan(clone.Root, Kept, ct), mailmap, ct);
        var identities = await ExtractionClone.Git(clone.Root, ct, "log", "--all", "--format=%an <%ae>%n%cn <%ce>");

        // Assert
        identities.Split('\n').Distinct(StringComparer.Ordinal).ShouldBe(["Public <public@example.invalid>"]);
    }

    [UnixFact]
    public static async Task The_filter_receives_the_mailmap()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = await clone.UseFakeFilter(ct, "echo \"$5 $6\" >&2; exit 1");
        var plan = await extraction.Plan(clone.Root, Kept, ct);
        var mailmap = await clone.WriteMailmap(ct);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await extraction.Run(clone.Root, "Kept", "owner/source", plan, mailmap, ct));

        // Assert
        exception.Message.ShouldContain("--mailmap " + mailmap, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("echo changed >> provenance/paths.txt", "paths.txt does not have the recorded SHA-256 hash.")]
    [InlineData("echo changed > provenance/commit-map", "commit-map does not map the source revision to the filtered revision.")]
    [InlineData("git checkout -q --orphan new; git commit -qm new", "The filtered revision is not in the history of HEAD.")]
    public static async Task A_record_that_does_not_match_the_repository_is_reported(string change, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = await clone.UseFakeFilter(ct);
        await extraction.Run(clone.Root, "Kept", "owner/source", await extraction.Plan(clone.Root, Kept, ct), null, ct);
        await clone.Shell(change, ct);

        // Act
        var problems = await extraction.Verify(clone.Root, ct);

        // Assert
        problems.ShouldHaveSingleItem().ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("null")]
    [InlineData("{}")]
    public static async Task A_record_that_is_not_valid_is_refused(string record)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        await clone.Shell($"mkdir provenance; echo '{record}' > provenance/source.json", ct);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await new RepositoryExtraction().Verify(clone.Root, ct));

        // Assert
        exception.Message.ShouldContain("is not a valid record", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("--no-local", "echo new > new.txt", "src/Kept/", "The clone has changes.")]
    [InlineData("--depth 1", "true", "src/Kept/", "The clone is shallow")]
    [InlineData("--no-local", "git branch other", "src/Kept/", "The clone holds refs/heads/other")]
    [InlineData("--no-local", "git update-ref refs/tags/v1 HEAD", "src/Kept/", "The clone holds refs/tags/v1")]
    [InlineData("--no-local", "true", "src/Missing/", "No tracked file is at src/Missing/.")]
    [InlineData("--no-local", "true", "src/Kept", "No tracked file is at src/Kept.")]
    [InlineData("--no-local", "echo x > 'a==>b'; git add .; git commit -qm x", "a==>b", "a==>b cannot be kept")]
    [InlineData("--no-local", "echo x > provenance; git add .; git commit -qm x", "provenance", "provenance cannot be kept")]
    [InlineData("--no-local", "mkdir provenance; echo x > provenance/x; git add .; git commit -qm x", "provenance/x", "provenance/x cannot be kept")]
    public static async Task A_clone_or_path_that_cannot_be_extracted_is_refused(string cloneOptions, string change, string path, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct, cloneOptions);
        await clone.Shell(change, ct);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await new RepositoryExtraction().Plan(clone.Root, [path], ct));

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("true")]
    [InlineData("git rm -q old/Middle.cs; git commit -qm gone")]
    public static async Task An_earlier_name_that_another_file_took_is_left_out(string later)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        await clone.Shell("mkdir old; echo private > old/Middle.cs; git add .; git commit -qm reuse; " + later, ct);

        // Act
        var plan = await new RepositoryExtraction().Plan(clone.Root, Kept, ct);

        // Assert
        plan.ReusedPaths.ShouldBe(["old/Middle.cs"]);
        plan.EarlierPaths.ShouldBeEmpty("The names before a reused one are not followed.");
    }

    [UnixTheory]
    [InlineData("git rm -q old/Middle.cs")]
    [InlineData("git mv old/Middle.cs elsewhere.cs")]
    public static async Task An_earlier_name_that_another_file_had_before_is_left_out(string end)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(
            ct, before: $"mkdir old; echo private > old/Middle.cs; git add .; git commit -qm unrelated; {end}; git commit -qm end");

        // Act
        var plan = await new RepositoryExtraction().Plan(clone.Root, Kept, ct);

        // Assert
        plan.ReusedPaths.ShouldBe(["old/Middle.cs"]);
        plan.EarlierPaths.ShouldBe(["old/First.cs"]);
    }

    [UnixFact]
    public static async Task A_link_in_the_place_of_the_record_is_not_followed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = await clone.UseFakeFilter(ct, "ln -s ../outside provenance");
        var plan = await extraction.Plan(clone.Root, Kept, ct);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await extraction.Run(clone.Root, "Kept", "owner/source", plan, null, ct));

        // Assert
        exception.Message.ShouldContain("provenance exists in the clone", StringComparison.Ordinal);
    }

    [UnixFact]
    public static async Task A_refusal_of_the_filter_is_passed_on_and_leaves_no_record()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var clone = await ExtractionClone.Create(ct);
        var extraction = await clone.UseFakeFilter(ct, "echo 'this does not look like a fresh clone' >&2; exit 1");
        var plan = await extraction.Plan(clone.Root, Kept, ct);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await extraction.Run(clone.Root, "Kept", "owner/source", plan, null, ct));

        // Assert
        exception.Message.ShouldContain("this does not look like a fresh clone", StringComparison.Ordinal);
        Directory.Exists(Path.Join(clone.Root, "provenance")).ShouldBeFalse();
    }
}
