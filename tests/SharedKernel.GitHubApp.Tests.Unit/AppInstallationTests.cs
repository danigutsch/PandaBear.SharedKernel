using System.Buffers.Text;
using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests how the installation of an App is found.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class AppInstallationTests
{
    private const string Two = """[{"id":22,"app_id":11,"account":{"login":"example-account"}},{"id":33,"app_id":11}]""";

    [Theory]
    [InlineData("11")]
    [InlineData("Iv1.0123abcd")]
    public async Task The_only_installation_is_found_with_the_app_ID_or_the_client_ID(string issuer)
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();

        // Act
        var found = await AppInstallation.Find(client, issuer, TestKeys.PrivatePem, null, TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        found.ShouldBe(new AppCredentials(11, 22));
        var request = github.Handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.PathAndQuery.ShouldBe("/app/installations?per_page=100");
        using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(request.Message.Headers.Authorization!.Parameter!.Split('.')[1]));
        claims.RootElement.GetProperty("iss").GetString().ShouldBe(issuer);
    }

    [Fact]
    public async Task A_named_installation_is_chosen_from_several()
    {
        // Arrange
        using var client = new FakeGitHub { InstallationsAnswer = Two }.CreateClient();

        // Act
        var found = await AppInstallation.Find(client, "11", TestKeys.PrivatePem, 33, TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        found.ShouldBe(new AppCredentials(11, 33));
    }

    [Theory]
    [InlineData("[]", null, "The App is not installed on any account. Install it first.")]
    [InlineData("[]", 22L, "The App is not installed on any account. Install it first.")]
    [InlineData(Two, null, "The App has several installations: 22, 33. Name one of them.")]
    [InlineData(Two, 44L, "The App has no installation 44. It has 22, 33.")]
    public async Task An_installation_that_cannot_be_chosen_is_refused(string answer, long? installationId, string expected)
    {
        // Arrange
        using var client = new FakeGitHub { InstallationsAnswer = answer }.CreateClient();
        Func<Task> find = async () => await AppInstallation.Find(client, "11", TestKeys.PrivatePem, installationId, TimeProvider.System, TestContext.Current.CancellationToken);

        // Act
        var exception = await find.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe(expected);
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("""[{"id":22}]""")]
    [InlineData("""[{"id":"22","app_id":11}]""")]
    [InlineData("""[{"id":0,"app_id":11}]""")]
    [InlineData("""[{"id":0.5,"app_id":11}]""")]
    public async Task A_malformed_answer_is_refused(string answer)
    {
        // Arrange
        using var client = new FakeGitHub { InstallationsAnswer = answer }.CreateClient();
        Func<Task> find = async () => await AppInstallation.Find(client, "11", TestKeys.PrivatePem, null, TimeProvider.System, TestContext.Current.CancellationToken);

        // Act
        var exception = await find.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe("GitHub returned a malformed list of installations.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\"b")]
    [InlineData("a b")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
    public async Task A_malformed_identifier_is_refused_before_any_request(string issuer)
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();
        Func<Task> find = async () => await AppInstallation.Find(client, issuer, TestKeys.PrivatePem, null, TimeProvider.System, TestContext.Current.CancellationToken);

        // Act
        var exception = await find.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        github.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refusal_carries_its_status_and_not_the_answer()
    {
        // Arrange
        using var client = new FakeGitHub { Refusal = HttpStatusCode.Unauthorized }.CreateClient();
        Func<Task> find = async () => await AppInstallation.Find(client, "11", TestKeys.PrivatePem, null, TimeProvider.System, TestContext.Current.CancellationToken);

        // Act
        var exception = await find.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe("GitHub installation lookup failed with HTTP 401.");
        exception.Failure.ShouldBe(GitHubAppFailure.Refused);
    }
}
