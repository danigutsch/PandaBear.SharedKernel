using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.Integrity;

/// <summary>
/// The keys that a deployment configured to sign artifacts: one that signs new artifacts and verifies, and any number that
/// only verify, so a deployment can rotate its key and still verify artifacts signed with the previous one.
/// </summary>
public sealed class HmacKeyRing
{
    private readonly Dictionary<string, HmacSigningKey> keys;

    private HmacKeyRing(HmacSigningKey current, Dictionary<string, HmacSigningKey> keys)
    {
        Current = current;
        this.keys = keys;
    }

    /// <summary>Gets the key that signs new artifacts.</summary>
    public HmacSigningKey Current
    {
        get;
    }

    /// <summary>Creates the ring. Every key identifier must be distinct.</summary>
    /// <param name="current">The key that signs new artifacts.</param>
    /// <param name="verificationOnly">Keys that only verify artifacts signed earlier.</param>
    /// <param name="ring">The ring when the identifiers are distinct; otherwise <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the ring was created; <see langword="false" /> for a repeated identifier or a missing key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="current" /> or <paramref name="verificationOnly" /> is <see langword="null" />.</exception>
    public static bool TryCreate(
        HmacSigningKey current,
        IEnumerable<HmacSigningKey> verificationOnly,
        [NotNullWhen(true)] out HmacKeyRing? ring)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(verificationOnly);

        var keys = new Dictionary<string, HmacSigningKey>(StringComparer.Ordinal)
        {
            [current.KeyId] = current,
        };
        foreach (var key in verificationOnly)
        {
            if (key is null || !keys.TryAdd(key.KeyId, key))
            {
                ring = null;
                return false;
            }
        }

        ring = new HmacKeyRing(current, keys);
        return true;
    }

    /// <summary>Returns the key that a signed artifact names, or <see langword="null" /> when the deployment does not hold it.</summary>
    /// <param name="keyId">The key identifier that the artifact states.</param>
    /// <returns>The key, or <see langword="null" />.</returns>
    public HmacSigningKey? Find(string? keyId) => keyId is not null && keys.TryGetValue(keyId, out var key) ? key : null;

    /// <summary>Returns the number of keys and the current key identifier, never key material.</summary>
    /// <returns>The redacted text.</returns>
    public override string ToString() => $"{nameof(HmacKeyRing)} {keys.Count} keys, current {Current.KeyId} [redacted]";
}
