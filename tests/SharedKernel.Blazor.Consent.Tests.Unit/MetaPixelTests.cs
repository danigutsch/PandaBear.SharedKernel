using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the Meta Pixel: what it writes, in which order, and when it loads Meta's script.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class MetaPixelTests : BunitContext
{
    [Fact]
    public void The_pixel_renders_nothing_when_no_pixel_ID_is_set()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Marketing], services => services.AddMetaPixel(_ => { }));
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing])));

        // Assert
        cut.Markup.ShouldBeEmpty("an unconfigured pixel must not reach the page");
    }

    [Fact]
    public void Without_consent_the_pixel_revokes_before_init_and_neither_grants_tracks_nor_loads_meta()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        var inline = cut.FindAll("script").ShouldHaveSingleItem("only the inline script is written without consent").TextContent;
        inline.ShouldContainInOrder("fbq('consent','revoke');", "fbq('init','1234567890');");
        inline.ShouldNotContain("'grant'", StringComparison.Ordinal);
        inline.ShouldNotContain("'track'", StringComparison.Ordinal);
        cut.Markup.ShouldNotContain("connect.facebook.net", StringComparison.Ordinal);
    }

    [Fact]
    public void After_marketing_consent_the_order_is_revoke_init_grant_track_and_then_the_script_element()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing])));

        // Assert
        cut.Markup.ShouldContainInOrder(
            "fbq('consent','revoke');",
            "fbq('init','1234567890');",
            "fbq('consent','grant');",
            "fbq('track','PageView');",
            "<script async src=\"https://connect.facebook.net/en_US/fbevents.js\"");
    }

    [Fact]
    public void Other_consent_than_marketing_does_not_grant()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics, ConsentCategory.Functional])));

        // Assert
        cut.Markup.ShouldNotContain("'grant'", StringComparison.Ordinal);
        cut.Markup.ShouldNotContain("facebook.net", StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_ID_is_passed_to_the_page_view_for_deduplication()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters
            .AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing]))
            .Add(component => component.EventId, "pv-2026.12:21_abc"));

        // Assert
        cut.Markup.ShouldContain("fbq('track','PageView',{},{eventID:'pv-2026.12:21_abc'});", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x');alert(1);//")]
    [InlineData("with space")]
    [InlineData("")]
    public void An_event_ID_that_could_inject_script_is_refused(string eventId)
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var render = () => Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.EventId, eventId));

        // Assert
        var failure = render.ShouldThrow<ArgumentException>();
        failure.Message.ShouldNotContain("alert", StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_ID_longer_than_sixty_four_characters_is_refused()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var render = () => Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.EventId, new string('a', 65)));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void The_nonce_is_written_on_both_script_elements()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var cut = Render<MetaPixel>(parameters => parameters
            .AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing]))
            .Add(component => component.Nonce, "dGhlLW5vbmNl"));

        // Assert
        cut.FindAll("script").Count.ShouldBe(2);
        cut.FindAll("script").ShouldAllSatisfy(script => script.GetAttribute("nonce").ShouldBe("dGhlLW5vbmNl"));
    }

    [Fact]
    public void A_nonce_that_is_not_base64_is_refused()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var render = () => Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Nonce, "\"><script>"));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("123');alert(1);//")]
    [InlineData("1234")]
    [InlineData("12345678901234567890123")]
    [InlineData("123456\n")]
    public void A_pixel_ID_that_could_inject_script_is_refused_when_registering_and_the_message_does_not_repeat_it(string id)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(id);
        var services = new ServiceCollection();

        // Act
        var register = () => services.AddMetaPixel(options => options.PixelId = id);

        // Assert
        var failure = register.ShouldThrow<ArgumentException>();
        failure.Message.ShouldNotContain(id.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_invalid_pixel_ID_set_after_registration_is_refused_when_rendering()
    {
        // Arrange
        using var site = ConsentSite.Create();
        site.Install(this);
        Services.AddSingleton(Options.Create(new MetaPixelOptions { PixelId = "1');alert(1);//" }));

        // Act
        var render = () => Render<MetaPixel>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        var failure = render.ShouldThrow<InvalidOperationException>();
        failure.Message.ShouldNotContain("alert", StringComparison.Ordinal);
    }

    [Fact]
    public void The_pixel_refuses_to_render_without_an_HTTP_context()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();
        site.Install(this);

        // Act
        var render = () => Render<MetaPixel>();

        // Assert
        render.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void An_active_pixel_declares_marketing_with_meta_outside_the_eu_and_brazil_in_the_catalog()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();

        // Act
        var declaration = site.Catalog.Declarations.ShouldHaveSingleItem(item => item.Feature == "MetaPixel");

        // Assert
        declaration.Category.ShouldBe(ConsentCategory.Marketing);
        declaration.RequiresConsent.ShouldBeTrue("marketing needs consent");
        var processor = declaration.Processor.ShouldNotBeNull();
        processor.Name.ShouldBe("Meta Platforms, Inc.");
        processor.Region.ShouldContain("outside the EU and Brazil", StringComparison.Ordinal);
        declaration.Cookies.Select(cookie => cookie.Name).ShouldBeEquivalentTo("_fbp", "_fbc");
    }

    [Fact]
    public void An_inactive_pixel_declares_nothing()
    {
        // Arrange
        using var site = ConsentSite.Create(register: services => services.AddMetaPixel(_ => { }));

        // Act
        var declared = site.Catalog.Declarations.Where(item => item.Feature == "MetaPixel").ToArray();

        // Assert
        declared.ShouldBeEmpty("an unconfigured pixel does nothing to declare");
    }

    [Fact]
    public void Registering_needs_services_and_a_configuration_action()
    {
        // Act
        var withoutServices = () => TagServiceCollectionExtensions.AddMetaPixel(null!, _ => { });
        var withoutAction = () => new ServiceCollection().AddMetaPixel(null!);

        // Assert
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        withoutAction.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configure");
    }
}
