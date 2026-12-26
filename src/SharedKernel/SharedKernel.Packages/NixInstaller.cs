using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>Installs the pinned upstream release. A failure is an <see cref="InvalidOperationException"/> or an <see cref="IOException"/>.</summary>
/// <param name="nix">The declaration.</param>
/// <param name="host">The programs, directories, and downloads of the host.</param>
/// <param name="system">The system files.</param>
/// <param name="site">The system configuration, which the installation keeps.</param>
internal sealed class NixInstaller(NixDaemonDeclaration nix, PackageSetupHost host, NixSystem system, NixSite site)
{
    /// <summary>Unpacks the archive after it passed its pin, and runs its installer after that passed its own.</summary>
    /// <exception cref="InvalidOperationException">A pin does not match, or a program fails.</exception>
    public async Task Install(CancellationToken cancellationToken)
    {
        var archive = await ReadArchive(cancellationToken).ConfigureAwait(false);
        var scratch = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            var path = Path.Combine(scratch.FullName, nix.ArchiveName);
            await File.WriteAllBytesAsync(path, archive, cancellationToken).ConfigureAwait(false);
            await Unpack(path, scratch.FullName, cancellationToken).ConfigureAwait(false);
            var installer = RepositoryPath.Parse(nix.Distribution + "/install").ResolveUnder(scratch.FullName);
            await VerifyInstaller(installer, cancellationToken).ConfigureAwait(false);
            await site.WithLock(
                async () => await site.Install(async arguments => await Launch([installer, "--daemon", "--yes", .. arguments], cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private async Task<byte[]> ReadArchive(CancellationToken cancellationToken)
    {
        if (nix.ArchiveDirectory is { } directory)
        {
            var path = RepositoryPath.Parse($"{directory}/{nix.ArchiveName}");
            if (File.Exists(path.ResolveUnder(host.RepositoryRoot)))
            {
                try
                {
                    return await PinnedAsset.ReadFile(host.RepositoryRoot, path, nix.ArchiveSha256, PinnedAsset.MaxBytes, cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidDataException exception)
                {
                    throw new InvalidOperationException($"{path}: {exception.Message}", exception);
                }
            }
        }

        var content = await PinnedAsset.Fetch(host.CreateClient, nix.ArchiveUrl, nix.ArchiveSha256, PinnedAsset.MaxBytes, cancellationToken).ConfigureAwait(false);
        return content.IsSuccess ? content.Value : throw new InvalidOperationException(content.ErrorDetails!.Detail);
    }

    private async Task Unpack(string archive, string directory, CancellationToken cancellationToken)
    {
        // WHY: ExternalArchive refuses links that leave the tree, which a Nix store has. The archive passed its pin, and tar runs as the account.
        var start = system.Describe("/usr/bin/tar", ["--extract", "--xz", "--no-same-owner", "--file=" + archive, "--directory=" + directory]);
        var (_, failure) = await PackageReaderSupport.Run(host.Installer, start, "tar", cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            throw new InvalidOperationException(failure);
        }
    }

    private async Task VerifyInstaller(string installer, CancellationToken cancellationToken)
    {
        var content = File.OpenRead(installer);
        await using (content.ConfigureAwait(false))
        {
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(content, cancellationToken).ConfigureAwait(false));
            if (!digest.Equals(nix.InstallerSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The installer in the Nix archive does not match installerSha256.");
            }
        }
    }

    private async Task Launch(string[] arguments, CancellationToken cancellationToken)
    {
        // WHY: The installer runs as the account, starts sudo itself, and reports its progress on the terminal.
        var start = system.Describe("/bin/sh", arguments);
        start.RedirectStandardInput = false;
        start.RedirectStandardOutput = false;
        start.RedirectStandardError = false;
        var run = await host.Installer.Run(start, null, cancellationToken).ConfigureAwait(false);
        if (run.ExitCode != 0)
        {
            throw new InvalidOperationException($"The Nix installer failed with exit code {run.ExitCode}. Read its output before you try again.");
        }
    }
}
