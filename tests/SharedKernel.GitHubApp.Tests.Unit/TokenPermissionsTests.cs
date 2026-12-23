namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class TokenPermissionsTests
{
    [Fact]
    public void A_list_of_pairs_parses_in_order()
    {
        // Act
        var permissions = TokenPermissions.Parse("contents=write, pull_requests=write,metadata=read");

        // Assert
        permissions.ShouldBe(new Dictionary<string, string> { ["contents"] = "write", ["pull_requests"] = "write", ["metadata"] = "read" });
    }

    [Theory]
    [InlineData("")]
    [InlineData("contents")]
    [InlineData("contents=")]
    [InlineData("=write")]
    [InlineData("contents=owner")]
    [InlineData("Contents=write")]
    [InlineData("contents=write,contents=read")]
    [InlineData("contents=write=read")]
    public void A_malformed_list_is_refused(string text)
    {
        // Act
        Action exceptionAct = () => TokenPermissions.Parse(text);
        var exception = exceptionAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("name=level", StringComparison.Ordinal);
    }
}
