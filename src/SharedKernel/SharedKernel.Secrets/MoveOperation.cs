using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Moves the existing ciphertext inode after checking its format and both effective creation rules.</summary>
internal static class MoveOperation
{
    /// <summary>Returns the new repository-relative path once publication succeeds.</summary>
    internal static async Task<Result<string>> Run(string root, string source, string destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()))
            {
                return Result.Error<string>("Exclusive file moves are unavailable on this operating system.");
            }

            var format = Format(source);
            if (Format(destination) != format || string.Equals(source, destination, StringComparison.Ordinal))
            {
                return Result.Error<string>("Choose a different path in the same encrypted file format.");
            }

            return await Move(root, source, destination, format, token).ConfigureAwait(false);
        }
        catch (InvalidOperationException error)
        {
            return Result.Error<string>(error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or RegexMatchTimeoutException
            or DllNotFoundException or EntryPointNotFoundException or NotSupportedException)
        {
            return Result.Error<string>("The encrypted file could not be moved. Check the source, destination and exclusive rename support.");
        }
    }

    private static async Task<Result<string>> Move(string root, string source, string destination, SopsFormat? format, CancellationToken token)
    {
        using var from = MoveDirectory.Open(root, source);
        using var to = MoveDirectory.Open(root, destination);
        return await Publish(root, source, destination, from, to, format, token).ConfigureAwait(false);
    }

    private static async Task<Result<string>> Publish(string root, string source, string destination, MoveDirectory from, MoveDirectory to, SopsFormat? format, CancellationToken token)
    {
        string name = Path.GetFileName(source);
        string newName = Path.GetFileName(destination);
        from.RequireSpelling(name);
        if (File.Exists(Path.Join(root, destination)) || Directory.Exists(Path.Join(root, destination)))
        {
            return Result.Error<string>("The destination already exists.");
        }

        // Reject invalid sources and rule changes before displacing anything.
        var recipients = await ReadFile(from, name, format, token).ConfigureAwait(false);
        await CheckRules(root, source, destination, recipients, token).ConfigureAwait(false);
        await from.RenameChecked(source, to, newName, async pending =>
        {
            // Validate the captured file, not just the previously observed source name.
            var captured = await ReadFile(from, pending, format, token).ConfigureAwait(false);
            await CheckRules(root, source, destination, captured, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }).ConfigureAwait(false);
        return Result.Ok(destination);
    }

    private static SopsFormat? Format(string path)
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
            // A standalone age envelope has no comparable public recipient labels. Identify only its header.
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

    private static async Task CheckRules(string root, string source, string destination, SopsFileRecipients? holders, CancellationToken token)
    {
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
