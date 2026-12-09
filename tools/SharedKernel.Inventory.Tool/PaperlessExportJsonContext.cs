using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads heterogeneous native manifest entries one at a time without reflection.</summary>
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class PaperlessExportJsonContext : JsonSerializerContext;
