using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>Validates a move against the encrypted format and both effective creation rules.</summary>
internal static class CiphertextMovePolicy
{
    /// <summary>Validates a repository path and returns its SOPS format, or null for standalone age.</summary>
    /// <exception cref="InvalidOperationException">The path is invalid or has no supported encrypted format.</exception>
    public static SopsFormat? Format(string path)
    {
        if (path.Length > EncryptedFilePath.MaxLength || !RepositoryPath.IsValid(path) || path.Any(char.IsControl)
            || path.Split('/').Any(static part => part.Equals(".git", StringComparison.OrdinalIgnoreCase)
                || (OperatingSystem.IsWindows() && (part[^1] is ' ' or '.' || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))))
        {
            throw new InvalidOperationException("Use an encrypted file path inside the repository, outside Git metadata.");
        }

        if (path.EndsWith(".age", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parsed = EncryptedFilePath.Create(path);
        return parsed.IsSuccess && parsed.Value.Format is { } format
            ? format
            : throw new InvalidOperationException("Choose a standalone .age file or a SOPS JSON or YAML file.");
    }

    private static async Task<SopsFileRecipients?> ReadFile(MoveDirectory directory, string name, SopsFormat? format, CancellationToken token)
    {
        using var stream = directory.OpenFile(name);
        if (format is null)
        {
            // WHY: A standalone age envelope has no comparable public recipient labels. Identify only its header.
            byte[] header = new byte[36];
            int length = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, token).ConfigureAwait(false);
            if (header.AsSpan(0, length).StartsWith("age-encryption.org/v1\n"u8)
                || header.AsSpan(0, length).StartsWith("-----BEGIN AGE ENCRYPTED FILE-----\n"u8)
                || header.AsSpan(0, length).StartsWith("-----BEGIN AGE ENCRYPTED FILE-----\r\n"u8))
            {
                return null;
            }

            throw new InvalidOperationException("The selected file has no recognized age envelope header.");
        }

        var content = await BoundedReader.ReadToEnd(stream, SopsFileLimits.MaxBytes, token).ConfigureAwait(false);
        if (content is not null)
        {
            var holders = SopsMetadataReader.Read(Encoding.UTF8.GetString(content), format.Value);
            if (holders.IsSuccess)
            {
                return holders.Value;
            }
        }

        throw new InvalidOperationException("The selected file has no readable SOPS metadata within the size limit.");
    }

    /// <summary>Checks that the captured ciphertext keeps the same protection at its requested destination.</summary>
    /// <exception cref="InvalidOperationException">The ciphertext or the effective rules prevent the move.</exception>
    public static async Task Check(string root, string source, string destination, MoveDirectory directory, string name, SopsFormat? format, CancellationToken token)
    {
        var holders = await ReadFile(directory, name, format, token).ConfigureAwait(false);
        var rules = await SecretsConfigurationFile.ReadOptional(root, token).ConfigureAwait(false);
        var original = rules?.FirstMatchPath(source);
        var target = rules?.FirstMatchPath(destination);
        if (holders is null)
        {
            if (original is not null || target is not null)
            {
                throw new InvalidOperationException("Both standalone age paths must be outside every SOPS creation rule.");
            }
        }
        else if (original is null || target is null || original.MinimumRecipients != target.MinimumRecipients
            || !original.Recipients.Equals(target.Recipients) || !RecipientVerification.Compare(holders, original).IsExact)
        {
            throw new InvalidOperationException("The SOPS file must match its current rule and keep the same recipients and minimum at its destination.");
        }
    }
}
