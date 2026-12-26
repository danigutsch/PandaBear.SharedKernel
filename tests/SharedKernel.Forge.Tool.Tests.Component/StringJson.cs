using System.Text.Json.Serialization;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Writes a string as JSON text for the queued answers of the forge.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class StringJson : JsonSerializerContext;
