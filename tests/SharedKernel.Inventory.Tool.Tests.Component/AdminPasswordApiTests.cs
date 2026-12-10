using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact requests and refusals of the DNS administration API client.</summary>
public sealed class AdminPasswordApiTests
{
    [Fact]
    public async Task A_login_sends_the_user_and_password_in_the_form_body_and_no_credential_header()
    {
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"ok","token":"session-1"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        var token = await new AdminPasswordApi(http, "admin").Login("candidate", TestContext.Current.CancellationToken);

        token.ShouldBe("session-1");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("POST");
        request.Path.ShouldBe("/api/user/login");
        request.Body.ShouldBe("user=admin&pass=candidate&includeInfo=false");
        request.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task A_password_change_carries_the_session_as_a_bearer_and_both_values_in_the_form_body()
    {
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"ok"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        await new AdminPasswordApi(http, "admin").Change("session-1", "current", "replacement", TestContext.Current.CancellationToken);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Path.ShouldBe("/api/user/changePassword");
        request.Body.ShouldBe("pass=current&newPass=replacement");
        request.Authorization.ShouldBe("Bearer session-1");
    }

    [Fact]
    public async Task A_change_the_server_answers_with_an_error_is_refused_by_name()
    {
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, """{"status":"error"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        Func<Task> change = async () => await new AdminPasswordApi(http, "admin").Change("session-1", "current", "replacement", TestContext.Current.CancellationToken);

        (await change.ShouldThrow<InvalidDataException>()).Message.ShouldBe("The server refused the password change.");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task An_error_status_is_an_invalid_response_even_when_its_body_looks_like_an_acceptance(HttpStatusCode status)
    {
        using var handler = new RespondingHandler(_ => (status, """{"status":"ok","token":"session-1"}"""));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        Func<Task> login = async () => await new AdminPasswordApi(http, "admin").Login("candidate", TestContext.Current.CancellationToken);

        (await login.ShouldThrow<InvalidDataException>()).Message.ShouldBe("The DNS administration API returned an invalid response.");
    }

    [Theory]
    [InlineData("""{"status":"ok"}""")]
    [InlineData("""{"status":"ok","token":""}""")]
    [InlineData("""{"status":"maybe"}""")]
    [InlineData("[]")]
    public async Task An_answer_that_is_neither_an_acceptance_nor_a_refusal_is_an_invalid_response(string body)
    {
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, body));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        Func<Task> login = async () => await new AdminPasswordApi(http, "admin").Login("candidate", TestContext.Current.CancellationToken);

        (await login.ShouldThrow<InvalidDataException>()).Message.ShouldBe("The DNS administration API returned an invalid response.");
    }
}
