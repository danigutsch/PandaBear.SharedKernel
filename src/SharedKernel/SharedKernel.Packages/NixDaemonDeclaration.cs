using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>The upstream Nix release that a Linux x64 host runs in multi-user daemon mode, from the <c>nix</c> section of the configuration.</summary>
public sealed class NixDaemonDeclaration
{
    /// <summary>The <see cref="StateName"/> of a declaration that names none.</summary>
    public const string DefaultStateName = "sharedkernel";

    /// <summary>Creates the declaration of a validated section.</summary>
    internal NixDaemonDeclaration(NixDocument document)
    {
        Release = document.Release;
        ArchiveSha256 = document.ArchiveSha256;
        InstallerSha256 = document.InstallerSha256;
        ExperimentalFeatures = Array.AsReadOnly(document.ExperimentalFeatures ?? []);
        StateName = document.StateName ?? DefaultStateName;
        ArchiveDirectory = document.ArchiveDirectory;
    }

    /// <summary>Gets the release to install when the host has no Nix. An installed Nix of another release is kept.</summary>
    public string Release { get; }

    /// <summary>Gets the SHA-256 of the release archive, 64 hexadecimal digits.</summary>
    public string ArchiveSha256 { get; }

    /// <summary>Gets the SHA-256 of the <c>install</c> script in the archive, 64 hexadecimal digits.</summary>
    public string InstallerSha256 { get; }

    /// <summary>Gets the experimental features that the system configuration must enable. Other enabled features stay as they are.</summary>
    public IReadOnlyList<string> ExperimentalFeatures { get; }

    /// <summary>
    /// Gets the name in the paths <c>/etc/nix/nix.conf.&lt;name&gt;-before-install</c> and <c>/run/lock/&lt;name&gt;-nix-install</c>. An
    /// interrupted installation is found only under the name that it started with.
    /// </summary>
    public string StateName { get; }

    /// <summary>Gets the directory, relative to the repository root, whose copy of the archive is used instead of a download, or <see langword="null"/>.</summary>
    public string? ArchiveDirectory { get; }

    /// <summary>Gets the name of the release for Linux x64, which is also the top directory of its archive.</summary>
    internal string Distribution => $"nix-{Release}-x86_64-linux";

    /// <summary>Gets the file name of the release archive.</summary>
    internal string ArchiveName => Distribution + ".tar.xz";

    /// <summary>Gets the path of the repository's copy of the archive, or <see langword="null"/> without a declared directory.</summary>
    internal RepositoryPath? LocalArchive => ArchiveDirectory is null ? null : RepositoryPath.Parse($"{ArchiveDirectory}/{ArchiveName}");

    /// <summary>Gets the address of the release archive.</summary>
    internal string ArchiveUrl => $"https://releases.nixos.org/nix/nix-{Release}/{ArchiveName}";
}
