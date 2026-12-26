using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>Source-generated metadata for the requests of <see cref="NetSecurityFirewall"/>, whose names the bridge reads as they are.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NetSecurityRequest))]
internal sealed partial class NetSecurityJsonContext : JsonSerializerContext;
