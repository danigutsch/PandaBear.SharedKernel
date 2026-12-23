using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the Google tag: what it writes, in which order, and when it loads Google's script.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class GoogleTagTests : BunitContext
{
    private const string Id = "G-ABC123XYZ9";

    [Fact]
    public void The_tag_renders_nothing_when_no_measurement_ID_is_set()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics], services => services.AddGoogleTag(_ => { }));
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics])));

        // Assert
        cut.Markup.ShouldBeEmpty("an unconfigured tag must not reach the page");
    }

    [Fact]
    public void The_tag_renders_nothing_when_the_ID_is_blank()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics], services => services.AddGoogleTag(options => options.MeasurementId = "  "));
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Markup.ShouldBeEmpty("a blank id is no id");
    }

    [Fact]
    public void Without_consent_the_default_denies_every_signal_and_no_script_element_loads_google()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        var scripts = cut.FindAll("script");
        var inline = scripts.ShouldHaveSingleItem("only the inline default is written without consent").TextContent;
        inline.ShouldContain("gtag('consent','default',{'ad_storage':'denied','analytics_storage':'denied','ad_user_data':'denied','ad_personalization':'denied','wait_for_update':500});", StringComparison.Ordinal);
        inline.ShouldNotContain("'update'", StringComparison.Ordinal);
        inline.ShouldNotContain("gtag('config'", StringComparison.Ordinal);
        cut.Markup.ShouldNotContain("googletagmanager.com", StringComparison.Ordinal);
    }

    [Fact]
    public void After_the_choice_the_default_comes_first_then_the_update_then_the_config_and_last_the_script_element()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(null, Features.Analytics);
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics])));

        // Assert
        cut.Markup.ShouldContainInOrder(
            "gtag('consent','default'",
            "gtag('consent','update',{'ad_storage':'denied','analytics_storage':'granted','ad_user_data':'denied','ad_personalization':'denied'});",
            "gtag('config','G-ABC123XYZ9');",
            "<script async src=\"https://www.googletagmanager.com/gtag/js?id=G-ABC123XYZ9\"");
        cut.FindAll("script").Count.ShouldBe(2);
    }

    [Fact]
    public void Marketing_consent_alone_loads_nothing_while_ads_signals_are_off()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(null, Features.Marketing);
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing])));

        // Assert
        cut.FindAll("script").ShouldHaveSingleItem("no signal is granted by Marketing alone");
        cut.Markup.ShouldNotContain("googletagmanager.com", StringComparison.Ordinal);
    }

    [Fact]
    public void With_ads_signals_on_marketing_consent_grants_the_three_ads_signals_and_loads_the_script()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(options => options.AdvertisingSignals = true, Features.Marketing);
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Marketing])));

        // Assert
        cut.Markup.ShouldContain("gtag('consent','update',{'ad_storage':'granted','analytics_storage':'denied','ad_user_data':'granted','ad_personalization':'granted'});", StringComparison.Ordinal);
        cut.Markup.ShouldContain("https://www.googletagmanager.com/gtag/js?id=G-ABC123XYZ9", StringComparison.Ordinal);
    }

    [Fact]
    public void The_wait_for_update_is_configurable_and_written_in_milliseconds()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(options => options.WaitForUpdate = TimeSpan.FromSeconds(2));
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Markup.ShouldContain("'wait_for_update':2000", StringComparison.Ordinal);
    }

    [Fact]
    public void Region_defaults_are_written_after_the_global_default_and_before_any_update()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(options => options.RegionDefaults.Add(new GoogleRegionDefault(["US", "CA-QC"], GoogleConsentSignals.AnalyticsStorage)), Features.Analytics);
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics])));

        // Assert
        cut.Markup.ShouldContainInOrder(
            "gtag('consent','default',{'ad_storage':'denied','analytics_storage':'denied','ad_user_data':'denied','ad_personalization':'denied','wait_for_update':500});",
            "gtag('consent','default',{'ad_storage':'denied','analytics_storage':'granted','ad_user_data':'denied','ad_personalization':'denied','region':['US','CA-QC'],'wait_for_update':500});",
            "gtag('consent','update'");
    }

    [Fact]
    public void The_nonce_is_written_on_both_script_elements()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(null, Features.Analytics);
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters
            .AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics]))
            .Add(component => component.Nonce, "dGhlLW5vbmNl"));

        // Assert
        cut.FindAll("script").ShouldAllSatisfy(script => script.GetAttribute("nonce").ShouldBe("dGhlLW5vbmNl"));
    }

    [Fact]
    public void Without_a_nonce_no_nonce_attribute_is_written()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();
        site.Install(this);

        // Act
        var cut = Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Find("script").HasAttribute("nonce").ShouldBeFalse("the host gave none");
    }

    [Theory]
    [InlineData("x\"><script>alert(1)</script>")]
    [InlineData("short")]
    [InlineData("has space in it")]
    public void A_nonce_that_is_not_base64_is_refused(string nonce)
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();
        site.Install(this);

        // Act
        var render = () => Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Nonce, nonce));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("G-ABC');alert(1);//")]
    [InlineData("G-abc123xyz9")]
    [InlineData("G-XYZ")]
    [InlineData("UA-12345-1")]
    [InlineData("G-QWERTY1234\n")]
    [InlineData("</script><script>x")]
    public void An_ID_that_could_inject_script_is_refused_when_registering_and_the_message_does_not_repeat_it(string id)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(id);
        var services = new ServiceCollection();

        // Act
        var register = () => services.AddGoogleTag(options => options.MeasurementId = id);

        // Assert
        var failure = register.ShouldThrow<ArgumentException>();
        failure.Message.ShouldNotContain(id.Trim(), StringComparison.Ordinal);
        failure.ParamName.ShouldBe("configure");
    }

    [Fact]
    public void An_invalid_ID_set_after_registration_is_refused_when_rendering()
    {
        // Arrange
        using var site = ConsentSite.Create();
        site.Install(this);
        Services.AddSingleton(Options.Create(new GoogleTagOptions { MeasurementId = "G-X');alert(1);//" }));

        // Act
        var render = () => Render<GoogleTag>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        var failure = render.ShouldThrow<InvalidOperationException>();
        failure.Message.ShouldNotContain("alert", StringComparison.Ordinal);
    }

    [Fact]
    public void A_wait_for_update_outside_the_range_is_refused()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var register = () => services.AddGoogleTag(options =>
        {
            options.MeasurementId = Id;
            options.WaitForUpdate = TimeSpan.FromMinutes(1);
        });

        // Assert
        register.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_null_region_default_is_refused()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var register = () => services.AddGoogleTag(options => options.RegionDefaults.Add(null!));

        // Assert
        register.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("us")]
    [InlineData("US'];alert(1);//")]
    [InlineData("USA")]
    public void A_region_code_that_could_inject_script_is_refused(string region)
    {
        // Act
        var create = () => new GoogleRegionDefault([region], GoogleConsentSignals.None);

        // Assert
        var failure = create.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe("regions");
    }

    [Fact]
    public void A_region_default_needs_a_region()
    {
        // Act
        var create = () => new GoogleRegionDefault([], GoogleConsentSignals.None);

        // Assert
        var failure = create.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe("regions");
    }

    [Fact]
    public void A_region_default_with_an_undefined_signal_is_refused()
    {
        // Act
        var create = () => new GoogleRegionDefault(["US"], (GoogleConsentSignals)64);

        // Assert
        var failure = create.ShouldThrow<ArgumentOutOfRangeException>();
        failure.ParamName.ShouldBe("granted");
    }

    [Fact]
    public void The_tag_refuses_to_render_without_an_HTTP_context()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();
        site.Install(this);

        // Act
        var render = () => Render<GoogleTag>();

        // Assert
        render.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void An_active_tag_declares_google_analytics_outside_the_eu_and_brazil_in_the_catalog()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();

        // Act
        var declaration = site.Catalog.Declarations.ShouldHaveSingleItem(item => item.Feature == "GoogleTag");

        // Assert
        declaration.Category.ShouldBe(ConsentCategory.Analytics);
        declaration.RequiresConsent.ShouldBeTrue("analytics needs consent");
        var processor = declaration.Processor.ShouldNotBeNull();
        processor.Name.ShouldBe("Google LLC");
        processor.Region.ShouldContain("outside the EU and Brazil", StringComparison.Ordinal);
        processor.SelfHosted.ShouldBeFalse("Google runs it");
        declaration.Cookies.Select(cookie => cookie.Name).ShouldBeEquivalentTo("_ga", "_ga_");
        site.Catalog.CategoriesRequiringConsent.ShouldBeEquivalentTo(ConsentCategory.Analytics);
    }

    [Fact]
    public void Ads_signals_add_a_marketing_declaration_of_the_same_feature()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(options => options.AdvertisingSignals = true);

        // Act
        var declarations = site.Catalog.Declarations.Where(item => item.Feature == "GoogleTag").ToArray();

        // Assert
        declarations.Select(item => item.Category).ShouldBeEquivalentTo(ConsentCategory.Analytics, ConsentCategory.Marketing);
        site.Catalog.CategoriesRequiringConsent.ShouldBeEquivalentTo(ConsentCategory.Analytics, ConsentCategory.Marketing);
    }

    [Fact]
    public void An_inactive_tag_declares_nothing_so_no_banner_is_asked_for()
    {
        // Arrange
        using var site = ConsentSite.Create(register: services => services.AddGoogleTag(_ => { }));

        // Act
        var declared = site.Catalog.Declarations.Where(item => item.Feature == "GoogleTag").ToArray();

        // Assert
        declared.ShouldBeEmpty("an unconfigured tag does nothing to declare");
        site.Catalog.RequiresConsent.ShouldBeFalse("the banner derives from the catalog");
    }

    [Fact]
    public void Registering_the_tag_twice_declares_it_once()
    {
        // Arrange
        using var site = ConsentSite.Create(register: services =>
        {
            services.AddGoogleTag(options => options.MeasurementId = Id);
            services.AddGoogleTag(options => options.MeasurementId = Id);
        });

        // Act
        var declared = site.Catalog.Declarations.Where(item => item.Feature == "GoogleTag").ToArray();

        // Assert
        declared.ShouldHaveSingleItem();
    }

    [Fact]
    public void Registering_needs_services_and_a_configuration_action()
    {
        // Act
        var withoutServices = () => TagServiceCollectionExtensions.AddGoogleTag(null!, _ => { });
        var withoutAction = () => new ServiceCollection().AddGoogleTag(null!);

        // Assert
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        withoutAction.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configure");
    }
}
