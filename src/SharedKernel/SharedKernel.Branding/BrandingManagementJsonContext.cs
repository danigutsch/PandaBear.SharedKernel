using System.Text.Json;
using System.Text.Json.Serialization;
using SharedKernel.HttpClients;

namespace SharedKernel.Branding;

/// <summary>Source-generated JSON serialization context for the Branding management API client.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ContractValidationProblemDto))]
[JsonSerializable(typeof(BrandingSettingsDto))]
[JsonSerializable(typeof(BrandingManagementSettingsDto))]
internal sealed partial class BrandingManagementJsonContext : JsonSerializerContext;
