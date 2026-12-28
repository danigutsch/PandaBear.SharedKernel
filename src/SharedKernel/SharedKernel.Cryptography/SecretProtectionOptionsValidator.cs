using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography;

/// <summary>Rejects a key ring with an invalid or repeated key id, a key that is not 32 bytes as Base64, or a current key id that names no key, and then protects and unprotects a probe with every key.</summary>
/// <param name="roundTrips">The round-trip check, which a test replaces to make it fail.</param>
internal sealed class SecretProtectionOptionsValidator(Func<SecretKeyRing, bool> roundTrips) : IValidateOptions<SecretProtectionOptions>
{
    /// <summary>The failure of a ring whose keys decode but do not return the probe.</summary>
    public const string RoundTripFailure = "The key ring failed the AES-256-GCM round-trip check.";

    /// <summary>Creates the validator with the AES-256-GCM round-trip check.</summary>
    public SecretProtectionOptionsValidator()
        : this(SecretProtector.RoundTrips)
    {
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SecretProtectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        using var ring = SecretKeyRing.TryCreate(options, out var failure);
        if (ring is null)
        {
            return ValidateOptionsResult.Fail(failure);
        }

        return roundTrips(ring) ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(RoundTripFailure);
    }
}
