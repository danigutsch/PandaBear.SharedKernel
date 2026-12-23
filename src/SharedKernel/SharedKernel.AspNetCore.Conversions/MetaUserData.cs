using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>The <c>user_data</c> of a server event: hashed e-mail and phone, and the browser identifiers that Meta matches on.</summary>
internal sealed class MetaUserData
{
    /// <summary>Gets the hashed e-mail address.</summary>
    [JsonPropertyName("em")]
    public string[]? Email { get; init; }

    /// <summary>Gets the hashed phone number.</summary>
    [JsonPropertyName("ph")]
    public string[]? Phone { get; init; }

    /// <summary>Gets the visitor's address.</summary>
    [JsonPropertyName("client_ip_address")]
    public string? ClientIpAddress { get; init; }

    /// <summary>Gets the visitor's browser.</summary>
    [JsonPropertyName("client_user_agent")]
    public string? ClientUserAgent { get; init; }

    /// <summary>Gets the value of the <c>_fbp</c> cookie.</summary>
    [JsonPropertyName("fbp")]
    public string? Fbp { get; init; }

    /// <summary>Gets the value of the <c>_fbc</c> cookie.</summary>
    [JsonPropertyName("fbc")]
    public string? Fbc { get; init; }
}
