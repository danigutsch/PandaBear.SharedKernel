namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>
/// Pins the issue and pull request references that <see cref="IssueReferenceRules"/> finds in lines of source,
/// configuration, and documentation files, and the values that only look like references.
/// </summary>
public sealed class IssueReferenceRulesTests
{
    [Theory]
    [InlineData("    // Fixed upstream in #123; remove the workaround then.")]
    [InlineData("    /// <remarks>See owner/name#45 for the background.</remarks>")]
    [InlineData("# Tracked in #45 until the runner image updates.")]
    [InlineData("  - run: dotnet test # flaky, see GH-77")]
    [InlineData("# Keep until PR-396 merges")]
    [InlineData("dotnet_diagnostic.CA1000.severity = none # see ViajantesTurismo#705")]
    [InlineData("""        "Members must be documented (see issue 123).",""")]
    [InlineData("""    private const string Description = "Introduced by PR #396 and Epic #6.";""")]
    [InlineData("// Follows the plan in pull request 12.")]
    [InlineData("# Waits on merge request 9 upstream.")]
    [InlineData("// Part of epic 6.")]
    [InlineData("// The adoption remains in ViajantesTurismo#705.")]
    [InlineData("""        var key = "Fixed in #2";""")]
    [InlineData("/obj/ # issue-945 artifacts")]
    public void A_bare_reference_in_a_code_or_configuration_line_is_found(string line)
    {
        // Act
        var findings = IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

        // Assert
        findings.ShouldBe([IssueReferenceRules.BareIssueOrPullRequestReference]);
    }

    [Theory]
    [InlineData("// See https://github.com/dotnet/runtime/issues/12345.", IssueReferenceRules.GitHubIssueOrPullRequestUrl)]
    [InlineData("# https://github.com/actions/runner/pull/6", IssueReferenceRules.GitHubIssueOrPullRequestUrl)]
    [InlineData("// See https://gitlab.com/group/project/-/issues/5.", IssueReferenceRules.ForgeIssueOrPullRequestUrl)]
    [InlineData("# (https://gitlab.com/group/project/-/merge_requests/9)", IssueReferenceRules.ForgeIssueOrPullRequestUrl)]
    [InlineData("<!-- https://codeberg.org/owner/name/pulls/3 -->", IssueReferenceRules.ForgeIssueOrPullRequestUrl)]
    [InlineData("""        HelpLinkUri = "https://bitbucket.org/owner/name/pull-requests/8",""", IssueReferenceRules.ForgeIssueOrPullRequestUrl)]
    [InlineData("// See issues/945 for the history.", IssueReferenceRules.RepositoryRelativeIssueOrPullRequest)]
    public void An_issue_or_pull_request_link_is_found(string line, string expected)
    {
        // Act
        var findings = IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

        // Assert
        findings.ShouldBe([expected]);
    }

