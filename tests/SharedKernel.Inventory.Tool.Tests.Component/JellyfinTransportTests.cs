using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the request shape Jellyfin demands and that a refused, redirected, truncated or malformed answer is a failure and never a success.</summary>
public sealed class JellyfinTransportTests
{
    [Fact]
    public async Task Every_request_carries_the_fields_the_server_parses_and_a_token_travels_in_the_authorization_header()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();

        // Act, Assert
        var verified = await f.Run("verify");
        verified.ShouldNotLeakSecrets();
        verified.ShouldNotHaveWrittenUnlessApplying();
        verified.ExitCode.ShouldBe(0);
        f.Server.Requests.ShouldNotBeEmpty();
        foreach (var request in f.Server.Requests)
        {
            foreach (var field in new[] { "Client=\"", "Device=\"fixture-device\"", "DeviceId=\"fixture-device\"", "Version=\"" })
            {
                request.Authorization.ShouldNotBeNull().ShouldContain(field, StringComparison.Ordinal);
            }

            request.LegacyToken.ShouldBeFalse();
        }

        f.Server.Requests.Where(static request => request.Path is not ("/Startup/User" or "/Users/AuthenticateByName") && !request.Authorization!.Contains("Token=\"", StringComparison.Ordinal)).ShouldBeEmpty();
        f.Server.Requests.Where(static request => request.Path == "/Users/AuthenticateByName" && request.Authorization!.Contains("Token=", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_redirect_is_a_failure_and_is_never_followed()
    {
        // Arrange
        using var f = new JellyfinFixture { Redirect = HttpStatusCode.Found };

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("status 302", StringComparison.Ordinal);
        result.Output.ShouldNotContain("elsewhere", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "/System/Configuration/network", "status 500")]
    [InlineData(HttpStatusCode.Forbidden, "/Users", "status 403")]
    [InlineData(HttpStatusCode.BadRequest, "/Users/AuthenticateByName", "status 400")]
    public async Task An_unexpected_status_is_reported_with_its_number_and_stops_the_run(HttpStatusCode status, string path, string expected)
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Fail = status;
        f.Server.FailPath = path;

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>login</html>")]
    [InlineData("[1]")]
    [InlineData("{\"x\":")]
    public async Task An_answer_that_is_not_the_documented_shape_proves_nothing(string garbage)
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Garbage = garbage;

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sign_in_that_returns_no_token_is_a_failure()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.OmitToken = true;

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("returned no access token", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_users_answer_that_is_not_a_list_of_objects_is_malformed()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Garbage = "{\"Items\":[]}";

        // Act, Assert
        var verified = await f.Run("verify");
        verified.ShouldNotLeakSecrets();
        verified.ShouldNotHaveWrittenUnlessApplying();
        verified.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_session_never_prints_its_token()
    {
        // Act, Assert
        new JellyfinSession("fixture-token-9", "id").ToString().ShouldNotContain("fixture-token", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(InvalidOperationException))]
    public async Task A_connection_that_breaks_is_a_generic_failure_without_details(Type kind)
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.Crash = (Exception)Activator.CreateInstance(kind, "connection to secret-host broke")!;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ReplaceLineEndings("\n").ShouldBe("Jellyfin did not confirm the declared state.\n");
    }

    [Fact]
    public async Task A_cancelled_command_is_not_reported_as_a_server_failure()
    {
        // Arrange
        using var f = new JellyfinFixture();
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "site.yml");
        await File.WriteAllTextAsync(path, JellyfinFixture.Declaration, TestContext.Current.CancellationToken);
        var root = new System.CommandLine.RootCommand { JellyfinCommandLine.Create(new JellyfinOperator(() => new DelegateHttpMessageHandler(async (request, ct) => await f.Server.Handle(request, ct)), static _ => "x")) };
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        var run = await InventoryCommandHarness.Capture(root.Parse(["jellyfin", "plan", "--site", path]), cancelled.Token);

        // Assert
        run.ExitCode.ShouldNotBe(0);
        run.Error.ShouldNotContain("did not confirm", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_oversized_or_empty_document_proves_nothing()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Garbage = new string('x', 5_000_000);

        // Act, Assert
        var oversized = await f.Run("verify");
        oversized.ShouldNotLeakSecrets();
        oversized.ShouldNotHaveWrittenUnlessApplying();
        oversized.ExitCode.ShouldBe(2);
        f.Server.Garbage = string.Empty;
        var emptyAnswer = await f.Run("verify");
        emptyAnswer.ShouldNotLeakSecrets();
        emptyAnswer.ShouldNotHaveWrittenUnlessApplying();
        emptyAnswer.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_library_entry_without_locations_or_a_name_is_reported_not_trusted()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Garbage = """[{"CollectionType":"movies"},{"Name":"Films","CollectionType":"movies"}]""";
        f.Server.GarbagePath = "/Library/VirtualFolders";

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("library Films: /media/Films is not one of its folders", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_user_without_a_name_is_never_taken_for_a_stranger()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var listed = new JsonArray(
            new JsonObject { ["Id"] = f.Server.User("keeper").Id, ["Policy"] = new JsonObject() },
            f.Server.User("alice").ToJson(),
            f.Server.User("bob").ToJson());
        f.Server.Garbage = listed.ToJsonString();
        f.Server.GarbagePath = "/Users";

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ReplaceLineEndings("\n").ShouldBe("No changes.\n");
    }

    [Fact]
    public async Task A_failure_without_a_status_reports_status_zero()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.Crash = new HttpRequestException("refused");

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("(status 0)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("refused", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unexpected_exception_type_is_not_swallowed()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.Crash = new NotSupportedException("bug");
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "site.yml");
        await File.WriteAllTextAsync(path, JellyfinFixture.Declaration, TestContext.Current.CancellationToken);
        var root = new System.CommandLine.RootCommand { JellyfinCommandLine.Create(new JellyfinOperator(() => new DelegateHttpMessageHandler(async (request, ct) => await f.Server.Handle(request, ct)), static _ => "x")) };

        // Act
        var run = await InventoryCommandHarness.Capture(root.Parse(["jellyfin", "plan", "--site", path]));

        // Assert
        run.ExitCode.ShouldNotBe(0);
        run.Error.ShouldNotContain("did not confirm", StringComparison.Ordinal);
    }
}
