using Microsoft.AspNetCore.Http;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests that every component whose markup follows the visitor's consent marks the response as varying by it, and no other does.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ConsentVaryTests : BunitContext
{
    private const string Expected = "Cookie, Sec-GPC, DNT";

    [Fact]
    public void The_banner_marks_the_response_as_varying_by_consent_whether_it_shows_or_not()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        var asked = site.Visit();
        var decided = site.Visit(granted: []);

        // Act
        Render<ConsentBanner>(parameters => parameters.AddCascadingValue<HttpContext>(asked));
        Render<ConsentBanner>(parameters => parameters.AddCascadingValue<HttpContext>(decided));

        // Assert
        asked.Response.Headers.Vary.ToString().ShouldBe(Expected);
        decided.Response.Headers.Vary.ToString().ShouldBe(Expected, "a cached page without the banner must not reach a visitor who still has to decide");
    }

    [Fact]
    public void The_preferences_mark_the_response_as_varying_by_consent()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        var context = site.Visit(granted: [ConsentCategory.Analytics]);

        // Act
        Render<ConsentPreferences>(parameters => parameters.AddCascadingValue<HttpContext>(context));

        // Assert
        context.Response.Headers.Vary.ToString().ShouldBe(Expected);
    }

    [Fact]
    public void An_active_google_tag_marks_the_response_as_varying_by_consent_with_and_without_consent()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();
        site.Install(this);
        var consented = site.Visit(granted: [ConsentCategory.Analytics]);
        var refused = site.Visit(granted: []);

        // Act
        Render<GoogleTag>(parameters => parameters.AddCascadingValue<HttpContext>(consented));
        Render<GoogleTag>(parameters => parameters.AddCascadingValue<HttpContext>(refused));

        // Assert
        consented.Response.Headers.Vary.ToString().ShouldBe(Expected);
        refused.Response.Headers.Vary.ToString().ShouldBe(Expected);
    }

    [Fact]
    public void An_active_meta_pixel_marks_the_response_as_varying_by_consent()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);
        var context = site.Visit(granted: [ConsentCategory.Marketing]);

        // Act
        Render<MetaPixel>(parameters => parameters.AddCascadingValue<HttpContext>(context));

        // Assert
        context.Response.Headers.Vary.ToString().ShouldBe(Expected);
    }

    [Fact]
    public void Tags_without_an_ID_leave_the_response_alone_even_when_another_feature_needs_consent()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics], services =>
        {
            services.AddGoogleTag(_ => { });
            services.AddMetaPixel(_ => { });
        });
        site.Install(this);
        var context = site.Visit(granted: [ConsentCategory.Analytics]);

        // Act
        Render<GoogleTag>(parameters => parameters.AddCascadingValue<HttpContext>(context));
        Render<MetaPixel>(parameters => parameters.AddCascadingValue<HttpContext>(context));

        // Assert
        context.Response.Headers.Vary.Count.ShouldBe(0, "an inactive tag renders the same nothing for every visitor");
    }

    [Fact]
    public void Nothing_varies_when_no_declaration_needs_consent()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.SelfHostedCounter]);
        site.Install(this);
        var context = site.Visit();

        // Act
        Render<ConsentBanner>(parameters => parameters.AddCascadingValue<HttpContext>(context));
        Render<ConsentPreferences>(parameters => parameters.AddCascadingValue<HttpContext>(context));

        // Assert
        context.Response.Headers.Vary.Count.ShouldBe(0, "every visitor gets the same page, so it stays cacheable");
    }

    [Fact]
    public void The_cookie_policy_table_never_varies_the_response()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        var context = site.Visit();

        // Act
        Render<CookiePolicyTable>(parameters => parameters.AddCascadingValue<HttpContext>(context));

        // Assert
        context.Response.Headers.Vary.Count.ShouldBe(0, "the table shows the catalog, which is the same for every visitor");
    }
}
