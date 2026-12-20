using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the client reads each kind of server answer: the shapes it accepts, the one message for every malformed one, and the status mapping of a registration.</summary>
public sealed class VaultwardenApiTests
{
    private const string Malformed = "The server's answer was incomplete, oversized or not in the documented shape.";

    [Theory]
    [InlineData("""{"kdf":0,"kdfIterations":600000}""", false, 600000, 0, 0)]
    [InlineData("""{"kdf":1,"kdfIterations":3,"kdfMemory":64,"kdfParallelism":4}""", true, 3, 64, 4)]
    public async Task A_prelogin_answer_is_read_as_the_settings_it_announces(string answer, bool argon2id, int iterations, int memory, int parallelism)
    {
        // Arrange
        using var http = VaultwardenSites.Client(_ => VaultwardenSites.Json(answer));

        // Act
        var kdf = await new VaultwardenApi(http, new Uri("https://vault.example.test/ignored"), "d").Prelogin("a@example.test", TestContext.Current.CancellationToken);

        // Assert
        kdf.ShouldBe(new BitwardenKdf(argon2id, iterations, memory, parallelism));
        http.BaseAddress.ShouldBe(new Uri("https://vault.example.test/"));
    }

    [Theory]
    [InlineData("""{"kdf":2,"kdfIterations":1}""")]
    [InlineData("""{"kdf":0}""")]
    [InlineData("""{"kdfIterations":1}""")]
    [InlineData("""{"kdf":"0","kdfIterations":1}""")]
    [InlineData("""{"kdf":1,"kdfIterations":3,"kdfParallelism":4}""")]
    [InlineData("""{"kdf":1,"kdfIterations":3,"kdfMemory":64}""")]
    [InlineData("[]")]
    [InlineData("")]
    public async Task A_prelogin_answer_that_is_not_in_the_documented_shape_is_refused_with_one_message(string answer)
    {
        // Arrange
        using var http = VaultwardenSites.Client(_ => VaultwardenSites.Json(answer));
        Func<Task> call = async () => await new VaultwardenApi(http, new Uri("https://vault.example.test"), "d").Prelogin("a@example.test", TestContext.Current.CancellationToken);

        // Act
        var error = await call.ShouldThrow<InvalidDataException>();

        // Assert
        error.Message.ShouldBe(Malformed);
    }

    [Fact]
    public async Task A_failed_status_is_reported_with_its_number_and_an_empty_success_is_nothing()
    {
        // Arrange
        using var failing = VaultwardenSites.Client(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));
        Func<Task> call = async () => await new VaultwardenApi(failing, new Uri("https://vault.example.test"), "d").Send(HttpMethod.Get, "api/x", null, TestContext.Current.CancellationToken);

        // Act
        var failure = await call.ShouldThrow<HttpRequestException>();

