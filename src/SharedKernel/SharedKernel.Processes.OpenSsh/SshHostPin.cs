using System.Globalization;
using System.Net.Sockets;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Processes.OpenSsh;

/// <summary>Validates an endpoint and snapshots the single independently recorded public host key.</summary>
internal static class SshHostPin
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Stages a dedicated known_hosts file in a temporary directory owned by the caller.</summary>
    internal static async Task<Result<DirectoryInfo>> Stage(SshTarget target, CancellationToken cancellationToken)
    {
        if (!ValidEndpoint(target))
        {
            return Invalid("The SSH endpoint or login account is invalid.");
        }

        if (!ValidFiles(target))
        {
            return Invalid("Supply an absolute host pin path and an existing absolute login identity path.");
        }

        DirectoryInfo? temporary = null;
        try
        {
            const int limit = 16 * 1024;
            if (new FileInfo(target.KnownHostsFile).Length is <= 0 or > limit)
            {
                return Invalid("The dedicated SSH host pin file must be nonempty and at most 16 KiB.");
            }

            var bytes = await BoundedReader.ReadFile(target.KnownHostsFile, limit, cancellationToken).ConfigureAwait(false);
            var entry = bytes is null ? null : HostEntry(target, StrictUtf8.GetString(bytes));
            if (entry is null)
            {
                return Invalid("The trust file must pin exactly one Ed25519 host key for the requested endpoint.");
            }

            temporary = Directory.CreateTempSubdirectory("inventory-ssh-");
            await File.WriteAllTextAsync(Path.Combine(temporary.FullName, "known_hosts"), entry + "\n", StrictUtf8, cancellationToken).ConfigureAwait(false);
            var scope = temporary;
            temporary = null;
            return Result.Ok(scope);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return Invalid("The SSH host pin could not be read or staged.");
        }
        finally
        {
            temporary?.Delete(true);
        }
    }

    private static bool ValidEndpoint(SshTarget target) => target.Address is not null && target.Port is >= 1 and <= 65535
        && (target.Address.AddressFamily != AddressFamily.InterNetworkV6 || target.Address.ScopeId == 0)
        && !string.IsNullOrEmpty(target.User) && target.User[0] != '-'
        && target.User.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    private static bool ValidFiles(SshTarget target) => !string.IsNullOrWhiteSpace(target.KnownHostsFile) && !string.IsNullOrWhiteSpace(target.IdentityFile)
        && Path.IsPathFullyQualified(target.KnownHostsFile) && Path.IsPathFullyQualified(target.IdentityFile)
        && File.Exists(target.IdentityFile) && !target.IdentityFile.Any(char.IsControl)
        && !target.IdentityFile.Contains("${", StringComparison.Ordinal);

    private static string? HostEntry(SshTarget target, string text)
    {
        var line = text.TrimEnd('\r', '\n');
        var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var host = target.Port == 22 ? target.Address.ToString() : string.Create(CultureInfo.InvariantCulture, $"[{target.Address}]:{target.Port}");
        if (line.AsSpan().ContainsAny('\r', '\n') || fields.Length < 3 || fields[0] != host || fields[1] != "ssh-ed25519")
        {
            return null;
        }

        var key = AgeRecipient.Create(fields[1] + " " + fields[2]);
        return key.IsSuccess ? host + " " + key.Value.Value : null;
    }

    private static Result<DirectoryInfo> Invalid(string message) => Result.Invalid<DirectoryInfo>(message, "ssh", message);
}
