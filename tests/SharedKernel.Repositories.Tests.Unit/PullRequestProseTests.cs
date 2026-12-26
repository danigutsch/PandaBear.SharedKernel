namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Exercises which parts of a pull request description count as prose that can name an issue.</summary>
public sealed class PullRequestProseTests
{
    [Theory]
    [InlineData("`Fixes #3`")]
    [InlineData("``Fixes ` #3``")]
    [InlineData("Here is `a full span\nCloses #3`.")]
    [InlineData("```text\nresolves #3\n```")]
    [InlineData("   ````\n```\nresolves #3\n````")]
    [InlineData("~~~\nCloses #3")]
    [InlineData("> closes #3")]
    [InlineData("  > closes #3")]
    [InlineData("> A quoted rule\nthat closes #3 on its next line")]
    [InlineData("<!-- closes #3 -->")]
    [InlineData("<!--\ncloses #3\n\nfixes #3\n-->")]
    [InlineData("<!-- never ended\n\ncloses #3")]
    [InlineData("Closes `the issue` #3")]
    [InlineData("Closes <!-- the issue --> #3")]
    [InlineData("Closes\n\n#3")]
    [InlineData("Closes\n```\ncode\n```\n#3")]
    public void A_reference_in_or_across_code_a_comment_a_quote_or_a_paragraph_break_does_not_count(string body)
    {
        // Act
        var closing = IssueLinkReferences.Read("owner/name", "Title", body, "topic", withLinks: false).Closing;

        // Assert
        closing.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Closes #3")]
    [InlineData("An unmatched ` in ordinary prose.\n\nCloses #3")]
    [InlineData("An unmatched ` in ordinary prose. Closes #3")]
    [InlineData("A span cannot cross `a paragraph\n\nCloses #3` break")]
    [InlineData("Two ticks `` do not close one ` tick. Closes #3")]
    [InlineData("An escaped \\` tick. Closes #3 and another \\` tick")]
    [InlineData("```\nsample\n```\nCloses #3")]
    [InlineData("> A quoted rule\n\nCloses #3")]
    [InlineData("<!-- a note -->\nCloses #3")]
    [InlineData("Closes #3 <!-- a note -->")]
    [InlineData("Not a comment <! -- so\r\nCloses #3")]
    [InlineData("- Closes #3\n- `code`")]
    public void A_reference_in_the_remaining_prose_counts(string body)
    {
        // Act
        var closing = IssueLinkReferences.Read("owner/name", "Title", body, "topic", withLinks: false).Closing;

        // Assert
        closing.ShouldHaveSingleItem().ShouldBe(new IssueLink("owner/name", 3));
    }

    [Fact]
    public void Each_removed_part_and_blank_line_leaves_a_mark_that_keeps_the_text_around_it_apart()
    {
        // Act
        var prose = PullRequestProse.Read("Closes\n```\ncode\n```\n#3 and fixes`x` #4");

        // Assert
        prose.ShouldBe("Closes\n|\n|\n|\n#3 and fixes| #4");
    }
}
