using System.Globalization;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Exercises the closing and linking references that the text of a pull request holds.</summary>
public sealed class IssueLinkReferencesTests
{
    private const string Repository = "owner/name";

    [Theory]
    [InlineData("close #12")]
    [InlineData("Closes #12")]
    [InlineData("closed #12")]
    [InlineData("fix #12")]
    [InlineData("FIXES #12")]
    [InlineData("fixed #12")]
    [InlineData("resolve #12")]
    [InlineData("Resolves: #12")]
    [InlineData("resolved\t#12")]
    [InlineData("This closes\n#12.")]
    [InlineData("(fixes #12)")]
    public void Every_closing_verb_names_the_issue_of_the_repository(string text)
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: true);

        // Assert
        links.Closing.ShouldHaveSingleItem().ShouldBe(new IssueLink(Repository, 12));
        links.Linking.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("#12")]
    [InlineData("See #12")]
    [InlineData("References #12")]
    [InlineData("prefixes #12")]
    [InlineData("prefix#12")]
    [InlineData("closing #12")]
    [InlineData("closes 12")]
    [InlineData("closes #12a")]
    [InlineData("closes issue #12")]
    public void A_mention_is_not_a_closing_reference(string text)
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: false);

        // Assert
        links.Closing.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("fixes#12", "fixes#12")]
    [InlineData("Closed:#12 and Closed:#12", "Closed:#12")]
    [InlineData("(resolve:other/repo#12)", "resolve:other/repo#12")]
    public void A_closing_verb_directly_before_its_reference_is_refused(string text, string expectedUnspaced)
    {
        // Act
        var read = () => IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: false);

        // Assert
        var exception = read.ShouldThrow<InvalidDataException>();
        exception.Message.ShouldBe($"A closing verb stands directly before its reference, which the forge does not read as closing: {expectedUnspaced}. Write it with a space, such as Closes #12.");
    }

    [Theory]
    [InlineData("Closes owner/fix#12")]
    [InlineData("Closes owner/my-fix#12")]
    [InlineData("Closes fixes/name#12")]
    [InlineData("Closes owner/a.close#12")]
    public void A_repository_whose_name_holds_a_closing_verb_is_not_an_unspaced_reference(string text)
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: false);

        // Assert
        links.Closing.ShouldHaveSingleItem().Number.ShouldBe(12);
    }

    [Fact]
    public void The_title_the_description_and_the_branch_are_read_in_that_order_and_each_issue_once()
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Fixes #3", "Closes other/repo#3, closes #3 and resolves owner/name#3", "fix #1", withLinks: false);

        // Assert
        links.Closing.ShouldBe([new IssueLink(Repository, 3), new IssueLink("other/repo", 3), new IssueLink(Repository, 1)]);
    }

    [Fact]
    public void The_title_and_the_branch_are_plain_text()
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "`Fixes #3`", string.Empty, "> closes #4", withLinks: false);

        // Assert
        links.Closing.ShouldBe([new IssueLink(Repository, 3), new IssueLink(Repository, 4)]);
    }

    [Theory]
    [InlineData("Refs #12")]
    [InlineData("ref #12")]
    [InlineData("Ref: #12")]
    [InlineData("Part of #12")]
    [InlineData("part  of: #12")]
    public void Every_linking_form_names_the_issue_without_closing_it(string text)
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: true);

        // Assert
        links.Linking.ShouldHaveSingleItem().ShouldBe(new IssueLink(Repository, 12));
        links.Closing.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("See #12")]
    [InlineData("Related to #12")]
    [InlineData("prefs #12")]
    [InlineData("apart of #12")]
    [InlineData("refs#12")]
    public void Another_mention_is_not_a_linking_reference(string text)
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: true);

        // Assert
        links.Linking.ShouldBeEmpty();
    }

    [Fact]
    public void Linking_references_are_left_out_unless_asked_for()
    {
        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", "Refs #12", "topic", withLinks: false);

        // Assert
        links.Linking.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Fixes ../private#3")]
    [InlineData("Fixes owner/.#3")]
    [InlineData("Fixes #0")]
    [InlineData("Fixes #99999999999999999999")]
    [InlineData("Refs ./name#3")]
    public void A_reference_that_cannot_be_part_of_a_request_address_fails(string text)
    {
        // Arrange
        var read = () => IssueLinkReferences.Read(Repository, "Title", text, "topic", withLinks: true);

        // Act
        var exception = read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldBe("A reference names an invalid repository or issue number.");
    }

    [Fact]
    public void Thirty_two_distinct_references_are_read()
    {
        // Arrange
        var body = string.Concat(Enumerable.Range(1, 20).Select(static number => string.Create(CultureInfo.InvariantCulture, $"Closes #{number}\n")))
            + string.Concat(Enumerable.Range(21, 12).Select(static number => string.Create(CultureInfo.InvariantCulture, $"Refs #{number}\n")));

        // Act
        var links = IssueLinkReferences.Read(Repository, "Title", body, "topic", withLinks: true);

        // Assert
        links.Closing.Count.ShouldBe(20);
        links.Linking.Count.ShouldBe(12);
    }

    [Fact]
    public void More_than_32_distinct_references_fail()
    {
        // Arrange
        var body = string.Concat(Enumerable.Range(1, 20).Select(static number => string.Create(CultureInfo.InvariantCulture, $"Closes #{number}\n")))
            + string.Concat(Enumerable.Range(21, 13).Select(static number => string.Create(CultureInfo.InvariantCulture, $"Refs #{number}\n")));
        var read = () => IssueLinkReferences.Read(Repository, "Title", body, "topic", withLinks: true);

        // Act
        var exception = read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldBe("The pull request holds more than 32 distinct references.");
    }

    [Fact]
    public void Text_at_the_length_limit_is_read()
    {
        // Arrange
        var body = new string(' ', (256 * 1024) - "Closes #3".Length - "topic".Length);

        // Act
        var links = IssueLinkReferences.Read(Repository, "Closes #3", body, "topic", withLinks: false);

        // Assert
        links.Closing.ShouldHaveSingleItem();
    }

    [Fact]
    public void Text_one_character_over_the_length_limit_fails()
    {
        // Arrange
        var body = new string(' ', (256 * 1024) - "Closes #3".Length - "topic".Length + 1);
        var read = () => IssueLinkReferences.Read(Repository, "Closes #3", body, "topic", withLinks: false);

        // Act
        var exception = read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldBe("The title, description and branch name of the pull request exceed 256 KiB.");
    }
}
