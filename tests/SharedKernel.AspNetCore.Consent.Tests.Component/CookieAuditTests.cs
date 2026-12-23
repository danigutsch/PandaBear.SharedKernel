using System.Net;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that every cookie a response sets is declared, and that a cookie the visitor did not consent to never leaves.</summary>
public sealed class CookieAuditTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task An_undeclared_cookie_throws_in_development_and_testing_without_its_value(string environment)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(environment, TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        var visit = async () => await visitor.Get("/set/rogue");

        // Assert
        var exception = await visit.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("'rogue'", StringComparison.Ordinal);
        exception.Message.ShouldNotContain(ConsentTestApp.CookieValue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_undeclared_cookie_in_production_is_kept_counted_and_its_name_logged_once()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var first = await visitor.Get("/set/rogue");
        using var second = await visitor.Get("/set/rogue");

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        first.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldStartWith("rogue=", StringComparison.Ordinal);
        app.Meters.Sum(ConsentTelemetry.UndeclaredCookiesCounterName).ShouldBe(2);
        var entry = app.Logs.Records.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(ConsentTelemetry.UndeclaredCookieEventId);
        entry.Message.ShouldContain("rogue", StringComparison.Ordinal);
        entry.Message.ShouldNotContain(ConsentTestApp.CookieValue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_log_entry_or_measurement_carries_a_cookie_value()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/set/rogue");
        using var blocked = await visitor.Get($"/set/{TestFeatures.ThemeCookie}");

        // Assert
        app.Logs.Records.ShouldAllSatisfy(entry => entry.Message.ShouldNotContain(ConsentTestApp.CookieValue, StringComparison.Ordinal));
        app.Meters.Measurements.ShouldAllSatisfy(measurement => measurement.Tags.Values.ShouldAllSatisfy(value => $"{value}".ShouldNotContain(ConsentTestApp.CookieValue, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_cookie_of_a_category_the_visitor_did_not_grant_is_removed_and_counted()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get($"/set/{TestFeatures.ThemeCookie}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse("a functional cookie needs the visitor's consent");
        app.Meters.Sum(ConsentTelemetry.BlockedCookiesCounterName, ConsentTelemetry.CategoryTag, nameof(ConsentCategory.Functional)).ShouldBe(1);
    }

    [Fact]
    public async Task A_cookie_is_kept_once_its_category_is_granted_and_only_that_category()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        using var decided = await visitor.Decide("save", "/page", ConsentCategory.Functional);

        // Act
        using var theme = await visitor.Get($"/set/{TestFeatures.ThemeCookie}");
        using var stats = await visitor.Get($"/set/{TestFeatures.StatsCookie}");

        // Assert
        theme.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldStartWith($"{TestFeatures.ThemeCookie}=", StringComparison.Ordinal);
        stats.Headers.Contains("Set-Cookie").ShouldBeFalse("the visitor did not grant analytics");
    }

    [Fact]
    public async Task A_privacy_signal_removes_every_cookie_that_is_not_strictly_necessary()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit(("Sec-GPC", "1"));

        // Act
        using var theme = await visitor.Get($"/set/{TestFeatures.ThemeCookie}");

        // Assert
        theme.Headers.Contains("Set-Cookie").ShouldBeFalse("Global Privacy Control denies functional cookies");
    }

    [Fact]
    public async Task The_antiforgery_and_consent_cookies_pass_the_audit_without_a_decision()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start("Development", TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var token = await visitor.Get("/token");
        using var decided = await visitor.Decide("reject");

        // Assert
        token.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldStartWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal);
        decided.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldStartWith("consent=", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_offending_cookie_is_removed_from_a_response_that_sets_several()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: [TestFeatures.Theme, TestFeatures.Session]);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/mixed");

        // Assert
        response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ShouldStartWith($"{TestFeatures.SessionCookie}=", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_response_that_starts_before_the_handler_returns_is_audited_when_it_starts()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/streamed");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse("the functional cookie was not consented to");
        app.Meters.Sum(ConsentTelemetry.BlockedCookiesCounterName).ShouldBe(1);
    }
}
