using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that a decision expires the cookies of the categories it does not grant.</summary>
public sealed class ConsentWithdrawalTests
{
    private static readonly ProcessingDeclaration[] Google =
    [
        TestFeatures.Session,
        new("Google Analytics", "Measures visits.", ConsentCategory.Analytics,
            [
                new CookieDeclaration("_ga", "Visitor id.", ConsentCategory.Analytics, TimeSpan.FromDays(400)),
                new CookieDeclaration("_ga_", "Session state.", ConsentCategory.Analytics, TimeSpan.FromDays(400), isPrefix: true),
            ]),
        new("Google ads", "Measures ads.", ConsentCategory.Marketing,
            [new CookieDeclaration("_gcl_au", "Ad conversions.", ConsentCategory.Marketing, TimeSpan.FromDays(90))]),
    ];

    [Fact]
    public async Task Rejecting_expires_every_covered_cookie_the_visitor_sent()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: Google);
        using var visitor = WithdrawalCookies.HoldingEverything(app);

        // Act
        using var response = await visitor.Decide("reject");

        // Assert
        WithdrawalCookies.Expired(response).Order().ToArray().ShouldBe(["_ga", "_ga_ABC123", "_gcl_au"]);
        response.Headers.GetValues("Set-Cookie").Where(static value => value.StartsWith("_ga=", StringComparison.Ordinal)).ShouldHaveSingleItem()
            .ShouldContain("path=/", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_selection_that_keeps_analytics_expires_only_the_marketing_cookies()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: Google);
        using var visitor = WithdrawalCookies.HoldingEverything(app);

        // Act
        using var response = await visitor.Decide("save", "/page", ConsentCategory.Analytics);

        // Assert
        WithdrawalCookies.Expired(response).ShouldBe(["_gcl_au"]);
    }

    [Fact]
    public async Task Accepting_all_expires_nothing()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: Google);
        using var visitor = WithdrawalCookies.HoldingEverything(app);

        // Act
        using var response = await visitor.Decide("accept");

        // Assert
        WithdrawalCookies.Expired(response).ShouldBeEmpty();
    }

    [Fact]
    public async Task Strictly_necessary_and_uncovered_cookies_are_never_expired()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: Google);
        using var visitor = WithdrawalCookies.HoldingEverything(app);
        visitor.Hold(".AspNetCore.Antiforgery.abc", "x");
        visitor.Hold("consent", "x");

        // Act
        using var response = await visitor.Decide("reject");

        // Assert
        var expired = WithdrawalCookies.Expired(response);
        expired.ShouldNotContain("session");
        expired.ShouldNotContain("consent");
        expired.ShouldNotContain("other");
        expired.ShouldNotContain(".AspNetCore.Antiforgery.abc");
    }
}
