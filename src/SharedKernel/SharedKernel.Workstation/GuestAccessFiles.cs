using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The files of the host with which it logs in to the guest: its own key and the host key of the guest.</summary>
/// <param name="settings">Where the files are.</param>
/// <param name="home">The home directory.</param>
internal sealed class GuestAccessFiles(GuestAccessSettings settings, string home)
{
    private const string KeyName = "ssh_ed25519";
    private const string PublicSuffix = ".pub";
    private const string RecordName = "known_hosts";

    /// <summary>Gets the way to the private key.</summary>
    public HomeDescent Key { get; } = settings.Descent(home, KeyName);

    /// <summary>Gets the way to the record of the host key.</summary>
    public HomeDescent Record { get; } = settings.Descent(home, RecordName);

    /// <summary>Gets the absolute path of the private key.</summary>
    public string KeyPath => Key.Target.ResolveUnder(Key.Home);

    /// <summary>Gets the absolute path of the record of the host key.</summary>
    public string RecordPath => Record.Target.ResolveUnder(Record.Home);

    /// <summary>Gets the private key for a message.</summary>
    public string KeyDisplayName => $"{settings.Directory}/{KeyName}";

    /// <summary>Gets the record of the host key for a message.</summary>
    public string DisplayName => $"{settings.Directory}/{RecordName}";

    /// <summary>Returns the public key of the host, or <see langword="null"/> when the host has no key yet.</summary>
    /// <exception cref="InvalidOperationException">One of the two files is missing, open to other accounts, or no ed25519 key.</exception>
    /// <exception cref="IOException">A file cannot be read, or a directory on the way is a link.</exception>
    public async Task<string?> PublicKey(CancellationToken cancellationToken)
    {
        var hasKey = HasPrivateKey();
        var file = await HomeWrite.Observe(settings.Descent(home, KeyName + PublicSuffix), cancellationToken).ConfigureAwait(false);
        return (hasKey, file) switch
        {
            (false, null) => null,
            (true, { } content) when GuestHostKey.PublicKey(TemplateText.Decode(content.Content.Span)) is { } key => key,
            _ => throw new InvalidOperationException(
                $"{settings.Directory} must have both {KeyName} and {KeyName}{PublicSuffix}, an ed25519 key. Restore the missing one, or remove both and create the guest again."),
        };
    }

    /// <summary>Reports whether the host has its private key, which is never read here.</summary>
    /// <exception cref="InvalidOperationException">Another account can read the key.</exception>
    public bool HasPrivateKey()
    {
        using var location = HomeLocation.Find(Key);
        if (OperatingSystem.IsWindows() || location is null || InstalledFile.Status(location.Path) is not { } status)
        {
            return false;
        }

        return status is { Type: UnixFileType.RegularFile, IsOwnedByCurrentUser: true, Mode: HomeFileModes.OwnerOnly }
            ? true
            : throw new InvalidOperationException($"{KeyDisplayName} must be a file of yours that only you can read and write.");
    }
}
