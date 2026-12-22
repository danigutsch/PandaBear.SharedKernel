using System.CommandLine;
using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins what the Immich login treats as a session, a refusal and a failure, on both sides of every status boundary.</summary>
public sealed class ImmichLoginTests
{
    private static readonly ImmichAdminDeclaration Admin = new("admin@example.test", "Admin", "ref", []);

    [Theory]
    [InlineData(200)]
    [InlineData(201)]
    [InlineData(299)]
    public async Task A_success_status_with_a_token_opens_the_session_and_keeps_the_token(int status)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => ((HttpStatusCode)status, """{"accessToken":"fixture-token"}"""));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        // Act
        var opened = await ImmichLogin.Open(api, Admin, "fixture-password", TestContext.Current.CancellationToken);

        // Assert
        opened.ShouldBeTrue();
        api.Bearer.ShouldBe("fixture-token");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("POST");
        request.Path.ShouldBe("/api/auth/login");
        request.Body.ShouldBe("""{"email":"admin@example.test","password":"fixture-password"}""");
        request.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task An_unauthorized_login_is_a_refusal_and_keeps_no_token()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.Unauthorized, """{"message":"no"}"""));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        // Act
        var opened = await ImmichLogin.Open(api, Admin, "fixture-password", TestContext.Current.CancellationToken);

        // Assert
        opened.ShouldBeFalse();
        api.Bearer.ShouldBeNull();
    }

    [Theory]
    [InlineData(199)]
    [InlineData(300)]
    [InlineData(400)]
    [InlineData(500)]
    public async Task Any_other_status_is_a_failure_that_carries_the_status(int status)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => ((HttpStatusCode)status, """{"accessToken":"fixture-token"}"""));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        Func<Task> open = async () => await ImmichLogin.Open(api, Admin, "fixture-password", TestContext.Current.CancellationToken);

        // Act
        var failure = await open.ShouldThrow<HttpRequestException>();

        // Assert
        failure.Message.ShouldBe("Immich refused the login.");
        failure.StatusCode.ShouldBe((HttpStatusCode)status);
        api.Bearer.ShouldBeNull();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"accessToken":""}""")]
    [InlineData("""{"accessToken":3}""")]
    [InlineData("[]")]
    public async Task A_success_without_a_usable_token_is_a_malformed_answer(string body)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.Created, body));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        // Act
        Func<Task> open = async () => await ImmichLogin.Open(api, Admin, "fixture-password", TestContext.Current.CancellationToken);

        // Assert
        var exception = await open.ShouldThrow<InvalidDataException>();
        exception.Message.ShouldBe("The Immich response was incomplete or not in the documented shape.");
        api.Bearer.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{"isInitialized":true}""", true)]
    [InlineData("""{"isInitialized":false}""", false)]
    public async Task The_initialization_answer_is_read_without_any_credential(string body, bool expected)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, body));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        // Act
        var initialized = await ImmichLogin.IsInitialized(api, TestContext.Current.CancellationToken);

        // Assert
        initialized.ShouldBe(expected);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("GET");
        request.Path.ShouldBe("/api/server/config");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"isInitialized":"yes"}""")]
    [InlineData("[]")]
    public async Task An_initialization_answer_that_does_not_say_is_a_malformed_answer(string body)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, body));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        // Act
        Func<Task> read = async () => await ImmichLogin.IsInitialized(api, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<InvalidDataException>();
        exception.Message.ShouldBe("The Immich response was incomplete or not in the documented shape.");
    }

    [Fact]
    public async Task Signing_up_sends_the_declared_identity_and_the_password_once()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.Created, "{}"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));

        await ImmichLogin.SignUp(api, Admin, "fixture-password", TestContext.Current.CancellationToken);

        // Act
        var request = handler.Requests.ShouldHaveSingleItem();

        // Assert
        request.Method.ShouldBe("POST");
        request.Path.ShouldBe("/api/auth/admin-sign-up");
        request.Body.ShouldBe("""{"email":"admin@example.test","password":"fixture-password","name":"Admin"}""");
    }

    [Theory]
    [InlineData(200)]
    [InlineData(299)]
    public async Task Closing_a_session_that_the_instance_ended_says_nothing_and_drops_the_token(int status)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => ((HttpStatusCode)status, "{}"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283")) { Bearer = "fixture-token" };
        using var error = new InvariantStringWriter();

        // Act
        await ImmichLogin.Close(new InvocationConfiguration { Error = error }, api);

        // Assert
        error.ToString().ShouldBeEmpty();
        api.Bearer.ShouldBeNull();
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Path.ShouldBe("/api/auth/logout");
        request.Authorization.ShouldBe("Bearer fixture-token");
    }

    [Theory]
    [InlineData(199)]
    [InlineData(300)]
    [InlineData(500)]
    public async Task Closing_a_session_that_the_instance_did_not_confirm_says_so_with_the_status_and_drops_the_token(int status)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => ((HttpStatusCode)status, "{}"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283")) { Bearer = "fixture-token" };
        using var error = new InvariantStringWriter();

        // Act
        await ImmichLogin.Close(new InvocationConfiguration { Error = error }, api);

        // Assert
        error.ToString().ShouldBe($"COULD NOT END the Immich session (HTTP {status}); it expires on its own.\n");
        api.Bearer.ShouldBeNull();
    }

    [Fact]
    public async Task Closing_a_session_over_a_broken_connection_says_so_and_drops_the_token()
    {
        // Arrange
        using var handler = new ThrowingHandler(new HttpRequestException("down"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283")) { Bearer = "fixture-token" };
        using var error = new InvariantStringWriter();

        // Act
        await ImmichLogin.Close(new InvocationConfiguration { Error = error }, api);

        // Assert
        error.ToString().ShouldBe("COULD NOT END the Immich session; it expires on its own.\n");
        api.Bearer.ShouldBeNull();
    }

    [Fact]
    public async Task Closing_without_a_session_sends_nothing()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, "{}"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var api = new ImmichApi(http, new Uri("http://immich.example.test:2283"));
        using var error = new InvariantStringWriter();

        // Act
        await ImmichLogin.Close(new InvocationConfiguration { Error = error }, api);

        // Assert
        handler.Requests.ShouldBeEmpty();
        error.ToString().ShouldBeEmpty();
    }
}
