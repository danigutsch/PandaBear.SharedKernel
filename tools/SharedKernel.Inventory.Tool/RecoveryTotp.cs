using System.Globalization;
using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>The six-digit, SHA-1, thirty-second time-based one-time password of RFC 6238, which is what an enrolled authenticator application produces.</summary>
internal static class RecoveryTotp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Gets the length of a time step in seconds.</summary>
    internal const int StepSeconds = 30;

    /// <summary>Returns whether a value is a base32 secret of 16 to 128 characters, as an authenticator application shows it.</summary>
    internal static bool IsSecret(string value) => value.Length is >= 16 and <= 128 && value.ToUpperInvariant().All(static c => Alphabet.Contains(c, StringComparison.Ordinal));

    /// <summary>Computes the code of the time step that contains a moment.</summary>
    /// <param name="secret">The base32 secret; <see cref="IsSecret"/> must hold.</param>
    /// <param name="at">The moment.</param>
    internal static string Code(string secret, DateTimeOffset at)
    {
        var key = Decode(secret.ToUpperInvariant());
        var counter = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, at.ToUnixTimeSeconds() / StepSeconds);
        var digest = CryptographicOperations.HmacData(HashAlgorithmName.SHA1, key, counter);
        var offset = digest[^1] & 15;
        var number = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(digest.AsSpan(offset, 4)) & 0x7fffffff;
        return (number % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>Returns how long to wait until the next time step has begun, so that a code is never one that an earlier run already spent.</summary>
    internal static TimeSpan UntilFreshStep(DateTimeOffset now)
        => TimeSpan.FromSeconds(StepSeconds - (now.ToUnixTimeMilliseconds() % (StepSeconds * 1000L)) / 1000d + 0.1);

    private static byte[] Decode(string secret)
    {
        var bytes = new List<byte>(secret.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in secret)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xff));
                buffer &= (1 << bits) - 1;
            }
        }

        return [.. bytes];
    }
}
