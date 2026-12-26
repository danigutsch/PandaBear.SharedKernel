using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>One connection as <c>podman system connection list --format json</c> prints it.</summary>
/// <param name="Name">The name.</param>
/// <param name="Uri">The address.</param>
/// <param name="IsDefault">Whether Podman uses it without a selection.</param>
/// <param name="IsWritable">Whether the configuration of the account has it.</param>
/// <param name="Identity">The path of the SSH key, or an empty text.</param>
/// <param name="IsMachine">Whether it belongs to a Podman machine.</param>
internal sealed record EngineConnection(
    [property: JsonPropertyName("Name")] string Name,
    [property: JsonPropertyName("URI")] string? Uri,
    [property: JsonPropertyName("Default")] bool IsDefault,
    [property: JsonPropertyName("ReadWrite")] bool IsWritable,
    [property: JsonPropertyName("Identity")] string? Identity = null,
    [property: JsonPropertyName("IsMachine")] bool IsMachine = false)
{
    /// <summary>Gets the address for a message. A password in it is left out.</summary>
    [JsonIgnore]
    public string ShownUri
    {
        get
        {
            if (Uri is null)
            {
                return "no address";
            }

            var end = Uri.LastIndexOf('@', StringComparison.Ordinal);
            var start = Uri.IndexOf("://", StringComparison.Ordinal) is var scheme and >= 0 ? scheme + 3 : 0;
            var password = end > start ? Uri.IndexOf(':', start, end - start, StringComparison.Ordinal) : -1;
            return password < 0 ? Uri : $"{Uri[..password]}:***{Uri[end..]}";
        }
    }
}
