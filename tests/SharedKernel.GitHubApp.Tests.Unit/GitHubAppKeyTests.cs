namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class GitHubAppKeyTests
{
    [Fact]
    public void A_private_key_parses()
    {
        // Act
        using var key = GitHubAppKey.Parse(TestKeys.PrivatePem);

        // Assert
        key.KeySize.ShouldBe(2048);
    }

    [Fact]
    public void Garbage_a_public_key_and_a_small_key_are_refused_without_repeating_the_text()
    {
        // Arrange
        var texts = new[] { "not a key", TestKeys.PublicPem, TestKeys.SmallPem };

        foreach (var text in texts)
        {
            // Act
            Action exceptionAct = () => GitHubAppKey.Parse(text).Dispose();
            var exception = exceptionAct.ShouldThrow<GitHubAppException>();

            // Assert
            exception.Message.ShouldNotContain("BEGIN", StringComparison.Ordinal);
            exception.Message.ShouldContain("RSA private key", StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_missing_or_oversized_file_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var large = Path.Combine(directory.Path, "large.pem");
        File.WriteAllText(large, new string('a', GitHubAppKey.MaxFileBytes + 1));

        // Act
        Action missingAct = () => GitHubAppKey.ReadFile(Path.Combine(directory.Path, "none.pem"));
        var missing = missingAct.ShouldThrow<GitHubAppException>();
        Action oversizedAct = () => GitHubAppKey.ReadFile(large);
        var oversized = oversizedAct.ShouldThrow<GitHubAppException>();

        // Assert
        missing.Message.ShouldContain("does not exist", StringComparison.Ordinal);
        oversized.Message.ShouldContain("larger than", StringComparison.Ordinal);
    }
}
