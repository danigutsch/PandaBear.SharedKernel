using System.Net;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that the consent endpoints refuse forged posts and never redirect to another site.</summary>
public sealed class ConsentEndpointSecurityTests
{
    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("http://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("\\\\evil.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("page")]
    [InlineData("")]
    [InlineData("/page\r\nSet-Cookie: x=1")]
    public async Task A_return_address_that_is_not_a_local_path_sends_the_visitor_to_the_default_path(string target)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept", target);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldBe(new Uri("/", UriKind.Relative));
    }

    [Fact]
    public async Task A_missing_return_address_sends_the_visitor_to_the_configured_default_path()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats, configure: options => options.DefaultReturnPath = "/privacy");
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept", returnUrl: null);

        // Assert
        response.Headers.Location.ShouldBe(new Uri("/privacy", UriKind.Relative));
    }

    [Fact]
    public async Task A_local_path_with_a_query_is_kept()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept", "/tours?x=1&y=2");

        // Assert
        response.Headers.Location.ShouldBe(new Uri("/tours?x=1&y=2", UriKind.Relative));
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("reject")]
    [InlineData("save")]
    public async Task A_post_without_a_valid_antiforgery_token_is_refused_and_stores_nothing(string action)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        using var token = await visitor.Get("/token");

        // Act
        using var missing = await visitor.PostForm($"/consent/{action}", token: null, returnUrl: "/page");
        using var wrong = await visitor.PostForm($"/consent/{action}", token: "not-a-token", returnUrl: "/page");

        // Assert
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse();
    }

    [Fact]
    public async Task A_post_that_is_not_a_form_is_refused()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

        // Act
        using var response = await visitor.PostRaw("/consent/accept", content);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse();
    }

    [Fact]
    public async Task A_get_does_not_record_a_decision()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/consent/accept");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse();
    }

    [Fact]
    public async Task The_endpoints_follow_a_configured_prefix()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats, configure: options => options.EndpointPrefix = "/privacy/choice");
        using var visitor = app.Visit();
        var token = await visitor.GetText("/token");

        // Act
        using var response = await visitor.PostForm("/privacy/choice/reject", token, "/page");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        visitor.Cookies.ContainsKey("consent").ShouldBeTrue();
    }
}
