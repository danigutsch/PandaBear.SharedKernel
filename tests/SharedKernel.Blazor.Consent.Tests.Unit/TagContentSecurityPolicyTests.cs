using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the Content Security Policy sources of each combination of active tags.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class TagContentSecurityPolicyTests
{
    private const string GoogleTagManager = "https://www.googletagmanager.com";
    private const string GoogleAnalytics = "https://*.google-analytics.com";
    private const string Google = "https://*.google.com";
    private const string DoubleClick = "https://*.g.doubleclick.net";
    private const string GoogleSyndication = "https://pagead2.googlesyndication.com";
    private const string MetaScripts = "https://connect.facebook.net";
    private const string MetaEvents = "https://www.facebook.com";

    [Fact]
    public void Google_analytics_without_ads_needs_the_tag_manager_script_and_the_analytics_hosts()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag();

        // Act
        var policy = site.Get<TagContentSecurityPolicy>();

        // Assert
        policy.ScriptSources.ShouldBe([GoogleTagManager]);
        policy.ImageSources.ShouldBe([GoogleTagManager, GoogleAnalytics]);
        policy.ConnectSources.ShouldBe([GoogleTagManager, GoogleAnalytics, Google]);
        policy.FrameSources.ShouldBeEmpty("only the ads features open a frame");
    }

    [Fact]
    public void Google_analytics_with_ads_signals_adds_the_advertising_hosts_and_the_frame()
    {
        // Arrange
        using var site = ConsentSite.WithGoogleTag(static options => options.AdvertisingSignals = true);

        // Act
        var policy = site.Get<TagContentSecurityPolicy>();

        // Assert
        policy.ScriptSources.ShouldBe([GoogleTagManager]);
        policy.ImageSources.ShouldBe([GoogleTagManager, GoogleAnalytics, Google, DoubleClick]);
        policy.ConnectSources.ShouldBe([GoogleTagManager, GoogleAnalytics, Google, DoubleClick, GoogleSyndication]);
        policy.FrameSources.ShouldBe([GoogleTagManager]);
    }

    [Fact]
    public void The_meta_pixel_alone_needs_its_script_host_and_the_address_it_sends_events_to()
    {
        // Arrange
        using var site = ConsentSite.WithMetaPixel();

        // Act
        var policy = site.Get<TagContentSecurityPolicy>();

        // Assert
        policy.ScriptSources.ShouldBe([MetaScripts]);
        policy.ImageSources.ShouldBe([MetaEvents]);
        policy.ConnectSources.ShouldBe([MetaEvents]);
        policy.FrameSources.ShouldBeEmpty("the pixel opens no frame");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_tags_list_google_first_then_meta_with_no_source_twice(bool advertisingSignals)
    {
        // Arrange
        using var site = ConsentSite.Create(register: services =>
        {
            services.AddGoogleTag(options =>
            {
                options.MeasurementId = "G-ABC123XYZ9";
                options.AdvertisingSignals = advertisingSignals;
            });
            services.AddMetaPixel(static options => options.PixelId = "1234567890");
        });
        string[] image = advertisingSignals ? [GoogleTagManager, GoogleAnalytics, Google, DoubleClick, MetaEvents] : [GoogleTagManager, GoogleAnalytics, MetaEvents];
        string[] connect = advertisingSignals ? [GoogleTagManager, GoogleAnalytics, Google, DoubleClick, GoogleSyndication, MetaEvents] : [GoogleTagManager, GoogleAnalytics, Google, MetaEvents];
        string[] frame = advertisingSignals ? [GoogleTagManager] : [];

        // Act
        var policy = site.Get<TagContentSecurityPolicy>();

        // Assert
        policy.ScriptSources.ShouldBe([GoogleTagManager, MetaScripts]);
        policy.ImageSources.ShouldBe(image);
        policy.ConnectSources.ShouldBe(connect);
        policy.FrameSources.ShouldBe(frame);
    }

    [Fact]
    public void Tags_without_an_ID_need_no_source_even_with_ads_signals_on()
    {
        // Arrange
        using var site = ConsentSite.Create(register: static services =>
        {
            services.AddGoogleTag(static options => options.AdvertisingSignals = true);
            services.AddMetaPixel(static _ => { });
        });

        // Act
        var policy = site.Get<TagContentSecurityPolicy>();

        // Assert
        policy.ScriptSources.ShouldBeEmpty();
        policy.ImageSources.ShouldBeEmpty();
        policy.ConnectSources.ShouldBeEmpty();
        policy.FrameSources.ShouldBeEmpty();
    }

    [Fact]
    public void Registering_one_tag_is_enough_to_resolve_the_sources_and_they_are_the_same_instance_every_time()
    {
        // Arrange
        using var services = new ServiceCollection().AddMetaPixel(static options => options.PixelId = "1234567890").BuildServiceProvider();

        // Act
        var first = services.GetRequiredService<TagContentSecurityPolicy>();
        var second = services.GetRequiredService<TagContentSecurityPolicy>();

        // Assert
        first.ScriptSources.ShouldBe([MetaScripts]);
        second.ShouldBeSameAs(first);
    }
}
