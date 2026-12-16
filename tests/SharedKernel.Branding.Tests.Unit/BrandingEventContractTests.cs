using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the Branding event keeps its stable name and wire shape.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.EventContractCapability)]
public sealed class BrandingEventContractTests
{
    private static readonly JsonSerializerOptions ConsumerOptions = new()
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(
            BrandingEventJson.TypeInfoResolver, new DefaultJsonTypeInfoResolver()),
    };

    [Fact]
    public void Event_keeps_its_type_and_version()
    {
        // Arrange & Act
        var identity = (BrandingSettingsChangedIntegrationEvent.EventType, BrandingSettingsChangedIntegrationEvent.EventVersion);

        // Assert
        identity.ShouldBe(("branding.settings.changed", 1));
    }

    [Fact]
    public void JSON_omits_the_logo_fields_when_there_is_no_logo()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1);

        // Act
        var json = BrandingEventJson.Serialize(incoming);

        // Assert
        json.ShouldNotContain("logosha256", StringComparison.OrdinalIgnoreCase);
        json.ShouldContain("sourcerevision", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void JSON_round_trips_the_logo_bytes()
    {
        // Arrange
        var logo = BrandingEventFactory.Logo(9);
        var incoming = BrandingEventFactory.Event(4, logo: logo);

        // Act
        var json = BrandingEventJson.Serialize(incoming);
        var restored = BrandingEventJson.Deserialize(json);

        // Assert
        restored.ShouldNotBeNull();
        restored.LogoContent!.Value.ToArray().ShouldBe(logo.Content.ToArray());
        restored.LogoSha256.ShouldBe(logo.Sha256);
    }

    [Fact]
    public void EnsurePayloadFits_refuses_an_oversized_payload()
    {
        // Arrange
        var payload = new string('x', BrandingEventLimits.MaxPayloadBytes + 1);

        // Act
        Action act = () => BrandingEventLimits.EnsurePayloadFits(payload);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void Consumer_resolver_chain_serializes_the_event_with_the_published_resolver()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(2);
        // Act
        var json = JsonSerializer.Serialize(incoming, ConsumerOptions);

        // Assert
        json.ShouldBe(BrandingEventJson.Serialize(incoming));
    }

    [Fact]
    public void Published_type_info_describes_the_type_info_of_the_event()
    {
        // Arrange & Act
        var typeInfo = BrandingEventJson.TypeInfo;

        // Assert
        typeInfo.Type.ShouldBe(typeof(BrandingSettingsChangedIntegrationEvent));
    }
}
