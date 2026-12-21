using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which endpoints a metrics token is probed against and the exact failure of an answer that is not a clear refusal.</summary>
public sealed class MetricsTokenProbePrivilegeTests
{
    [Fact]
    public async Task A_token_refused_everywhere_is_probed_at_the_settings_and_administration_endpoints_only()
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.Forbidden, null));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        var reaches = await new MetricsTokenProbe(http).ReachesPrivileged("fixture-token", TestContext.Current.CancellationToken);

        // Assert
        reaches.ShouldBeFalse();
        handler.Requests.Select(static request => request.Path).ToArray().ShouldBe(["/api/settings/get", "/api/admin/users/list"]);
        handler.Requests.Select(static request => request.Authorization).Distinct().ToArray().ShouldBe(["Bearer fixture-token"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, """{"status":"error","errorMessage":"something else"}""")]
    [InlineData(HttpStatusCode.OK, """{"status":"invalid-token"}""")]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    public async Task An_answer_that_is_not_a_clear_grant_or_refusal_is_surfaced_by_name(HttpStatusCode status, string body)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (status, body));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> probe = async () => await new MetricsTokenProbe(http).ReachesPrivileged("fixture-token", TestContext.Current.CancellationToken);
        var exception = await probe.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldBe("An unrecognised answer was returned for a privileged probe.");
        handler.Requests.Count.ShouldBe(1);
    }
}
