using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The declared restic, copied after its digest was checked. Every run starts the copy by its absolute path with a cleared environment, and
/// takes no lock and writes no cache.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class PinnedRestic : IDisposable
{
    private const int MaxProgramBytes = 128 * 1024 * 1024;
    private const int MaxAuthorityBytes = 2 * 1024 * 1024;
    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private readonly PrivateCopy _program;
    private readonly PrivateCopy? _authority;
    private readonly BackupHost _host;

    private PinnedRestic(byte[] program, byte[]? authority, BackupHost host, CancellationToken cancellationToken)
    {
        _host = host;
        _program = PrivateCopy.Create(host.TemporaryDirectory, program, "restic", UnixFileMode.UserRead | UnixFileMode.UserExecute, cancellationToken);
        try
        {
            _authority = authority is null ? null : PrivateCopy.Create(host.TemporaryDirectory, authority, "authorities.pem", UnixFileMode.UserRead, cancellationToken);
        }
        catch
        {
            _program.Dispose();
            throw;
        }
    }

    /// <summary>Checks and copies the declared program and the declared certificate authorities.</summary>
    /// <exception cref="InvalidOperationException">The program does not match the declaration, or a file is too large or empty.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public static async Task<PinnedRestic> Open(ResticDeclaration declaration, BackupHost host, CancellationToken cancellationToken)
    {
        var path = BackupRules.ResolveHome(declaration.Path, host.Home);
        using var stream = new FileStream(LinuxRegularFile.OpenRead(path), FileAccess.Read);
        if ((UnixFileStatus.Read(stream.SafeFileHandle).Mode & AnyExecute) == 0)
        {
            throw new InvalidOperationException($"{path} is not executable.");
        }

        var content = await BoundedReader.ReadToEnd(stream, MaxProgramBytes, cancellationToken).ConfigureAwait(false);
        if (content is null || !Convert.ToHexString(SHA256.HashData(content)).Equals(declaration.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{path} does not have the declared SHA-256.");
        }

        var authority = await ReadAuthority(declaration, host.Home, cancellationToken).ConfigureAwait(false);
        return new PinnedRestic(content, authority, host, cancellationToken);
    }

    /// <summary>Runs restic for a repository.</summary>
    /// <param name="credentials">The restic variables of the repository.</param>
    /// <param name="arguments">The command, which holds no secret.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public async Task<ProcessOutput> Run(RepositoryCredentials credentials, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(_program.Path, ["--no-cache", "--no-lock", .. arguments]) { UseShellExecute = false };
        startInfo.Environment.Clear();
        startInfo.Environment["HOME"] = _host.Home;
        startInfo.Environment["PATH"] = "/usr/bin:/bin";
        foreach (var (name, value) in credentials.Variables)
        {
            startInfo.Environment[name] = value;
        }

        if (_authority is not null)
        {
            startInfo.Environment["RESTIC_CACERT"] = _authority.Path;
        }

        return await _host.Runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _program.Dispose();
        _authority?.Dispose();
    }

    private static async Task<byte[]?> ReadAuthority(ResticDeclaration declaration, string home, CancellationToken cancellationToken)
    {
        if (declaration.CertificateAuthority is null)
        {
            return null;
        }

        // WHY: The certificate bundles of a system are often links.
        var path = FilePaths.ResolveLinks(BackupRules.ResolveHome(declaration.CertificateAuthority, home));
        using var stream = new FileStream(LinuxRegularFile.OpenRead(path), FileAccess.Read);
        var content = await BoundedReader.ReadToEnd(stream, MaxAuthorityBytes, cancellationToken).ConfigureAwait(false);
        return content is { Length: > 0 }
            ? content
            : throw new InvalidOperationException($"{path} is empty or larger than 2 MiB.");
    }
}
