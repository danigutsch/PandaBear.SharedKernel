using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.GitHubApp;

/// <summary>Reads and checks the private key of a GitHub App without ever repeating its text.</summary>
internal static class GitHubAppKey
{
    /// <summary>The largest key file that is read.</summary>
    public const int MaxFileBytes = 16 * 1024;
    private const int MinimumBits = 2048;

    /// <summary>Reads a key file that is no larger than <see cref="MaxFileBytes"/>.</summary>
    /// <exception cref="GitHubAppException">The file is missing, too large, or cannot be read.</exception>
    public static string ReadFile(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            throw new GitHubAppException($"The private key file '{path}' does not exist.") { Failure = GitHubAppFailure.Credentials };
        }

        return file.Length <= MaxFileBytes
            ? Read(path, "private key file")
            : throw new GitHubAppException($"The private key file '{path}' is larger than {MaxFileBytes} bytes.") { Failure = GitHubAppFailure.Credentials };
    }

    /// <summary>Reads a credential file whose size the caller bounded.</summary>
    /// <exception cref="GitHubAppException">Access to the file is denied.</exception>
    public static string Read(string path, string what)
    {
        try
        {
            return BoundedReader.ReadAllText(path, BoundedReader.TextFileLimit);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new GitHubAppException($"The {what} '{path}' cannot be read: access is denied.", exception) { Failure = GitHubAppFailure.Credentials };
        }
    }

    /// <summary>Parses a PEM private key and proves that it can sign.</summary>
    /// <exception cref="GitHubAppException">The text is not an unencrypted RSA private key of at least 2048 bits.</exception>
    public static RSA Parse(string pem)
    {
        var key = RSA.Create();
        if (TryImport(key, pem))
        {
            return key;
        }

        key.Dispose();
        throw new GitHubAppException("The private key is not an unencrypted RSA private key of at least 2048 bits in PEM format.") { Failure = GitHubAppFailure.Credentials };
    }

    private static bool TryImport(RSA key, string pem)
    {
        try
        {
            key.ImportFromPem(pem);
            _ = key.SignData([0], HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return key.KeySize >= MinimumBits;
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
