namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which Git gets a question about credential helpers.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
public sealed class GitVersionTests
{
    [Theory]
    [InlineData("git version 2.32.0\n")]
    [InlineData("git version 2.39.5 (Apple Git-154)\n")]
    [InlineData("git version 2.47.1.windows.1\n")]
    [InlineData("git version 3.0\n")]
    public void A_git_that_reads_the_given_configuration_is_accepted(string output)
    {
        // Act
        var isAccepted = GitVersion.ReadsGivenConfiguration(output);

        // Assert
        isAccepted.ShouldBeTrue();
    }

    [Theory]
    [InlineData("git version 2.31.9\n")]
    [InlineData("git version 1.99\n")]
    [InlineData("git version 3\n")]
    [InlineData("git version x.40\n")]
    [InlineData("git version -3.40\n")]
    [InlineData("other 2.40\n")]
    [InlineData("")]
    public void A_git_that_would_read_the_settings_of_the_user_is_refused(string output)
    {
        // Act
        var isAccepted = GitVersion.ReadsGivenConfiguration(output);

        // Assert
        isAccepted.ShouldBeFalse();
    }
}