        // Assert
        failure.Message.ShouldBe("The server answered 502.");
        failure.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        using var empty = VaultwardenSites.Client(_ => VaultwardenSites.Json(string.Empty));
        var nothing = await new VaultwardenApi(empty, new Uri("https://vault.example.test"), "d").Send(HttpMethod.Get, "api/x", null, TestContext.Current.CancellationToken);
        nothing.ShouldBeNull();
    }

    [Fact]
    public async Task An_answer_larger_than_sixteen_mebibytes_is_refused()
    {
        // Arrange
        using var http = VaultwardenSites.Client(_ => VaultwardenSites.Json("\"" + new string('a', 16_777_216) + "\""));
        Func<Task> call = async () => await new VaultwardenApi(http, new Uri("https://vault.example.test"), "d").Send(HttpMethod.Get, "api/x", null, TestContext.Current.CancellationToken);

        // Act
        var error = await call.ShouldThrow<InvalidDataException>();

        // Assert
        error.Message.ShouldBe(Malformed);
    }

    [Fact]
    public async Task A_sign_in_is_refused_with_null_and_a_token_is_sent_with_every_later_request()
    {
        // Arrange
        var authorizations = new List<string?>();
        using var http = VaultwardenSites.Client(request =>
        {
            authorizations.Add(request.Headers.Authorization?.ToString());
            return request.RequestUri!.AbsolutePath.EndsWith("token", StringComparison.Ordinal) ? VaultwardenSites.Json("""{"access_token":"tok-1","Key":"k"}""") : VaultwardenSites.Json("{}");
        });
        var api = new VaultwardenApi(http, new Uri("https://vault.example.test"), "d");

        // Act
        var answer = await api.SignIn("a@example.test", "hash", TestContext.Current.CancellationToken);

        // Assert
        answer!["Key"]!.GetValue<string>().ShouldBe("k");
        await api.Send(HttpMethod.Get, "api/x", null, TestContext.Current.CancellationToken);
        authorizations.ShouldBe([null, "Bearer tok-1"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "", null)]
    [InlineData(HttpStatusCode.InternalServerError, "", "The server answered 500.")]
    [InlineData(HttpStatusCode.Unauthorized, "", "The server answered 401.")]
    [InlineData(HttpStatusCode.OK, """{"Key":"k"}""", Malformed)]
    [InlineData(HttpStatusCode.OK, """{"access_token":"","Key":"k"}""", Malformed)]
    [InlineData(HttpStatusCode.OK, """{"access_token":5}""", Malformed)]
    [InlineData(HttpStatusCode.OK, "[]", Malformed)]
    [InlineData(HttpStatusCode.OK, "", Malformed)]
    public async Task A_sign_in_answer_is_a_refusal_a_failure_or_malformed(HttpStatusCode status, string body, string? message)
    {
        // Arrange
        using var http = VaultwardenSites.Client(_ => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        // Act
        Func<Task<JsonObject?>> call = async () => await new VaultwardenApi(http, new Uri("https://vault.example.test"), "d").SignIn("a@example.test", "hash", TestContext.Current.CancellationToken);

        // Assert
        if (message is null)
        {
            var refused = await call();
            refused.ShouldBeNull();
            return;
        }

        var error = await call.ShouldThrowAssignableTo<Exception>();
        error.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, "", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, "", HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden, "", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.OK, "", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.OK, "\"\"", HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.OK, "tok", HttpStatusCode.Accepted)]
    [InlineData(HttpStatusCode.OK, "\"tok\"\n", HttpStatusCode.Accepted)]
    public async Task The_verification_step_of_a_registration_maps_to_one_status(HttpStatusCode verification, string token, HttpStatusCode expected)
    {
        // Arrange
        var finish = new List<string>();
        using var http = VaultwardenSites.Client(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("finish", StringComparison.Ordinal))
            {
                finish.Add(await request.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }

            return new HttpResponseMessage(verification) { Content = new StringContent(token, Encoding.UTF8, "text/plain") };
        });
        var payload = new JsonObject { ["email"] = "a@example.test", ["name"] = "A" };

        // Act
        var status = await new VaultwardenApi(http, new Uri("https://vault.example.test"), "d").Register(payload, TestContext.Current.CancellationToken);

        // Assert
        status.ShouldBe(expected);
        finish.Count.ShouldBe(expected == HttpStatusCode.Accepted ? 1 : 0);
        if (finish.Count == 1)
        {
            JsonNode.Parse(finish[0])!["emailVerificationToken"]!.GetValue<string>().ShouldBe("tok");
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.NoContent, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public async Task A_registration_that_the_server_accepts_or_declines_is_a_boolean(HttpStatusCode status, bool accepted)
    {
        // Arrange
        using var http = VaultwardenSites.Client(request => request.RequestUri!.AbsolutePath.EndsWith("finish", StringComparison.Ordinal)
            ? new HttpResponseMessage(status) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("tok") });
        var api = new VaultwardenApi(http, new Uri("https://vault.example.test"), "d");

        // Act
        var result = await VaultwardenRegistration.Register(api, new JsonObject { ["email"] = "a@example.test", ["name"] = "A" }, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(accepted);
    }

    [Fact]
    public async Task Any_other_registration_status_is_an_error_that_names_the_number()
    {
        // Arrange
        using var http = VaultwardenSites.Client(request => request.RequestUri!.AbsolutePath.EndsWith("finish", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("tok") });
        var api = new VaultwardenApi(http, new Uri("https://vault.example.test"), "d");
        Func<Task> call = async () => await VaultwardenRegistration.Register(api, new JsonObject { ["email"] = "a@example.test", ["name"] = "A" }, TestContext.Current.CancellationToken);

        // Act
        var failure = await call.ShouldThrow<HttpRequestException>();

        // Assert
        failure.Message.ShouldBe("The server answered 500.");
        failure.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Theory]
    [InlineData(8192, HttpStatusCode.Accepted)]
    [InlineData(8193, HttpStatusCode.Forbidden)]
    public async Task A_verification_token_larger_than_eight_kibibytes_is_not_sent_back(int length, HttpStatusCode expected)
    {
        // Arrange
        var sent = new List<string>();
        using var http = VaultwardenSites.Client(async (request, ct) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("finish", StringComparison.Ordinal))
            {
                sent.Add(await request.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('t', length), Encoding.UTF8, "text/plain") };
        });

        // Act
        var status = await new VaultwardenApi(http, new Uri("https://vault.example.test"), "d").Register(new JsonObject { ["email"] = "a@example.test", ["name"] = "A" }, TestContext.Current.CancellationToken);

        // Assert
        status.ShouldBe(expected);
        sent.Count.ShouldBe(expected == HttpStatusCode.Accepted ? 1 : 0);
    }
}
