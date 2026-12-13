namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests which documentation files the link verifier selects; the rules for links are tested through the command.</summary>
public sealed class LinkVerifierTests
{
    [Fact]
    public async Task Configured_patterns_select_the_files_and_exclusions_remove_them()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, """["README.md", "docs/*.md"]""", """["docs/drafts/*"]""");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, [], TestContext.Current.CancellationToken);

        // Assert
        verification.FileCount.ShouldBe(3);
        verification.Issues.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("guides/*.md")]
    [InlineData("docs/*.txt")]
    [InlineData("CHANGELOG.md")]
    public async Task A_configured_pattern_that_matches_no_file_is_an_issue(string pattern)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, $"""["README.md", "{pattern}"]""", "[]");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, [], TestContext.Current.CancellationToken);

        // Assert
        verification.FileCount.ShouldBe(1);
        verification.Issues.ShouldBe([new VerificationIssue(".config/sharedkernel-repo.json", $"$.links.include pattern '{pattern}' matches no file.")]);
    }

    [Fact]
    public async Task Requested_paths_replace_the_configured_patterns_and_keep_the_exclusions()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, """["README.md"]""", """["docs/drafts/*"]""");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, ["docs", "docs/guide.md"], TestContext.Current.CancellationToken);

        // Assert
        verification.FileCount.ShouldBe(2);
        verification.Issues.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("docs/images")]
    [InlineData("docs/images/logo.png")]
    [InlineData("docs/mistyped")]
    [InlineData("../elsewhere.md")]
    public async Task A_requested_path_that_names_no_documentation_file_of_the_repository_is_an_issue(string path)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, """["README.md"]""", "[]");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, [path], TestContext.Current.CancellationToken);

        // Assert
        verification.FileCount.ShouldBe(0);
        verification.Issues.ShouldBe([new VerificationIssue(path, "names no documentation file.")]);
    }

    [Fact]
    public async Task A_requested_documentation_file_that_is_missing_cannot_be_read()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, """["README.md"]""", "[]");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, ["docs/missing.md"], TestContext.Current.CancellationToken);

        // Assert
        verification.Issues.ShouldBe([new VerificationIssue("docs/missing.md", "cannot be read.")]);
    }

    [UnixFact]
    public async Task A_linked_directory_is_not_searched()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        LinkRepository.Write(root.Path, """["docs/*.md"]""", "[]");
        File.CreateSymbolicLink(Path.Combine(root.Path, "docs", "again"), "drafts");

        // Act
        var verification = await LinkVerifier.Verify(root.Path, [], TestContext.Current.CancellationToken);

        // Assert
        verification.FileCount.ShouldBe(3);
        verification.Issues.ShouldBeEmpty();
    }
}
