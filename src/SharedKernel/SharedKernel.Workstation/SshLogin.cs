using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Tells whether an account can log in with a key.</summary>
/// <param name="account">The account.</param>
/// <param name="home">Its home directory.</param>
/// <param name="systemRoot">The directory that holds the files of the system.</param>
[SupportedOSPlatform("linux")]
internal sealed class SshLogin(string account, string home, string systemRoot)
{
    /// <summary>Reports whether <c>authorized_keys</c> has a well-formed key.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The file must not be used.</exception>
    public async Task<bool> HasKey(CancellationToken cancellationToken)
    {
        var file = await Read(AuthorizedKeysText.FileName, cancellationToken).ConfigureAwait(false);
        return file is not null && AuthorizedKeysText.HasEntry(file.Content.Span);
    }

    /// <summary>Stops when the account may log in without an entry of <c>authorized_keys</c>, because turning the server off could lock it out.</summary>
    /// <param name="hardening">The settings that the listener installs.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">There may be another way.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public async Task RequireNoOtherWay(string hardening, CancellationToken cancellationToken)
    {
        var second = await Read("authorized_keys2", cancellationToken).ConfigureAwait(false);
        var setting = await OtherSetting(hardening, cancellationToken).ConfigureAwait(false);
        var other = second is { Content.IsEmpty: false } ? ".ssh/authorized_keys2 is not empty"
            : setting is not null ? $"the settings of the server use {setting}"
            : null;
        if (other is not null)
        {
            throw new InvalidOperationException(
                $"{account} has no key in .ssh/authorized_keys, but {other}, so the account may log in another way that this step does not recognise. Nothing was changed. Add a key to .ssh/authorized_keys first.");
        }
    }

    private async Task<string?> OtherSetting(string hardening, CancellationToken cancellationToken)
    {
        try
        {
            return await SshServerSettings.OtherLogin(systemRoot, hardening, cancellationToken).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException(
                $"{account} has no key in .ssh/authorized_keys and cannot read every file of the settings in /etc/ssh, so another login cannot be ruled out. Nothing was changed. Add a key to .ssh/authorized_keys first.",
                exception);
        }
    }

    private async Task<InstalledFile?> Read(string name, CancellationToken cancellationToken) => await HomeWrite.Observe(
        new HomeDescent(home, RepositoryPath.Parse($".ssh/{name}"), AllowsGroupWrite: false), cancellationToken).ConfigureAwait(false);
}
