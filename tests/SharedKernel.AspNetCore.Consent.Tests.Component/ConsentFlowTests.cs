using System.Net;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests what a visitor is asked, what a decision stores and what each request is allowed.</summary>
public sealed class ConsentFlowTests
{
    private const string OldVersionCookie = "0000000000000000.2.1700000000";

    [Fact]
    public async Task A_first_visit_needs_a_decision_and_grants_only_strictly_necessary()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        var state = await visitor.GetText("/state");

        // Assert
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
    }

    [Fact]
    public async Task Accepting_all_grants_every_category_that_needs_consent_and_stores_the_decision_in_a_hardened_cookie()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldBe(new Uri("/page", UriKind.Relative));
        var setCookie = response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem(value => value.StartsWith("consent=", StringComparison.Ordinal));
        setCookie.ShouldContain("httponly", StringComparison.OrdinalIgnoreCase);
        setCookie.ShouldContain("secure", StringComparison.OrdinalIgnoreCase);
        setCookie.ShouldContain("samesite=lax", StringComparison.OrdinalIgnoreCase);
        setCookie.ShouldContain("max-age=15724800", StringComparison.OrdinalIgnoreCase);
        setCookie.ShouldContain("path=/", StringComparison.OrdinalIgnoreCase);
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary, Functional, Analytics;decided=True".Replace(", ", ",", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejecting_all_grants_only_strictly_necessary_and_stops_asking()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("reject");
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary;decided=True");
    }

    [Fact]
    public async Task Saving_a_selection_grants_only_the_chosen_categories_that_need_consent()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("save", "/page", ConsentCategory.Analytics, ConsentCategory.Marketing, ConsentCategory.StrictlyNecessary);
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Analytics;decided=True");
    }

    [Theory]
    [InlineData("Sec-GPC", "1")]
    [InlineData("DNT", "1")]
    public async Task A_privacy_signal_denies_every_category_except_strictly_necessary_without_asking(string header, string value)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit((header, value));

        // Act
        var state = await visitor.GetText("/state");

        // Assert
        state.ShouldBe("needed=False;signal=True;granted=StrictlyNecessary;decided=False");
    }

    [Theory]
    [InlineData("Sec-GPC", "0")]
    [InlineData("DNT", "0")]
    [InlineData("Sec-GPC", "")]
    public async Task A_privacy_signal_that_is_not_one_changes_nothing(string header, string value)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit((header, value));

        // Act
        var state = await visitor.GetText("/state");

        // Assert
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
    }

    [Fact]
    public async Task A_privacy_signal_is_ignored_when_honoring_it_is_turned_off()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats, configure: options => options.HonorPrivacySignals = false);
        using var visitor = app.Visit(("Sec-GPC", "1"));

        // Act
        var state = await visitor.GetText("/state");

        // Assert
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
    }

    [Fact]
    public async Task An_explicit_decision_made_with_a_privacy_signal_wins_over_the_signal()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit(("Sec-GPC", "1"));

        // Act
        using var response = await visitor.Decide("accept");
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Functional,Analytics;decided=True");
    }

    [Fact]
    public async Task A_decision_for_another_catalog_version_counts_as_no_decision()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        using var accepted = await visitor.Decide("accept");
        var current = visitor.Cookies["consent"];

        // Act
        visitor.Hold("consent", OldVersionCookie);
        var stale = await visitor.GetText("/state");
        visitor.Hold("consent", current);
        var restored = await visitor.GetText("/state");

        // Assert
        stale.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
        restored.ShouldContain("decided=True", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decision_follows_the_catalog_when_a_feature_is_added()
    {
        // Arrange
        string decided;
        await using (var before = await ConsentTestApp.Start(declarations: [TestFeatures.Theme]))
        {
            using var visitor = before.Visit();
            using var accepted = await visitor.Decide("accept");
            decided = visitor.Cookies["consent"];
        }

        await using var after = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var returning = after.Visit();
        returning.Hold("consent", decided);

        // Act
        var state = await returning.GetText("/state");

        // Assert
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("a.b.c")]
    [InlineData("...")]
    [InlineData("0.0.0.0")]
    public async Task A_cookie_that_is_malformed_counts_as_no_decision_without_failing_or_logging(string value)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        var version = app.Services.GetRequiredService<PrivacyCatalog>().Version;
        visitor.Hold("consent", value);
        var tampered = new[]
        {
            $"{version}.99.1700000000",
            $"{version}.-1.1700000000",
            $"{version}.x.1700000000",
            $"{version}.2.-5",
            $"{version}.2.99999999999999",
            $"{version}.2.1700000000.extra",
            $"{version}.2.{new string('9', 80)}",
        };

        // Act
        var states = new List<string> { await visitor.GetText("/state") };
        foreach (var cookie in tampered)
        {
            visitor.Hold("consent", cookie);
            states.Add(await visitor.GetText("/state"));
        }

        // Assert
        states.ShouldAllSatisfy(state => state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False"));
        app.Logs.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_catalog_where_nothing_needs_consent_asks_for_nothing_and_grants_everything()
    {
        // Arrange
        var necessary = new ProcessingDeclaration("Session", "Signs in.", ConsentCategory.StrictlyNecessary);
        var exempt = new ProcessingDeclaration(
            "Analytics",
            "Counts page views.",
            ConsentCategory.Analytics,
            dataFlow: new DataFlowDeclaration(processor: new ProcessorDeclaration("Umami", "EU", selfHosted: true)),
            requiresConsent: false);
        await using var app = await ConsentTestApp.Start(declarations: [necessary, exempt]);
        using var visitor = app.Visit();

        // Act
        var state = await visitor.GetText("/state");

        // Assert
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Analytics;decided=False");
    }

    [Fact]
    public async Task The_consent_cookie_and_the_antiforgery_cookie_are_declared_as_strictly_necessary()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start();

        // Act
        var catalog = app.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.FindCookie("consent").ShouldNotBeNull().Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        catalog.FindCookie(".AspNetCore.Antiforgery.abc").ShouldNotBeNull().Category.ShouldBe(ConsentCategory.StrictlyNecessary);
        catalog.RequiresConsent.ShouldBeFalse();
    }

    [Fact]
    public async Task A_custom_cookie_name_and_lifetime_are_used_and_declared()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(
            declarations: TestFeatures.ThemeAndStats,
            configure: options =>
            {
                options.CookieName = "my-consent";
                options.Lifetime = TimeSpan.FromDays(30);
            });
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");

        // Assert
        var setCookie = response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem(value => value.StartsWith("my-consent=", StringComparison.Ordinal));
        setCookie.ShouldContain("max-age=2592000", StringComparison.OrdinalIgnoreCase);
        app.Services.GetRequiredService<PrivacyCatalog>().Covers("my-consent").ShouldNotBeNull();
    }

    [Fact]
    public async Task Decisions_are_counted_by_kind()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var accepted = await visitor.Decide("accept");
        using var rejected = await visitor.Decide("reject");
        using var saved = await visitor.Decide("save", "/page", ConsentCategory.Functional);

        // Assert
        app.Meters.Sum(ConsentTelemetry.DecisionsCounterName, ConsentTelemetry.DecisionTag, ConsentTelemetry.AcceptAllDecision).ShouldBe(1);
        app.Meters.Sum(ConsentTelemetry.DecisionsCounterName, ConsentTelemetry.DecisionTag, ConsentTelemetry.RejectAllDecision).ShouldBe(1);
        app.Meters.Sum(ConsentTelemetry.DecisionsCounterName, ConsentTelemetry.DecisionTag, ConsentTelemetry.SelectionDecision).ShouldBe(1);
    }
}
