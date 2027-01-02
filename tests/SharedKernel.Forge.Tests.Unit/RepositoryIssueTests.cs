namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how an issue of a forge is asked for its labels.</summary>
public sealed class RepositoryIssueTests
{
    [Theory]
    [InlineData("Bug", true)]
    [InlineData("bugs", false)]
    public void A_label_is_found_without_regard_to_case(string label, bool expected)
    {
        // Arrange
        var issue = new RepositoryIssue(4, "Title", "Body", "developer", ["bug"], true, new Uri("https://forge.example/owner/name"));

        // Act
        var found = issue.HasLabel(label);

        // Assert
        found.ShouldBe(expected);
    }
}
