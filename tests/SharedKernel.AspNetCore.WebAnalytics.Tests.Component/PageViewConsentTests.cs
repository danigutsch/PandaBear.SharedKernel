using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;

namespace SharedKernel.AspNetCore.WebAnalytics.Tests.Component;

/// <summary>
/// Tests that a target which requires consent receives a page view only from a visitor who consented to its category, while every
/// other target keeps receiving it, and that such a target needs the consent registration.
/// </summary>
public sealed class PageViewConsentTests
{
    [Fact]
    public async Task Without_analytics_consent_umami_gets_no_page_view_and_a_target_without_the_requirement_still_does()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        var other = new RecordingPageViewTarget("other");
        await using var site = await PageViewTestApp.Start(
            umami,
            UmamiConnections.Default,
            configureUmami: options => options.RequireConsent = true,
            addTargets: pageViews => pageViews.AddTarget(_ => other),
            configureHost: host => host.AddConsent());

        // Act
        using var undecided = await site.Visit(HttpMethod.Get, "/pt/viagens");
        using var refused = await site.Visit(HttpMethod.Get, "/pt/destinos", site.ConsentCookie(ConsentCategory.Marketing));
        var received = await other.WaitFor(2, TestContext.Current.CancellationToken);
        await site.Stop();

        // Assert
        undecided.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.OK);
        received.Select(static pageView => pageView.PathAndQuery).ShouldBe(["/pt/viagens", "/pt/destinos"]);
        umami.Requests.ShouldBeEmpty("no page view leaves for a target whose category the visitor did not consent to");
        site.Meters.Measurements.ShouldBeEmpty("a page view held back for want of consent is not a dropped one");
    }

    [Fact]
    public async Task With_analytics_consent_umami_gets_the_page_view_and_the_page_gets_no_header_for_it()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(
            umami,
            UmamiConnections.Default,
            configureUmami: options => options.RequireConsent = true,
            configureHost: host => host.AddConsent());
        using var plain = await site.Visit(HttpMethod.Get, "/pt/sobre");

        // Act
        using var page = await site.Visit(HttpMethod.Get, "/pt/viagens", site.ConsentCookie(ConsentCategory.Analytics));
        var sent = await umami.WaitForRequests(1, TestContext.Current.CancellationToken);
        await site.Stop();

        // Assert
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        sent.ShouldHaveSingleItem().Body.ShouldNotBeNull().ShouldContain("/pt/viagens", StringComparison.Ordinal);
        umami.Requests.ShouldHaveSingleItem();
        var headers = page.Headers.Concat(page.Content.Headers).Select(static header => header.Key).Order(StringComparer.Ordinal).ToArray();
        var plainHeaders = plain.Headers.Concat(plain.Content.Headers).Select(static header => header.Key).Order(StringComparer.Ordinal).ToArray();
        headers.ShouldBe(plainHeaders, "reading consent for the recording changes nothing of the answer");
        page.Headers.Contains("Vary").ShouldBeFalse("the page markup does not depend on the consent");
        page.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task A_custom_target_added_with_a_required_category_waits_for_that_category()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        var marketing = new RecordingPageViewTarget("marketing");
        var typed = new RecordingPageViewTarget("typed");
        await using var site = await PageViewTestApp.Start(
            umami,
            UmamiConnections.Default,
            addTargets: pageViews =>
            {
                pageViews.Services.AddProcessingDeclaration(new ProcessingDeclaration(
                    "Campaign statistics",
                    "Counts page views for campaigns.",
                    ConsentCategory.Marketing,
                    dataFlow: new DataFlowDeclaration(["page path"], new ProcessorDeclaration("Campaigns", "EU", selfHosted: false))));
                pageViews.AddTarget(_ => marketing, ConsentCategory.Marketing);
                pageViews.Services.AddSingleton(typed);
                pageViews.AddTarget<RecordingPageViewTarget>(ConsentCategory.Marketing);
            },
            configureHost: host => host.AddConsent());

        // Act
        using var analyticsOnly = await site.Visit(HttpMethod.Get, "/pt/viagens", site.ConsentCookie(ConsentCategory.Analytics));
        using var both = await site.Visit(HttpMethod.Get, "/pt/destinos", site.ConsentCookie(ConsentCategory.Analytics, ConsentCategory.Marketing));
        var byFactory = await marketing.WaitFor(1, TestContext.Current.CancellationToken);
        var byType = await typed.WaitFor(1, TestContext.Current.CancellationToken);
        var toUmami = await umami.WaitForRequests(2, TestContext.Current.CancellationToken);
        await site.Stop();

        // Assert
        byFactory.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/pt/destinos");
        byType.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/pt/destinos");
        toUmami.Count.ShouldBe(2, "Umami needs no consent by default and gets every page view");
    }

    [Fact]
    public async Task A_target_that_requires_consent_stops_the_host_when_consent_is_not_registered()
    {
        // Arrange
        await using var app = OptionsTestHost.Build(UmamiConnections.Default, configureUmami: options => options.RequireConsent = true);

        // Act
        var start = async () => await app.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var exception = await start.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("builder.AddConsent()", StringComparison.Ordinal);
        exception.Message.ShouldContain("umami", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_site_whose_targets_require_no_consent_starts_without_the_consent_registration()
    {
        // Arrange
        await using var app = OptionsTestHost.Build(UmamiConnections.Default, addTargets: pageViews => pageViews.AddTarget(_ => new RecordingPageViewTarget("other")));

        // Act
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        app.Services.GetService<IConsentAccessor>().ShouldBeNull();
        app.Services.GetRequiredService<PageViewQueues>().All.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_target_whose_category_no_declaration_requires_consent_for_stops_the_host()
    {
        // Arrange
        await using var app = OptionsTestHost.Build(
            UmamiConnections.Default,
            addTargets: pageViews => pageViews.AddTarget(_ => new RecordingPageViewTarget("other"), ConsentCategory.Analytics),
            configureHost: host => host.AddConsent());

        // Act
        var start = async () => await app.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var exception = await start.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("other", StringComparison.Ordinal);
        exception.Message.ShouldContain(nameof(ConsentCategory.Analytics), StringComparison.Ordinal);
        exception.Message.ShouldContain(nameof(ProcessingDeclaration), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_target_whose_category_a_declaration_requires_consent_for_starts()
    {
        // Arrange
        await using var app = OptionsTestHost.Build(
            UmamiConnections.Default,
            configureUmami: options => options.RequireConsent = true,
            addTargets: pageViews => pageViews.AddTarget(_ => new RecordingPageViewTarget("other"), ConsentCategory.Analytics),
            configureHost: host => host.AddConsent());

        // Act
        await app.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var queues = app.Services.GetRequiredService<PageViewQueues>().All;
        queues.Select(static queue => queue.RequiredConsent).ShouldBe([ConsentCategory.Analytics, ConsentCategory.Analytics]);
    }

    [Fact]
    public void Strictly_necessary_is_refused_as_a_required_category()
    {
        // Arrange
        var builder = TestWebHosts.CreateBuilder();
        var pageViews = builder.AddPageViews();

        // Act
        var byFactory = () => pageViews.AddTarget(_ => new RecordingPageViewTarget("other"), ConsentCategory.StrictlyNecessary);
        var byType = () => pageViews.AddTarget<RecordingPageViewTarget>(ConsentCategory.StrictlyNecessary);

        // Assert
        byFactory.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiredConsent");
        byType.ShouldThrow<ArgumentException>().ParamName.ShouldBe("requiredConsent");
    }

    [Fact]
    public void A_required_category_that_is_not_defined_is_refused()
    {
        // Arrange
        var builder = TestWebHosts.CreateBuilder();
        var pageViews = builder.AddPageViews();

        // Act
        var add = () => pageViews.AddTarget(_ => new RecordingPageViewTarget("other"), (ConsentCategory)42);

        // Assert
        add.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("requiredConsent");
    }
}
