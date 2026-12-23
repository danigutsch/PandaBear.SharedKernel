using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Normalises and hashes the visitor data that targets match on; the plain value goes no further than these methods.</summary>
internal static class UserDataHash
{
    /// <summary>Hashes an e-mail address the way Meta documents: SHA-256 of the trimmed, lower-case address, as lower-case hexadecimal.</summary>
    /// <param name="email">The address.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="email"/> is blank.</exception>
    public static string Email(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        return Sha256(email.Trim().ToLowerInvariant());
    }

    /// <summary>
    /// Hashes an e-mail address the way Google documents for user-provided data: SHA-256, as lower-case hexadecimal, of the lower-case
    /// address without white space and, for <c>gmail.com</c> and <c>googlemail.com</c>, without the dots before the <c>@</c>.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="email"/> is blank.</exception>
    public static string GoogleEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var address = string.Concat(email.Where(static character => !char.IsWhiteSpace(character))).ToLowerInvariant();
        var at = address.LastIndexOf('@', StringComparison.Ordinal);
        if (at >= 0 && address[(at + 1)..] is "gmail.com" or "googlemail.com")
        {
            address = address[..at].Replace(".", string.Empty, StringComparison.Ordinal) + address[at..];
        }

        return Sha256(address);
    }

    /// <summary>Hashes a phone number: SHA-256 of its digits only, as lower-case hexadecimal.</summary>
    /// <param name="phone">The number, with its country code.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="phone"/> has no digit.</exception>
    public static string Phone(string phone) => Sha256(Digits(phone));

    /// <summary>
    /// Hashes a phone number the way Google documents for user-provided data: SHA-256, as lower-case hexadecimal, of <c>+</c> and its
    /// digits, which is the E.164 form when the number has its country code.
    /// </summary>
    /// <param name="phone">The number, with its country code.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="phone"/> has no digit.</exception>
    public static string GooglePhone(string phone) => Sha256("+" + Digits(phone));

    private static string Digits(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0)
        {
            throw new ArgumentException("The phone number has no digit.", nameof(phone));
        }

        return digits;
    }

    private static string Sha256(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
