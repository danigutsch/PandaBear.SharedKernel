namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which arguments of the GitHub CLI the bridge routes and refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubCliBridge")]
public sealed class GitHubCliArgumentsTests
{
    [Theory]
    [InlineData("auth status", true)]
    [InlineData("auth login --hostname github.com", true)]
    [InlineData("auth login -h github.com", true)]
    [InlineData("auth login -hgithub.com", true)]
    [InlineData("auth status --show-token --hostname github.com", true)]
    [InlineData("auth status -t -h github.com", true)]
    [InlineData("auth status --active", true)]
    [InlineData("auth git-credential get", true)]
    [InlineData("pr list", false)]
    [InlineData("", false)]
    [InlineData("--version", false)]
    [InlineData("pr list -R example/project", false)]
    [InlineData("pr list --repo=github.com/example/project", false)]
    [InlineData("api https://api.github.com/user", false)]
    [InlineData("repo clone git@github.com:example/project", false)]
    [InlineData("repo clone ssh://git@github.com/example/project", false)]
    [InlineData("repo view github.com/example/project", false)]
    [InlineData("api repos/example/project/contents/file.txt", false)]
    [InlineData("pr create --body-file ./other.example.invalid/a/b", false)]
    public void Arguments_for_the_declared_host_are_routed(string commandLine, bool isAuthentication)
    {
        // Arrange
        GitHubCliArguments arguments = new("github.com");

        // Act
        var result = arguments.IsAuthentication(BridgedCommandLine.Words(commandLine));

        // Assert
        result.ShouldBe(isAuthentication);
    }

    [Theory]
    [InlineData("auth login --hostname other.example.invalid")]
    [InlineData("auth login --hostname=other.example.invalid")]
    [InlineData("auth login -h other.example.invalid")]
    [InlineData("auth login -h=other.example.invalid")]
    [InlineData("api --hostname other.example.invalid user")]
    [InlineData("pr list -R other.example.invalid/example/project")]
    [InlineData("pr list -Rother.example.invalid/example/project")]
    [InlineData("pr list --repo=https://other.example.invalid/example/project")]
    [InlineData("repo view other.example.invalid/example/project")]
    [InlineData("repo view internal/example/project")]
    [InlineData("api https://api.github.com.example.invalid/user")]
    [InlineData("repo clone git@other.example.invalid:example/project")]
    [InlineData("repo clone tenant.ghe.com/project")]
    [InlineData("repo clone github.localhost/project")]
    public void Arguments_for_another_host_are_refused(string commandLine)
    {
        // Arrange
        GitHubCliArguments arguments = new("github.com");
        Action read = () => arguments.IsAuthentication(BridgedCommandLine.Words(commandLine));

        // Act
        var exception = read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The bridge serves only github.com.");
    }

    [Theory]
    [InlineData("auth login --insecure-storage", "The bridge refuses --insecure-storage")]
    [InlineData("auth login --insecure-storage=true", "The bridge refuses --insecure-storage")]
    [InlineData("auth setup-git", "The bridge refuses gh alias and gh auth setup-git")]
    [InlineData("auth status --show-token", "The bridge refuses gh auth status --show-token without --hostname")]
    [InlineData("auth status --show-token=true", "The bridge refuses gh auth status --show-token without --hostname")]
    [InlineData("auth status -t", "The bridge refuses gh auth status --show-token without --hostname")]
    [InlineData("auth status -at", "The bridge refuses gh auth status --show-token without --hostname")]
    [InlineData("alias set x y", "The bridge refuses gh alias and gh auth setup-git")]
    [InlineData("pr list --repo", "--repo needs a value.")]
    [InlineData("auth login -h", "-h needs a value.")]
    [InlineData("pr list -R ./project", "The arguments name no GitHub repository")]
    [InlineData("pr list --repo=", "The arguments name no GitHub repository")]
    public void Arguments_that_leave_the_keyring_or_have_no_checked_target_are_refused(string commandLine, string message)
    {
        // Arrange
        GitHubCliArguments arguments = new("github.com");
        Action read = () => arguments.IsAuthentication(BridgedCommandLine.Words(commandLine));

        // Act
        var exception = read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_declared_host_is_the_only_one_that_is_served()
    {
        // Arrange
        GitHubCliArguments arguments = new("git.example.invalid");
        Action read = () => arguments.IsAuthentication(["api", "https://api.github.com/user"]);

        // Act
        var result = arguments.IsAuthentication(["repo", "view", "git.example.invalid/example/project"]);
        var exception = read.ShouldThrow<InvalidOperationException>();

        // Assert
        result.ShouldBeFalse();
        exception.Message.ShouldBe("The bridge serves only git.example.invalid.");
    }
}
