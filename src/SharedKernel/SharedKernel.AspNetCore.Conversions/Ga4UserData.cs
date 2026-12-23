using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The <c>user_data</c> object of a Measurement Protocol request: the visitor's hashed e-mail address and phone number, which Google
/// uses for advertising features. It is sent only when the visitor consented to <c>Marketing</c>.
/// </summary>
internal sealed class Ga4UserData
{
    /// <summary>Gets the SHA-256 hashes of the visitor's e-mail addresses, or <see langword="null"/>.</summary>
    [JsonPropertyName("sha256_email_address")]
    public IReadOnlyList<string>? Email { get; init; }

    /// <summary>Gets the SHA-256 hashes of the visitor's phone numbers, or <see langword="null"/>.</summary>
    [JsonPropertyName("sha256_phone_number")]
    public IReadOnlyList<string>? Phone { get; init; }

    /// <summary>Creates the user data of the hashes that are present.</summary>
    /// <param name="email">The hash of the e-mail address in Google's form, or <see langword="null"/>.</param>
    /// <param name="phone">The hash of the phone number in Google's form, or <see langword="null"/>.</param>
    /// <returns>The user data, or <see langword="null"/> when there is neither hash.</returns>
    public static Ga4UserData? Of(string? email, string? phone) =>
        email is null && phone is null
            ? null
            : new Ga4UserData { Email = email is null ? null : [email], Phone = phone is null ? null : [phone] };

    /// <summary>Gets the type name only, never the hashes.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(Ga4UserData);
}
