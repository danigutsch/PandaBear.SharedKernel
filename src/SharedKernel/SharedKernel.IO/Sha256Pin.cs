namespace SharedKernel.IO;

/// <summary>Parses a pinned SHA-256 digest written as 64 hexadecimal digits in either case.</summary>
internal static class Sha256Pin
{
    /// <summary>Returns the 32 digest bytes.</summary>
    /// <exception cref="ArgumentException"><paramref name="sha256"/> is not 64 hexadecimal digits.</exception>
    public static byte[] Parse(string sha256) =>
        sha256 is { Length: 64 } && sha256.All(char.IsAsciiHexDigit)
            ? Convert.FromHexString(sha256)
            : throw new ArgumentException("The pin must be a SHA-256 value of 64 hexadecimal digits.", nameof(sha256));
}
