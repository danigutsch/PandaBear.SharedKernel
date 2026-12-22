using static SharedKernel.Inventory.Tool.Tests.Component.ImagesDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the registry is read: the token flow is discovered, every request is a bounded read with the index types first, and nothing is sent to an address that the name could redirect.</summary>
public sealed class RegistryClientTests
{
    private const string Web = "registry.example.test/team/web";
    private const string File = "compose.yaml";

    [Fact]
    public async Task A_registry_that_challenges_is_asked_for_a_pull_token_of_the_declared_realm_and_the_token_is_sent_to_the_manifest_only()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Registry.Requests.Count.ShouldBe(3);
        f.Registry.Requests[0].ShouldBe("GET https://registry.example.test/v2/");
        f.Registry.Requests[1].ShouldBe("GET https://auth.example.test/token?scope=repository%3Ateam%2Fweb%3Apull&service=registry.example.test");
        f.Registry.Requests[2].ShouldStartWith("HEAD https://registry.example.test/v2/team/web/manifests/1.2.3 auth accept=", StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_challenge_and_one_token_serve_every_reference_of_a_repository_and_each_tag_is_asked_once()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Registry.Serve(Web, "1.2.4", Digest('b'));
        f.Write(File, Compose($"a={Pinned("web", "1.2.3", 'a')}", $"b={Pinned("web", "1.2.4", 'b')}", $"c={Pinned("web", "1.2.3", 'a')}"));

        // Act, Assert
        var pins = await f.Run("pins verify", Pins(ComposeSource(File)));
        pins.ShouldNotLeakSecrets();
        pins.ExitCode.ShouldBe(0);
        f.Registry.Requests.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("etag")]
    [InlineData("weak")]
    public async Task A_registry_that_answers_with_the_digest_in_the_ETag_is_read_the_same(string mode)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.DigestHeader = mode;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act, Assert
        var pins = await f.Run("pins verify", Pins(ComposeSource(File)));
        pins.ShouldNotLeakSecrets();
        pins.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("http://auth.example.test/token")]
    [InlineData("ftp://auth.example.test/token")]
    public async Task A_token_realm_that_is_not_https_is_refused_and_no_token_request_is_made(string realm)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.Realm = realm;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL UNUSABLE", "the token realm is not an https address");
        f.Registry.Requests.ShouldHaveSingleItem().ShouldBe("GET https://registry.example.test/v2/");
    }

    [Fact]
    public async Task A_token_answer_larger_than_the_bound_is_not_used_and_the_manifest_is_then_refused()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.OversizedToken = true;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL DENIED", "answered 401");
    }

    [Theory]
    [InlineData("registry.example.test/Team/web", "1.2.3")]
    [InlineData("registry.example.test/team//web", "1.2.3")]
    [InlineData("registry.example.test/team/web", "-bad")]
    [InlineData("user@registry.example.test/team/web", "1.2.3")]
    [InlineData("registry.example.test?x=1/team/web", "1.2.3")]
    public async Task A_name_that_the_distribution_grammar_does_not_allow_is_never_sent_to_a_registry(string repository, string tag)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web=\"{repository}:{tag}@{Digest('a')}\""));

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        f.Registry.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("docker.io/library/postgres", "18.6", "library/postgres")]
    [InlineData("python", "3.12.1", "library/python")]
    [InlineData("valkey/valkey", "9.0.1", "valkey/valkey")]
    public async Task Docker_hub_names_are_read_from_the_host_that_serves_the_API_under_the_library_namespace(string repository, string tag, string path)
    {
        // Arrange
        var url = $"https://registry-1.docker.io/v2/{path}/manifests/{tag}";
        using var f = new ImagesFixture();
        f.Registry.Serve("registry-1.docker.io/" + path, tag, Digest('a'));
        f.Write(File, Compose($"web={repository}:{tag}@{Digest('a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Registry.Requests.ShouldContain($"HEAD {url} accept=" + RegistryClient.Accept.Replace(",", ", ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_loopback_registry_is_read_over_plain_HTTP_and_no_other_host_is()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve("127.0.0.1:5001/team/web", "1.2.3", Digest('a'));
        f.Write(File, Compose($"web=127.0.0.1:5001/team/web:1.2.3@{Digest('a')}"));

        // Act, Assert
        var pins = await f.Run("pins verify", Pins(ComposeSource(File)));
        pins.ShouldNotLeakSecrets();
        pins.ExitCode.ShouldBe(0);
        f.Registry.Requests.ShouldContain(request => request.StartsWith("HEAD http://127.0.0.1:5001/v2/team/web/manifests/1.2.3", StringComparison.Ordinal));
        f.Registry.Requests.ShouldNotContain(request => request.Contains("://registry.example.test", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_registry_that_is_silent_at_any_step_is_unreachable_and_one_that_refuses_the_ping_or_the_token_is_named()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Timeout = "0.2";
        f.Registry.RequireToken = true;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        f.Registry.SilentContaining = "auth.example.test";

        // Act, Assert
        var unreachable = await f.Run("pins verify", Pins(ComposeSource(File)));
        unreachable.ShouldNotLeakSecrets();
        unreachable.Output.ShouldContain("FAIL UNREACHABLE", StringComparison.Ordinal);
        f.Registry.SilentContaining = "/manifests/";
        var stillUnreachable = await f.Run("pins verify", Pins(ComposeSource(File)));
        stillUnreachable.ShouldNotLeakSecrets();
        stillUnreachable.Output.ShouldContain("FAIL UNREACHABLE", StringComparison.Ordinal);
        f.Registry.SilentContaining = null;
        f.Registry.TokenStatus = System.Net.HttpStatusCode.InternalServerError;
        var unusable = await f.Run("pins verify", Pins(ComposeSource(File)));
        unusable.ShouldNotLeakSecrets();
        unusable.Output.ShouldContain("FAIL UNUSABLE", StringComparison.Ordinal);
        f.Registry.PingStatus = 500;
        var ping = await f.Run("pins verify", Pins(ComposeSource(File)));
        ping.ShouldNotLeakSecrets();
        ping.ShouldFailVerificationReporting("registry answered 500");
    }

    [Theory]
    [InlineData("{\"access_token\":\"anonymous-secret-token\"}", 0)]
    [InlineData("{\"token\":\"anonymous-secret-token\"}", 0)]
    [InlineData("not json", 1)]
    [InlineData("[]", 1)]
    [InlineData("{\"token\":7}", 1)]
    public async Task A_token_is_read_from_either_field_and_an_answer_without_one_leaves_the_manifest_unauthorized(string body, int exit)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.TokenBody = body;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act, Assert
        var pins = await f.Run("pins verify", Pins(ComposeSource(File)));
        pins.ShouldNotLeakSecrets();
        pins.ExitCode.ShouldBe(exit);
    }

    [Theory]
    [InlineData("Basic realm=\"registry\"")]
    [InlineData("Bearer service=\"registry.example.test\"")]
    public async Task A_challenge_that_names_no_bearer_realm_is_read_without_a_token_and_the_refusal_is_named(string challenge)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.ChallengeHeader = challenge;
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL DENIED", "registry answered 401");
        f.Registry.Requests.ShouldNotContain(request => request.Contains("auth.example.test", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_realm_on_a_loopback_address_may_use_HTTP_and_one_that_already_has_a_query_keeps_it()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.Realm = "http://127.0.0.1:9/token?account=anonymous";
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act, Assert
        var pins = await f.Run("pins verify", Pins(ComposeSource(File)));
        pins.ShouldNotLeakSecrets();
        pins.ExitCode.ShouldBe(0);
        f.Registry.Requests[1].ShouldBe("GET http://127.0.0.1:9/token?account=anonymous&scope=repository%3Ateam%2Fweb%3Apull&service=registry.example.test");
    }

    [Theory]
    [InlineData(401, "DENIED")]
    [InlineData(403, "DENIED")]
    [InlineData(404, "GONE")]
    [InlineData(410, "GONE")]
    [InlineData(429, "UNUSABLE")]
    [InlineData(503, "UNUSABLE")]
    public async Task A_refused_manifest_read_is_worded_by_what_the_status_says(int status, string verdict)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Registry.ManifestStatus = status;
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL {verdict} ", $"registry answered {status}");
        if (verdict == "DENIED")
        {
            result.Output.ShouldNotContain("GONE", StringComparison.Ordinal);
        }
    }
}
