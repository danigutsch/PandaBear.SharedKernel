using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharedKernel.Documentation;

/// <summary>Source-generated JSON metadata for the data ownership catalog, so loading it stays trim and AOT safe.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(DataOwnershipCatalog))]
internal sealed partial class DataOwnershipCatalogJsonContext : JsonSerializerContext
{
}
