using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the token discovery of a registry read: which pings need no token, which realms are called, and which token answers are accepted.</summary>
public sealed class RegistryTokenTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(299)]
    public async Task A_registry_that_answers_the_ping_with_success_needs_no_token_and_no_realm_is_called(int status)
    {
        // Arrange
        var registry = new FakeRegistry { PingStatus = status };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBeNull();
        answer.ShouldBeNull();
        registry.Requests.ShouldBe(["GET https://registry.example.test/v2/"]);
    }

    [Theory]
    [InlineData(199, "Unusable")]
    [InlineData(300, "Unusable")]
    [InlineData(403, "Denied")]
    [InlineData(404, "Gone")]
    [InlineData(500, "Unusable")]
    public async Task A_ping_that_is_neither_success_nor_a_challenge_ends_the_read_with_the_refusal(int status, string outcome)
    {
        // Arrange
        var registry = new FakeRegistry { PingStatus = status };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBeNull();
        answer.ShouldBe(RegistryAnswer.Refused(status));
        answer!.Outcome.ToString().ShouldBe(outcome);
        registry.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_challenge_header_on_a_successful_ping_is_ignored()
    {
        // Arrange
        var registry = new FakeRegistry { PingStatus = 200, RequireToken = true, ChallengeHeader = "Bearer realm=\"https://auth.example.test/token\",service=\"s\"" };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBeNull();
        answer.ShouldBeNull();
        registry.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_registry_that_does_not_answer_the_ping_is_unreachable_and_asked_once()
    {
        // Arrange
        var registry = new FakeRegistry { Silent = true };
        using var token = new RegistryTokenHarness(registry, TimeSpan.FromMilliseconds(100));

        // Act
        var (value, answer) = await token.Read("team/web");

        // Assert
        value.ShouldBeNull();
        answer.ShouldBe(RegistryAnswer.Unreachable());
        registry.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_realm_that_does_not_answer_is_unreachable()
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, SilentContaining = "auth.example.test" };
        using var token = new RegistryTokenHarness(registry, TimeSpan.FromMilliseconds(100));

        // Act
        var (value, answer) = await token.Read("team/web");

        // Assert
        value.ShouldBeNull();
        answer.ShouldBe(RegistryAnswer.Unreachable());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData((HttpStatusCode)199)]
    [InlineData((HttpStatusCode)300)]
    public async Task A_realm_answer_that_is_not_success_is_refused_and_not_cached(HttpStatusCode status)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, TokenStatus = status };
        using var token = new RegistryTokenHarness(registry, TimeSpan.FromSeconds(5));

        var first = await token.Read("team/web");

        // Act
        var second = await token.Read("team/web");

        // Assert
        first.Value.ShouldBeNull();
        first.Answer.ShouldBe(RegistryAnswer.Refused((int)status));
        second.Answer.ShouldBe(RegistryAnswer.Refused((int)status));
        registry.Requests.Count(static r => r.Contains("/token", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(299)]
    public async Task A_realm_answer_with_a_success_status_is_read(int status)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, TokenStatus = (HttpStatusCode)status };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBe(FakeRegistry.Token);
        answer.ShouldBeNull();
    }

    [Theory]
    [InlineData("{\"token\":\"one\"}", "one")]
    [InlineData("{\"access_token\":\"two\"}", "two")]
    [InlineData("{\"token\":\"one\",\"access_token\":\"two\"}", "one")]
    [InlineData("{\"token\":\"\",\"access_token\":\"two\"}", "two")]
    [InlineData("{\"token\":7,\"access_token\":\"two\"}", "two")]
    [InlineData("{\"token\":null,\"access_token\":\"two\"}", "two")]
    [InlineData("{\"token\":\"\",\"access_token\":\"\"}", null)]
    [InlineData("{\"other\":\"x\"}", null)]
    [InlineData("[\"one\"]", null)]
    [InlineData("\"one\"", null)]
    [InlineData("not json", null)]
    [InlineData("", null)]
    public async Task The_token_is_the_first_non_empty_string_of_token_or_access_token(string body, string? expected)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, TokenBody = body };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBe(expected);
        answer.ShouldBeNull();
    }

    [Fact]
    public async Task A_token_is_asked_once_per_repository_and_the_challenge_once_per_registry()
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true };
        using var token = new RegistryTokenHarness(registry, TimeSpan.FromSeconds(5));

        await token.Read("team/web");
        await token.Read("team/web");

        // Act
        await token.Read("team/api");

        // Assert
        registry.Requests.ShouldBe(
        [
            "GET https://registry.example.test/v2/",
            "GET https://auth.example.test/token?scope=repository%3Ateam%2Fweb%3Apull&service=registry.example.test",
            "GET https://auth.example.test/token?scope=repository%3Ateam%2Fapi%3Apull&service=registry.example.test"
        ]);
    }

    [Fact]
    public async Task A_registry_that_needs_no_token_is_pinged_once()
    {
        // Arrange
        var registry = new FakeRegistry();
        using var token = new RegistryTokenHarness(registry, TimeSpan.FromSeconds(5));

        await token.Read("team/web");

        // Act
        await token.Read("team/api");

        // Assert
        registry.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("https://auth.example.test/token?account=anonymous", "GET https://auth.example.test/token?account=anonymous&scope=repository%3Ateam%2Fweb%3Apull&service=registry.example.test")]
    [InlineData("https://auth.example.test/token", "GET https://auth.example.test/token?scope=repository%3Ateam%2Fweb%3Apull&service=registry.example.test")]
    public async Task The_scope_and_service_are_appended_to_the_realm_query(string realm, string expected)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, Realm = realm };

        using var token = new RegistryTokenHarness(registry);

        // Act
        await token.Read();

        // Assert
        registry.Requests[1].ShouldBe(expected);
    }

    [Theory]
    [InlineData("Bearer realm=\"https://auth.example.test/token\",service=\"s\"", true)]
    [InlineData("bearer realm=\"https://auth.example.test/token\",service=\"s\"", true)]
    [InlineData("BEARER REALM=\"https://auth.example.test/token\",SERVICE=\"s\"", true)]
    [InlineData("Basic realm=\"https://auth.example.test/token\"", false)]
    [InlineData("", false)]
    [InlineData("Bearer service=\"s\"", false)]
    [InlineData("Bearer realm=\"not a url\",service=\"s\"", false)]
    [InlineData("Bearer realm=\"\",service=\"s\"", false)]
    public async Task Only_a_bearer_challenge_with_an_absolute_realm_is_followed(string challenge, bool followed)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, ChallengeHeader = challenge };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        answer.ShouldBeNull();
        value.ShouldBe(followed ? FakeRegistry.Token : null);
        registry.Requests.Count.ShouldBe(followed ? 2 : 1);
    }

    [Fact]
    public async Task A_challenge_without_a_service_asks_with_an_empty_service()
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, ChallengeHeader = "Bearer realm=\"https://auth.example.test/token\"" };

        using var token = new RegistryTokenHarness(registry);

        // Act
        await token.Read();

        // Assert
        registry.Requests[1].ShouldBe("GET https://auth.example.test/token?scope=repository%3Ateam%2Fweb%3Apull&service=");
    }

    [Theory]
    [InlineData("https://user:pw@auth.example.test/token")]
    [InlineData("https://auth.example.test/token#fragment")]
    [InlineData("http://auth.example.test/token")]
    [InlineData("http://10.0.0.5/token")]
    [InlineData("ftp://auth.example.test/token")]
    [InlineData("wss://auth.example.test/token")]
    public async Task A_realm_with_a_credential_a_fragment_or_a_scheme_that_is_not_safe_is_refused_without_a_request(string realm)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, ChallengeHeader = $"Bearer realm=\"{realm}\",service=\"s\"" };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBeNull();
        answer.ShouldBe(RegistryAnswer.Unusable("the token realm is not an https address"));
        registry.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("http://127.0.0.1/token")]
    [InlineData("http://localhost/token")]
    public async Task A_realm_on_a_loopback_address_may_use_HTTP(string realm)
    {
        // Arrange
        var registry = new FakeRegistry { RequireToken = true, Realm = realm };

        using var token = new RegistryTokenHarness(registry);

        // Act
        var (value, answer) = await token.Read();

        // Assert
        value.ShouldBe(FakeRegistry.Token);
        answer.ShouldBeNull();
    }
}
