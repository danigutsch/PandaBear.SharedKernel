namespace SharedKernel.Markdown.Tests.Unit;

/// <summary>Exercises the shared heading and link scan on native Markdown examples containing literal fences.</summary>
public sealed class MarkdownFenceTests
{
    [Theory]
    [InlineData("````markdown", "```", "`````")]
    [InlineData("~~~~", "~~~", "~~~~")]
    [InlineData("```text", "~~~", "```")]
    [InlineData("~~~note", "~~~ still part of the example", "   ~~~\t")]
    [InlineData("```", "    ```", "```")]
    public void Literal_fences_in_a_sample_do_not_publish_its_heading_or_link(string opening, string literal, string closing)
    {
        // Arrange
        string[] lines = ["# Before", opening, literal, "# Sample heading", "[Example](missing.md)", closing, "# After"];

        // Act
        var visible = MarkdownHeadings.NonFencedLines(lines).ToArray();
        var anchors = MarkdownHeadings.Read(lines).Select(static heading => heading.Anchor).ToArray();

        // Assert
        visible.ShouldBe([(1, "# Before"), (7, "# After")]);
        anchors.ShouldBe(["before", "after"]);
    }

    [Theory]
    [InlineData("    ```")]
    [InlineData("\t~~~")]
    [InlineData("```code `span`")]
    public void An_indented_code_line_or_invalid_backtick_info_string_leaves_the_following_heading_visible(string line)
    {
        // Act
        var headings = MarkdownHeadings.Read([line, "# Visible"]).ToArray();

        // Assert
        headings.ShouldHaveSingleItem().Anchor.ShouldBe("visible");
    }
}
