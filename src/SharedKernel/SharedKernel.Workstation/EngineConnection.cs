using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>One connection as <c>podman system connection list --format json</c> prints it.</summary>
/// <param name="Name">The name.</param>
/// <param name="Uri">The address.</param>
/// <param name="IsDefault">Whether Podman uses it without a selection.</param>
/// <param name="IsWritable">Whether the configuration of the account has it.</param>
/// <param name="Identity">The SSH key, or an empty text.</param>
/// <param name="IsMachine">Whether it belongs to a Podman machine.</param>
/// <param name="Ca">The file of the authority.</param>
/// <param name="Certificate">The file of the client certificate.</param>
/// <param name="PrivateKey">The file of the private key.</param>
internal sealed record EngineConnection(
    [property: JsonPropertyName("Name")] string Name,
    [property: JsonPropertyName("URI")] string Uri,
    [property: JsonPropertyName("Default")] bool IsDefault,
    [property: JsonPropertyName("ReadWrite")] bool IsWritable,
    [property: JsonPropertyName("Identity")] string? Identity = null,
    [property: JsonPropertyName("IsMachine")] bool IsMachine = false,
    [property: JsonPropertyName("TLSCA")] string? Ca = null,
    [property: JsonPropertyName("TLSCert")] string? Certificate = null,
    [property: JsonPropertyName("TLSKey")] string? PrivateKey = null);
