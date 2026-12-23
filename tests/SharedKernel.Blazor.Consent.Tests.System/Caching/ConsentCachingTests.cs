using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.System.Caching;

/// <summary>
/// Tests that a page whose markup follows the visitor's consent is never marked for shared caches by <c>UseDefaultPublicCaching</c>, and
/// that a page of a site that needs no consent stays cacheable. They need no browser.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class ConsentCachingTests
{
    [Fact]
    public async Task A_page_that_loads_the_tags_for_a_consenting_visitor_is_not_shared_cacheable_and_varies_by_consent()
    {
        // Arrange
        await using var site = await TaggedSite.WithActiveTags();

        // Act
        using var response = await site.GetAsDecided(ConsentCategory.Analytics, ConsentCategory.Marketing);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        body.ShouldContain("https://www.googletagmanager.com/gtag/js?id=G-ABC123XYZ9", StringComparison.Ordinal);
        body.ShouldContain("https://connect.facebook.net/en_US/fbevents.js", StringComparison.Ordinal);
        var isPublic = response.Headers.CacheControl?.Public == true;
        isPublic.ShouldBeFalse("a shared cache would hand the tag loaders of this visitor to one who refused");
        response.Headers.Vary.ShouldContain("Cookie", "the consent cookie decides the markup");
        response.Headers.Vary.ShouldContain("Sec-GPC", "Global Privacy Control decides the markup");
        response.Headers.Vary.ShouldContain("DNT", "Do Not Track decides the markup");
    }

    [Fact]
    public async Task A_page_without_the_tags_for_a_visitor_who_refused_is_not_shared_cacheable_either()
    {
        // Arrange
        await using var site = await TaggedSite.WithActiveTags();

        // Act
        using var response = await site.GetAsDecided();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        body.ShouldNotContain("googletagmanager.com", StringComparison.Ordinal);
        var isPublic = response.Headers.CacheControl?.Public == true;
        isPublic.ShouldBeFalse("a shared cache would hand this page to a visitor who consented, whose tags would then never load");
        response.Headers.Vary.ShouldContain("Cookie", "the consent cookie decides the markup");
    }

    [Fact]
    public async Task A_page_that_shows_the_banner_is_never_public_even_when_the_antiforgery_cookie_is_already_held()
    {
        // Arrange
        await using var site = await TaggedSite.WithActiveTags();
        using var first = await site.Get();
        var antiforgery = first.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().Split(';')[0];

        // Act
        using var response = await site.Get(antiforgery);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        body.ShouldContain("consent-banner", StringComparison.Ordinal);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse("the visitor already holds the antiforgery cookie, so only the headers keep the page out of caches");
        var cacheControl = response.Headers.CacheControl.ShouldNotBeNull();
        cacheControl.Public.ShouldBeFalse("the banner form carries this visitor's antiforgery token");
        cacheControl.NoStore.ShouldBeTrue("antiforgery marks a page with a token as not storable");
    }

    [Fact]
    public async Task A_site_where_nothing_needs_consent_keeps_its_pages_public_and_adds_no_vary()
    {
        // Arrange
        await using var site = await TaggedSite.WithoutActiveTags();

        // Act
        using var response = await site.Get();

        // Assert
        var cacheControl = response.Headers.CacheControl.ShouldNotBeNull();
        cacheControl.Public.ShouldBeTrue("every visitor gets the same page, so a shared cache may keep it");
        cacheControl.MaxAge.ShouldBe(TimeSpan.FromSeconds(60));
        response.Headers.Vary.ShouldBeEmpty("nothing on the page depends on the visitor");
    }
}