    [Theory]
    [InlineData("    #region Fields")]
    [InlineData("#if DEBUG")]
    [InlineData("#pragma warning disable CA1000")]
    [InlineData("#nullable enable")]
    [InlineData("#line 15 \"Generated.cs\"")]
    [InlineData("#!/usr/bin/env bash")]
    [InlineData("# Install the pinned tools before the first build.")]
    [InlineData("## 2 Configuration")]
    [InlineData("""            onPrimary: Pair("#ffffff", "#111827"),""")]
    [InlineData("""        PrimaryColor = "#112233",""")]
    [InlineData("""  "textColor": "#000000",""")]
    [InlineData("""<rect fill='#000' stroke="#333333"/>""")]
    [InlineData("    --site-color-surface: light-dark(#ffffff, #111827);")]
    [InlineData("""builder.Append("color:var(--document-text-color,#111);background:rgb(#123 / 50%)");""")]
    [InlineData("    background-color: #495057;")]
    [InlineData("style node fill:#e7f5ff,stroke:#123456")]
    [InlineData("""{"#1": "first", "#2": "second"}""")]
    [InlineData("""    [InlineData("ka/#1/#2")]""")]
    [InlineData("/// Conditions of UTS #39 section 3.1.1.1, UAX #31, and UTR #36.")]
    [InlineData("// Unicode Technical Standard #39 and Unicode Standard Annex #15.")]
    [InlineData("/// <summary>Reads a PKCS#8 key or a PKCS #12 archive.</summary>")]
    [InlineData("// C#12 collection expressions.")]
    [InlineData("""            .Replace("<", "#60;", StringComparison.Ordinal)""")]
    [InlineData("""html.ShouldContain("<p>Par&#225;grafo</p>");""")]
    [InlineData("A[\"Behavior#60;Result#60;Guid#62;#62;\"]")]
    [InlineData("""var key = ObjectStorageKey.From("media/café #1.jpg");""")]
    [InlineData("// See https://example.com/reference/#123.")]
    [InlineData("/// Duplicates get the suffix <c>#2</c>, then <code>#3</code>.")]
    [InlineData("""        keys.ShouldBe(["vault.json|x#2", createdId + "#2"]);""")]
    [InlineData("""    [InlineData(" #000000 ", '#00 000')]""")]
    [InlineData("""        const string text = "{\"light\":\"#000000\"}";""")]
    [InlineData("Use the `#1` suffix.")]
    [InlineData("Revision 945 and step 3 remain supported.")]
    public void A_value_that_only_looks_like_a_reference_is_not_found(string line)
    {
        // Act
        var findings = IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

        // Assert
        findings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("    border: 1px solid #333;")]
    [InlineData("    box-shadow: 0 0 0 0.25rem #12345678, inset 0 1px #000;")]
    public void A_color_in_a_style_sheet_declaration_is_not_a_reference(string line)
    {
        // Act
        var styleSheet = IssueReferenceRules.Findings(line, ReferenceSyntax.Css);
        var text = IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

        // Assert
        styleSheet.ShouldBeEmpty();
        text.ShouldBe([IssueReferenceRules.BareIssueOrPullRequestReference], "Outside a style sheet the property gives no color context.");
    }

    [Fact]
    public void A_reference_in_a_style_sheet_comment_is_found()
    {
        // Act
        var findings = IssueReferenceRules.Findings("/* Remove once #123 ships. */", ReferenceSyntax.Css);

        // Assert
        findings.ShouldBe([IssueReferenceRules.BareIssueOrPullRequestReference]);
    }

    [Fact]
    public void Each_kind_of_finding_is_reported_once_per_line_in_a_fixed_order()
    {
        // Arrange
        const string line = "#1 #2 issues/3 https://gitlab.com/g/p/-/issues/4 https://github.com/o/r/pull/5 https://github.com/o/r/pull/6";

        // Act
        var findings = IssueReferenceRules.Findings(line, ReferenceSyntax.Text);

        // Assert
        findings.ShouldBe(
        [
            IssueReferenceRules.GitHubIssueOrPullRequestUrl,
            IssueReferenceRules.ForgeIssueOrPullRequestUrl,
            IssueReferenceRules.RepositoryRelativeIssueOrPullRequest,
            IssueReferenceRules.BareIssueOrPullRequestReference,
        ]);
    }

    [Theory]
    [InlineData("https://gitlab.com/group/project/-/issues")]
    [InlineData("https://gitlab.com/group/project/-/issues/new")]
    [InlineData("ftp://example.com/issues/5")]
    [InlineData("issues/5")]
    [InlineData("https://GitHub.com/o/r/issues/1")]
    public void Only_an_issue_URL_of_a_forge_other_than_github_is_a_forge_link(string value)
    {
        // Act
        var forgeLink = IssueReferenceRules.IsForgeIssueOrPullRequestUrl(value);

        // Assert
        forgeLink.ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://github.com/o/r/issues/1", true)]
    [InlineData("HTTPS://github.com/o/r/pull/2?tab=files#top", true)]
    [InlineData("https:github.com/o/r/issues/1", false)]
    [InlineData("https://github.com", false)]
    [InlineData("https://github.com/o/r/issues/new", false)]
    [InlineData("https://gitlab.com/o/r/issues/1", false)]
    [InlineData("ftp://github.com/o/r/issues/1", false)]
    public void A_github_link_names_an_issue_or_pull_request_number(string value, bool expected)
    {
        // Act
        var gitHubLink = IssueReferenceRules.IsGitHubIssueOrPullRequestUrl(value);

        // Assert
        gitHubLink.ShouldBe(expected);
    }
}
