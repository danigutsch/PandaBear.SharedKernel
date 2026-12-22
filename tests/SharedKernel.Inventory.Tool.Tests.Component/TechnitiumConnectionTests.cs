using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact requests and refusals of the DNS administration API client.</summary>
public sealed class TechnitiumConnectionTests
{
    [Fact]
    public async Task A_login_sends_the_user_and_password_in_the_form_body_and_no_credential_header()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"ok","token":"session-1"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        var token = await new TechnitiumConnection(http).Login("admin", "candidate", false, TestContext.Current.CancellationToken);

        // Assert
        token!.Value.Token.ShouldBe("session-1");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("POST");
        request.Path.ShouldBe("/api/user/login");
        request.Body.ShouldBe("user=admin&pass=candidate&includeInfo=false");
        request.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task A_password_change_carries_the_session_as_a_bearer_and_both_values_in_the_form_body()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"ok"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        await new TechnitiumConnection(http).ChangePassword("session-1", "current", "replacement", TestContext.Current.CancellationToken);

        // Act
        var request = handler.Requests.ShouldHaveSingleItem();

        // Assert
        request.Path.ShouldBe("/api/user/changePassword");
        request.Body.ShouldBe("pass=current&newPass=replacement");
        request.Authorization.ShouldBe("Bearer session-1");
    }

    [Fact]
    public async Task A_change_the_server_answers_with_an_error_is_refused_by_name()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"error"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> change = async () => await new TechnitiumConnection(http).ChangePassword("session-1", "current", "replacement", TestContext.Current.CancellationToken);

        // Assert
        var changeError = await change.ShouldThrow<InvalidDataException>();
        changeError.Message.ShouldBe("The server refused the password change.");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task An_error_status_is_an_invalid_response_even_when_its_body_looks_like_an_acceptance(HttpStatusCode status)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (status, """{"status":"ok","token":"session-1"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> login = async () => await new TechnitiumConnection(http).Login("admin", "candidate", false, TestContext.Current.CancellationToken);

        // Assert
        var loginError = await login.ShouldThrow<InvalidDataException>();
        loginError.Message.ShouldBe("The DNS administration API returned an invalid response.");
    }

    [Theory]
    [InlineData("""{"status":"ok"}""")]
    [InlineData("""{"status":"ok","token":""}""")]
    [InlineData("""{"status":"ok","token":" "}""")]
    [InlineData("""{"status":"maybe"}""")]
    [InlineData("[]")]
    public async Task An_answer_that_is_neither_an_acceptance_nor_a_refusal_is_an_invalid_response(string body)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, body));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> login = async () => await new TechnitiumConnection(http).Login("admin", "candidate", false, TestContext.Current.CancellationToken);

        // Assert
        var loginError = await login.ShouldThrow<InvalidDataException>();
        loginError.Message.ShouldBe("The DNS administration API returned an invalid response.");
    }

    [Fact]
    public async Task A_refused_credential_opens_no_session()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"error","errorMessage":"Invalid username or password"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        var session = await new TechnitiumConnection(http).Login("admin", "candidate", true, TestContext.Current.CancellationToken);

        // Assert
        session.ShouldBeNull();
        handler.Requests.ShouldHaveSingleItem().Body.ShouldBe("user=admin&pass=candidate&includeInfo=true");
    }

    [Theory]
    [InlineData("""{"status":"ok"}""", true)]
    [InlineData("""{"status":"error"}""", false)]
    public async Task A_sign_out_carries_the_session_and_must_be_confirmed(string body, bool confirmed)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, body));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        var failure = await Record.ExceptionAsync(async () => await new TechnitiumConnection(http).Logout("session-1", TestContext.Current.CancellationToken));

        var closed = failure is null;

        // Assert
        closed.ShouldBe(confirmed);
        var request = handler.Requests.ShouldHaveSingleItem();
        (request.Path, request.Body, request.Authorization).ShouldBe(("/api/user/logout", string.Empty, "Bearer session-1"));
    }

    [Fact]
    public async Task An_answer_over_the_bound_is_never_read_as_a_session()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, $$"""{"status":"ok","token":"session-1","padding":"{{new string('x', 1_048_576)}}"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> login = async () => await new TechnitiumConnection(http).Login("admin", "candidate", false, TestContext.Current.CancellationToken);

        // Assert
        await login.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task The_session_of_a_client_cannot_be_closed_before_it_was_opened()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"ok"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act, Assert
        await new Func<Task>(async () => await new TechnitiumApi(http).Logout(TestContext.Current.CancellationToken)).ShouldThrow<InvalidOperationException>();

        handler.Requests.ShouldBeEmpty();
    }
}
