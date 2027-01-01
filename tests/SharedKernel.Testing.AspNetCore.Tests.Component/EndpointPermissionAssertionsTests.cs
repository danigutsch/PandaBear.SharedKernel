using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using SharedKernel.AspNetCore.Authentication;

namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Tests the check that every endpoint of a started host names a permission or allows anonymous access.</summary>
[TestScope(TestScope.Component)]
[Trait(TestTraitNames.CapabilityName, "EndpointPermissions")]
public sealed class EndpointPermissionAssertionsTests
{
    [Fact]
    public async Task Endpoints_that_rely_on_the_fallback_policy_fail_with_their_method_and_route()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
        {
            app.MapGet("/orders", static () => "ok").RequireAuthorization(PermissionApi.ReadPermission);
            app.MapGroup("/orders").MapDelete("/{id:guid}", static (Guid id) => id);
            app.MapMethods("/orders/export", ["POST", "GET"], static () => "ok");
            app.Map("/legacy", static () => "ok");
        });

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint());

        // Assert
        failure.Message.ShouldContain("\n  DELETE /orders/{id:guid}\n", StringComparison.Ordinal);
        failure.Message.ShouldContain("\n  GET,POST /orders/export\n", StringComparison.Ordinal);
        failure.Message.ShouldContain("\n  ANY /legacy\n", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("GET /orders\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_endpoint_that_names_a_permission_policy_passes()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
            app.MapGroup("/orders").RequireAuthorization(PermissionApi.ReadPermission).MapGet("/", static () => "ok"));

        // Act, Assert
        app.Services.ShouldNamePermissionOnEveryEndpoint();
    }

    [Fact]
    public async Task An_endpoint_whose_inline_policy_requires_a_permission_passes()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
            app.MapGet("/orders", static () => "ok").RequireAuthorization(static policy => policy.RequirePermission(PermissionApi.ReadPermission)));

        // Act, Assert
        app.Services.ShouldNamePermissionOnEveryEndpoint();
    }

    [Fact]
    public async Task An_anonymous_endpoint_passes()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app => app.MapGet("/health", static () => "ok").AllowAnonymous());

        // Act, Assert
        app.Services.ShouldNamePermissionOnEveryEndpoint();
    }

    [Fact]
    public async Task Authorization_without_a_permission_does_not_count()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
        {
            app.MapGet("/bare", static () => "ok").RequireAuthorization();
            app.MapGet("/role", static () => "ok").RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });
            app.MapGet("/inline", static () => "ok").RequireAuthorization(static policy => policy.RequireAuthenticatedUser());
        });

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint());

        // Assert
        failure.Message.ShouldContain("GET /bare\n", StringComparison.Ordinal);
        failure.Message.ShouldContain("GET /role\n", StringComparison.Ordinal);
        failure.Message.ShouldContain("GET /inline\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_endpoint_excluded_with_a_reason_passes()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app => app.MapGet("/openapi/{documentName}.json", static () => "ok"));

        // Act, Assert
        app.Services.ShouldNamePermissionOnEveryEndpoint(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GET /openapi/{documentName}.json"] = "Development only"
        });
    }

    [Fact]
    public async Task An_exclusion_covers_only_its_own_method()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
        {
            app.MapGet("/orders", static () => "ok");
            app.MapPost("/orders", static () => "ok");
        });

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GET /orders"] = "Any staff member may read"
        }));

        // Assert
        failure.Message.ShouldContain("POST /orders\n", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("GET /orders", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GET /removed")]
    [InlineData("GET /orders")]
    public async Task An_exclusion_that_no_offending_endpoint_needs_fails(string stale)
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app =>
            app.MapGet("/orders", static () => "ok").RequireAuthorization(PermissionApi.ReadPermission));

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [stale] = "Was public"
        }));

        // Assert
        failure.Message.ShouldContain($"\n  {stale} (Was public)\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_exclusion_without_a_reason_is_rejected()
    {
        // Arrange
        await using var app = await PermissionApi.Started(static app => app.MapGet("/orders", static () => "ok"));

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<ArgumentException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GET /orders"] = " "
        }));

        // Assert
        failure.ParamName.ShouldBe("exclusions");
        failure.Message.ShouldContain("GET /orders", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_that_has_not_started_fails_instead_of_passing_without_endpoints()
    {
        // Arrange
        await using var app = PermissionApi.NotStarted(static app => app.MapGet("/orders", static () => "ok"));

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => app.Services.ShouldNamePermissionOnEveryEndpoint());

        // Assert
        failure.Message.ShouldContain("no endpoints", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_web_application_factory_is_checked_through_its_services()
    {
        // Arrange
        await using var factory = WebApplicationTestHost.Create<Program>();

        // Act
        var failure = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => factory.Services.ShouldNamePermissionOnEveryEndpoint());

        // Assert
        failure.Message.ShouldContain("GET /ping\n", StringComparison.Ordinal);
        failure.Message.ShouldContain(" /state\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failure_starts_with_the_message_of_the_test(bool withExclusions)
    {
        // Arrange
        const string reason = "every order endpoint is private";
        await using var app = await PermissionApi.Started(static app => app.MapGet("/orders", static () => "ok"));
        Action check = withExclusions
            ? () => app.Services.ShouldNamePermissionOnEveryEndpoint(new Dictionary<string, string>(StringComparer.Ordinal), reason)
            : () => app.Services.ShouldNamePermissionOnEveryEndpoint(reason);

        // Act
        var failure = check.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldStartWith(reason + Environment.NewLine, StringComparison.Ordinal);
        failure.Message.ShouldContain("GET /orders", StringComparison.Ordinal);
    }
}
