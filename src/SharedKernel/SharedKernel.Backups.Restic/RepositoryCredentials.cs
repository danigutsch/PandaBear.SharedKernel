using System.Runtime.Versioning;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>The address, the account, and the passwords of one restic repository. They reach restic only as variables.</summary>
/// <param name="Repository">The HTTPS address.</param>
/// <param name="Password">The password of the repository.</param>
/// <param name="Account">The account on the REST server, or <see langword="null"/>.</param>
/// <param name="AccountPassword">The password of the account, or <see langword="null"/>.</param>
internal sealed record RepositoryCredentials(Uri Repository, string Password, string? Account, string? AccountPassword)
{
    private const string AddressScheme = "rest:";
    private const string RepositoryVariable = "RESTIC_REPOSITORY";
    private const string PasswordVariable = "RESTIC_PASSWORD";
    private const string AccountVariable = "RESTIC_REST_USERNAME";
    private const string AccountPasswordVariable = "RESTIC_REST_PASSWORD";
    private const int MaxBytes = 16 * 1024;

    private static readonly string[] Names = [RepositoryVariable, PasswordVariable, AccountVariable, AccountPasswordVariable];

    /// <summary>Gets the variables that restic reads.</summary>
    public IEnumerable<KeyValuePair<string, string>> Variables
    {
        get
        {
            yield return new(RepositoryVariable, AddressScheme + Repository.AbsoluteUri);
            yield return new(PasswordVariable, Password);
            if (Account is not null)
            {
                yield return new(AccountVariable, Account);
            }

            if (AccountPassword is not null)
            {
                yield return new(AccountPasswordVariable, AccountPassword);
            }
        }
    }

    /// <summary>Reads the variables of a file of mode 0600 that belongs to the account.</summary>
    /// <param name="path">The file. A link is not followed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The mode or the content of the file is not valid. The message holds nothing of the content.</exception>
    /// <exception cref="IOException">The file cannot be read, or it does not belong to the account.</exception>
    [SupportedOSPlatform("linux")]
    public static async Task<RepositoryCredentials> Read(string path, CancellationToken cancellationToken)
    {
        // WHY: The mode is checked first only for a better message; the open file is what counts.
        const UnixFileMode required = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        if (UnixFileStatus.ReadPath(path).Mode != required)
        {
            throw new InvalidOperationException($"{path} must be a file with mode 0600.");
        }

        using var stream = new FileStream(LinuxRegularFile.OpenRead(path, requireOwnerOnly: true), FileAccess.Read);
        return await Read(stream, path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the variables of an open file.</summary>
    /// <param name="stream">The file, whose access was checked.</param>
    /// <param name="path">The path for messages.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The content is not valid. The message holds nothing of it.</exception>
    public static async Task<RepositoryCredentials> Read(Stream stream, string path, CancellationToken cancellationToken)
    {
        var content = await BoundedReader.ReadToEnd(stream, MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"{path} is larger than 16 KiB.");
        try
        {
            return Parse(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content))
                ?? throw new InvalidOperationException($"{path} must set RESTIC_REPOSITORY to rest: and an HTTPS address without user information, and RESTIC_PASSWORD, and besides them only RESTIC_REST_USERNAME and RESTIC_REST_PASSWORD, each once.");
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidOperationException($"{path} is not UTF-8 text.");
        }
    }

    /// <summary>Returns the credentials of <c>NAME=value</c> lines, or <see langword="null"/> when they are not valid.</summary>
    public static RepositoryCredentials? Parse(string text)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line) || line[0] == '#')
            {
                continue;
            }

            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator < 0
                || separator == line.Length - 1
                || line.Any(char.IsControl)
                || !Names.Contains(line[..separator], StringComparer.Ordinal)
                || !values.TryAdd(line[..separator], line[(separator + 1)..]))
            {
                return null;
            }
        }

        return values.TryGetValue(PasswordVariable, out var password)
            && values.TryGetValue(RepositoryVariable, out var address)
            && address.StartsWith(AddressScheme, StringComparison.Ordinal)
            && BackupRules.Endpoint(address[AddressScheme.Length..]) is { } endpoint
                ? new RepositoryCredentials(endpoint, password, values.GetValueOrDefault(AccountVariable), values.GetValueOrDefault(AccountPasswordVariable))
                : null;
    }

    /// <summary>Returns the lines of a credential file. The caller clears the array.</summary>
    public byte[] Encode()
    {
        // WHY: The array is filled in place, so there is no copy with all lines that nobody clears.
        var content = new byte[Variables.Sum(static variable => Encoding.UTF8.GetByteCount(variable.Key) + Encoding.UTF8.GetByteCount(variable.Value) + 2)];
        var length = 0;
        foreach (var (name, value) in Variables)
        {
            length += Encoding.UTF8.GetBytes(name, content.AsSpan(length));
            content[length++] = (byte)'=';
            length += Encoding.UTF8.GetBytes(value, content.AsSpan(length));
            content[length++] = (byte)'\n';
        }

        return content;
    }

    /// <summary>Returns nothing of the credentials, so that no message can repeat them.</summary>
    public override string ToString() => nameof(RepositoryCredentials);
}
