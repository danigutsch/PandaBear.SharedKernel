using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>A protected value could not be read: it is malformed, truncated or altered, names a key that the key ring does not hold, or was protected for another purpose. The message never says which, and never holds key material or plaintext.</summary>
public sealed class SecretProtectionException : CryptographicException
{
    /// <summary>The message of every refusal.</summary>
    public const string Refusal = "The protected value could not be read.";

    /// <summary>Creates the exception with the message of every refusal.</summary>
    public SecretProtectionException()
        : base(Refusal)
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message, which must not hold key material or plaintext.</param>
    public SecretProtectionException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and a cause.</summary>
    /// <param name="message">The message, which must not hold key material or plaintext.</param>
    /// <param name="innerException">The cause.</param>
    public SecretProtectionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
