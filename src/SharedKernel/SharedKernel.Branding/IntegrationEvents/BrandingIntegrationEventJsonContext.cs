using System.Text.Json.Serialization;

namespace SharedKernel.Branding.IntegrationEvents;

/// <summary>Source-generated JSON metadata of the Branding integration event.</summary>
[JsonSerializable(typeof(BrandingSettingsChangedIntegrationEvent))]
internal sealed partial class BrandingIntegrationEventJsonContext : JsonSerializerContext;
