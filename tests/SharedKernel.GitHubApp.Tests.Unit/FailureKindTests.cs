using System.Net;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests that every failure names its kind, so a caller can tell one that repeats from one that may pass.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class FailureKindTests
{
    private static readonly IReadOnlyDictionary<string, string> Permissions = TokenPermissions.Parse("contents=read");

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, GitHubAppFailure.Refused)]
    [InlineData(HttpStatusCode.Forbidden, GitHubAppFailure.Refused)]
    [InlineData(HttpStatusCode.NotFound, GitHubAppFailure.Refused)]
    [InlineData(HttpStatusCode.UnprocessableEntity, GitHubAppFailure.Refused)]
    [InlineData(HttpStatusCode.RequestTimeout, GitHubAppFailure.Unreachable)]
    [InlineData(HttpStatusCode.TooManyRequests, GitHubAppFailure.Unreachable)]
    [InlineData(HttpStatusCode.InternalServerError, GitHubAppFailure.Unreachable)]
    [InlineData(HttpStatusCode.GatewayTimeout, GitHubAppFailure.Unreachable)]
    public async Task A_status_that_the_same_request_meets_again_is_a_refusal_and_any_other_is_unreachable(HttpStatusCode status, GitHubAppFailure expected)
    {
        // Arrange
        var github = new FakeGitHub { TokenStatus = status };
        using var client = github.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> mint = async () => await InstallationToken.Mint(client, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var exception = await mint.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(expected);
        exception.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task A_transport_failure_is_unreachable_and_an_answer_without_a_token_is_neither()
    {
        // Arrange
        var unreachable = new FakeGitHub { Unreachable = true };
        var empty = new FakeGitHub { TokenBody = "{}" };
        using var unreachableClient = unreachable.CreateClient();
        using var emptyClient = empty.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> first = async () => await InstallationToken.Mint(unreachableClient, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var transport = await first.ShouldThrow<GitHubAppException>();
        Func<Task> second = async () => await InstallationToken.Mint(emptyClient, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var noToken = await second.ShouldThrow<GitHubAppException>();

        // Assert
        transport.Failure.ShouldBe(GitHubAppFailure.Unreachable);
        transport.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        noToken.Failure.ShouldBe(GitHubAppFailure.Other);
    }

    [Fact]
    public void Missing_and_malformed_credentials_are_credential_failures()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        Action load = () => files.Load().Dispose();
        var missingSettings = load.ShouldThrow<GitHubAppException>();
        File.WriteAllText(files.SettingsPath, "{}");
        var malformedSettings = load.ShouldThrow<GitHubAppException>();
        File.WriteAllText(files.SettingsPath, """{"appId":1,"installationId":2}""");
        var missingKey = load.ShouldThrow<GitHubAppException>();
        File.WriteAllText(files.KeyPath, "garbage");
        Action read = () => TokenFile.Read(Path.Combine(root.Path, "token"));

        // Act
        var malformedKey = load.ShouldThrow<GitHubAppException>();
        var missingToken = read.ShouldThrow<GitHubAppException>();

        // Assert
        new[] { missingSettings, malformedSettings, missingKey, malformedKey, missingToken }
            .ShouldAllSatisfy(static exception => exception.Failure.ShouldBe(GitHubAppFailure.Credentials, exception.Message));
    }

    [Fact]
    public void Values_outside_the_rules_are_invalid_input()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        Action permissions = () => TokenPermissions.Parse("contents");
        Action branch = () => BranchTarget.Create("o/r", "a..b");
        Action ids = () => new CredentialFiles(root.Path).Plan(new AppCredentials(0, 1), TestKeys.PrivatePem, overwrite: false);

        // Act
        var failures = new[] { permissions.ShouldThrow<GitHubAppException>(), branch.ShouldThrow<GitHubAppException>(), ids.ShouldThrow<GitHubAppException>() };

        // Assert
        failures.ShouldAllSatisfy(static exception => exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput, exception.Message));
    }

    [Fact]
    public void A_failed_publication_takes_over_the_kind_of_its_cause()
    {
        // Arrange
        var cause = new GitHubAppException("refused") { StatusCode = HttpStatusCode.Forbidden, Failure = GitHubAppFailure.Refused };

        // Act
        var failed = new PublishFailedException("stopped", [], cause);

        // Assert
        failed.Failure.ShouldBe(GitHubAppFailure.Refused);
        failed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
