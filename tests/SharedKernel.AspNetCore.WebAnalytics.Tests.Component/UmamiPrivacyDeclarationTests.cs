using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;

namespace SharedKernel.AspNetCore.WebAnalytics.Tests.Component;

/// <summary>
/// Tests that Umami page views are in the privacy catalog only when the Umami target is added, as analytics that needs no consent, and
/// that the Umami path never declares or sets a cookie.
/// </summary>
public sealed class UmamiPrivacyDeclarationTests
{
    private const string DefaultCatalogVersion = "2ed9a7947877ecca";

    private static readonly string[] DeclaredData =
    [
        "page path and utm_* query values",
        "referring page on another site, without query or fragment",
        "first language tag of Accept-Language",
        "host name",
        "browser User-Agent",
        "client address shortened to its network",
    ];

    [Fact]
    public async Task Adding_umami_declares_cookieless_self_hosted_analytics_that_needs_no_consent()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default);

        // Act
        var catalog = site.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        var declaration = catalog.Declarations.ShouldHaveSingleItem();
        declaration.Feature.ShouldBe("Web analytics");
        declaration.Category.ShouldBe(ConsentCategory.Analytics);
        declaration.RequiresConsent.ShouldBeFalse();
        declaration.Cookies.ShouldBeEmpty();
        declaration.BrowserStorageKeys.ShouldBeEmpty();
        declaration.DataCategories.ShouldBe(DeclaredData);
        declaration.Processor.ShouldNotBeNull().SelfHosted.ShouldBeTrue();
        catalog.RequiresConsent.ShouldBeFalse();
    }

    [Fact]
    public async Task The_default_umami_declaration_keeps_the_catalog_version_so_stored_consents_stay_valid()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default);

        // Act
        var catalog = site.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Version.ShouldBe(DefaultCatalogVersion, "a changed default declaration asks every visitor of every site again");
        catalog.Declarations.ShouldHaveSingleItem().Retention.ShouldBeNull();
    }

    [Fact]
    public async Task Requiring_consent_declares_the_same_analytics_as_needing_consent()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default, configureUmami: options => options.RequireConsent = true, configureHost: host => host.AddConsent());

        // Act
        var catalog = site.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        var declaration = catalog.Declarations.ShouldHaveSingleItem(declaration => declaration.Feature == "Web analytics");
        declaration.Category.ShouldBe(ConsentCategory.Analytics);
        declaration.RequiresConsent.ShouldBeTrue();
        declaration.Cookies.ShouldBeEmpty();
        declaration.BrowserStorageKeys.ShouldBeEmpty();
        declaration.DataCategories.ShouldBe(DeclaredData);
        declaration.Processor.ShouldNotBeNull().SelfHosted.ShouldBeTrue();
        catalog.CategoriesRequiringConsent.ShouldBe([ConsentCategory.Analytics]);
    }

    [Fact]
    public async Task A_retention_is_declared_so_a_policy_page_can_state_it()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default, configureUmami: options => options.Retention = TimeSpan.FromDays(396));

        // Act
        var catalog = site.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        var declaration = catalog.Declarations.ShouldHaveSingleItem();
        declaration.Retention.ShouldBe(TimeSpan.FromDays(396));
        declaration.RequiresConsent.ShouldBeFalse("a retention alone does not ask for consent");
    }

    [Fact]
    public async Task A_retention_in_months_is_declared_in_months()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default, configureUmami: options => options.Retention = RetentionPeriod.FromMonths(13));

        // Act
        var catalog = site.Services.GetRequiredService<PrivacyCatalog>();

        // Assert
        catalog.Declarations.ShouldHaveSingleItem().Retention.ShouldBe(RetentionPeriod.FromMonths(13));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Without_an_umami_connection_string_nothing_is_declared(string? connectionString)
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, connectionString);

        // Act
        var declarations = site.Services.GetServices<ProcessingDeclaration>();

        // Assert
        declarations.ShouldBeEmpty();
        site.Services.GetService<PrivacyCatalog>().ShouldBeNull();
    }

    [Fact]
    public async Task The_umami_path_sets_no_cookie_and_sends_none()
    {
        // Arrange
        using var umami = new RecordingHttpMessageHandler();
        await using var site = await PageViewTestApp.Start(umami, UmamiConnections.Default);

        // Act
        using var page = await site.Visit(HttpMethod.Get, "/pt/viagens", ("Cookie", "visitor=secret-cookie"));
        var sent = await umami.WaitForRequests(1, TestContext.Current.CancellationToken);
        await site.Stop();

        // Assert
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        page.Headers.Contains("Set-Cookie").ShouldBeFalse("page views are cookieless");
        var request = sent.ShouldHaveSingleItem().Message;
        request.Headers.Contains("Cookie").ShouldBeFalse("the visitor's cookies are never forwarded to Umami");
        request.Content?.Headers.Contains("Cookie").ShouldNotBe(true);
        site.Services.GetRequiredService<PrivacyCatalog>().Declarations.ShouldAllSatisfy(declaration => declaration.Cookies.ShouldBeEmpty());
    }
}
