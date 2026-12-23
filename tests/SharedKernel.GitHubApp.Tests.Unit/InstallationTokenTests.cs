using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class InstallationTokenTests
{
    private static readonly IReadOnlyDictionary<string, string> Permissions = TokenPermissions.Parse("contents=write,metadata=read");

    [Fact]
    public async Task The_request_names_the_installation_the_permissions_and_the_headers()
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        var token = await InstallationToken.Mint(client, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);

        // Assert
        token.ShouldBe(FakeGitHub.Secret);
        var request = github.Handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.PathAndQuery.ShouldBe("/app/installations/77/access_tokens");
        request.Message.Headers.Authorization!.Scheme.ShouldBe("Bearer");
        request.Message.Headers.Authorization.Parameter!.Split('.').Length.ShouldBe(3);
        request.Message.Headers.GetValues("X-GitHub-Api-Version").ShouldNotBeEmpty();
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("permissions").GetProperty("contents").GetString().ShouldBe("write");
        body.RootElement.GetProperty("permissions").GetProperty("metadata").GetString().ShouldBe("read");
        body.RootElement.TryGetProperty("repositories", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Repositories_narrow_the_token_to_named_repositories()
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        _ = await InstallationToken.Mint(client, identity, Permissions, TimeProvider.System, ["one"], TestContext.Current.CancellationToken);

        // Assert
        using var body = JsonDocument.Parse(github.Handler.Requests[0].Body!);
        body.RootElement.GetProperty("repositories")[0].GetString().ShouldBe("one");
    }

    [Fact]
    public async Task A_refusal_reports_the_status_code_only()
    {
        // Arrange
        var github = new FakeGitHub { TokenStatus = HttpStatusCode.Forbidden, TokenBody = $$"""{"message":"{{FakeGitHub.Secret}} is bad"}""" };
        using var client = github.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> exceptionAct = async () => await InstallationToken.Mint(client, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var exception = await exceptionAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("HTTP 403", StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"token":""}""")]
    [InlineData("""{"token":5}""")]
    [InlineData("{}")]
    public async Task A_malformed_answer_is_refused_without_repeating_it(string body)
    {
        // Arrange
        var github = new FakeGitHub { TokenBody = body };
        using var client = github.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> exceptionAct = async () => await InstallationToken.Mint(client, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var exception = await exceptionAct.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldNotContain(body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_above_one_mebibyte_is_refused_and_a_refusal_carries_its_status()
    {
        // Arrange
        var large = new FakeGitHub { TokenBody = "\"" + new string('a', 1024 * 1024) + "\"" };
        var refusing = new FakeGitHub { TokenStatus = HttpStatusCode.Unauthorized };
        using var largeClient = large.CreateClient();
        using var refusingClient = refusing.CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> largeAct = async () => await InstallationToken.Mint(largeClient, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var tooLarge = await largeAct.ShouldThrow<GitHubAppException>();
        Func<Task> refusedAct = async () => await InstallationToken.Mint(refusingClient, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var refused = await refusedAct.ShouldThrow<GitHubAppException>();

        // Assert
        tooLarge.Message.ShouldBe("GitHub token minting response exceeded the allowed size.");
        tooLarge.StatusCode.ShouldBeNull();
        refused.Message.ShouldBe("GitHub token minting failed with HTTP 401.");
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Transport_failures_and_timeouts_are_reported_without_their_details()
    {
        // Arrange
        using var identity = TestIdentities.Identity();
        using var failing = new HttpClient(new DelegateHttpMessageHandler(_ => throw new HttpRequestException("secret detail")));
        using var timing = new HttpClient(new DelegateHttpMessageHandler(_ => throw new TaskCanceledException("secret detail")));

        // Act
        Func<Task> failureAct = async () => await InstallationToken.Mint(failing, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var failure = await failureAct.ShouldThrow<GitHubAppException>();
        Func<Task> timeoutAct = async () => await InstallationToken.Mint(timing, identity, Permissions, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var timeout = await timeoutAct.ShouldThrow<GitHubAppException>();

        // Assert
        failure.Message.ShouldContain("failed", StringComparison.Ordinal);
        timeout.Message.ShouldContain("timed out", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("secret", StringComparison.Ordinal);
        timeout.Message.ShouldNotContain("secret", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_permissions_is_an_error()
    {
        // Arrange
        using var client = new FakeGitHub().CreateClient();
        using var identity = TestIdentities.Identity();

        // Act
        Func<Task> act = async () => await InstallationToken.Mint(client, identity, new Dictionary<string, string>(), TimeProvider.System, null, TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<ArgumentOutOfRangeException>();
    }

}
