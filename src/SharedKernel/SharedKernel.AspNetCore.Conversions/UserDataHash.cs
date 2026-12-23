using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Normalises and hashes the visitor data that targets match on; the plain value goes no further than these methods.</summary>
internal static class UserDataHash
{
    /// <summary>Hashes an e-mail address: SHA-256 of the trimmed, lower-case address, as lower-case hexadecimal.</summary>
    /// <param name="email">The address.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="email"/> is blank.</exception>
    public static string Email(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        return Sha256(email.Trim().ToLowerInvariant());
    }

    /// <summary>Hashes a phone number: SHA-256 of its digits only, as lower-case hexadecimal.</summary>
    /// <param name="phone">The number, with its country code.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="phone"/> has no digit.</exception>
    public static string Phone(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0)
        {
            throw new ArgumentException("The phone number has no digit.", nameof(phone));
        }

        return Sha256(digits);
    }

    private static string Sha256(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
