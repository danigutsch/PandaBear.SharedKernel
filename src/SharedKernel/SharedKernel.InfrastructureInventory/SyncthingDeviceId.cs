using SharedKernel.Encodings;

namespace SharedKernel.InfrastructureInventory;

/// <summary>
/// Checks a native Syncthing device ID: eight dash-separated groups of seven base32 characters that encode the SHA-256 fingerprint of
/// the device certificate, with a Luhn mod 32 check digit after each 13 characters.
/// </summary>
public static class SyncthingDeviceId
{
    private const string Alphabet = Base32.Alphabet;

    /// <summary>Checks the shape, hash padding and check digits of a native device ID.</summary>
    /// <param name="value">The device ID, such as Syncthing prints it.</param>
    /// <returns><see langword="true"/> when the value is a canonical native device ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool IsValid(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length != 63)
        {
            return false;
        }

        var groups = value.Split('-');
        if (groups.Length != 8 || groups.Any(group => group.Length != 7))
        {
            return false;
        }

        var characters = string.Concat(groups);
        return (characters[^2] is 'A' or 'Q') && Enumerable.Range(0, 4)
            .All(index => ValidBlock(characters.AsSpan(index * 14, 14)));
    }

    private static bool ValidBlock(ReadOnlySpan<char> block)
    {
        var sum = 0;
        for (var index = 0; index < 13; index++)
        {
            var digit = Alphabet.IndexOf(block[index], StringComparison.Ordinal);
            if (digit < 0)
            {
                return false;
            }

            var addend = digit * (1 + index % 2);
            sum += addend / 32 + addend % 32;
        }

        return Alphabet[(32 - sum % 32) % 32] == block[13];
    }

    /// <summary>Compares a native device ID and its check digits with a SHA-256 certificate fingerprint.</summary>
    /// <param name="value">The device ID.</param>
    /// <param name="fingerprint">The SHA-256 hash of the device certificate.</param>
    /// <returns><see langword="true"/> when the device ID encodes the fingerprint with valid check digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool MatchesFingerprint(string value, ReadOnlySpan<byte> fingerprint)
    {
        ArgumentNullException.ThrowIfNull(value);

        var digest = Base32.Encode(fingerprint);
        var compact = value.Replace("-", string.Empty, StringComparison.Ordinal);
        if (compact.Length != 56)
        {
            return false;
        }

        for (var index = 0; index < 4; index++)
        {
            var block = compact.AsSpan(index * 14, 14);
            if (!block[..13].SequenceEqual(digest.AsSpan(index * 13, 13)) || !ValidBlock(block))
            {
                return false;
            }
        }

        return true;
    }
}
