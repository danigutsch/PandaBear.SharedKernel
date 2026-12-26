using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>Writes the system files of the SSH listener.</summary>
internal static class SshListenerFiles
{
    /// <summary>Returns the absolute path and the content of every file.</summary>
    /// <param name="declaration">The listener.</param>
    /// <param name="hardening">The settings of the server.</param>
    /// <param name="home">The home directory of the account.</param>
    /// <exception cref="InvalidOperationException">The home directory cannot stand in a unit file.</exception>
    public static (string Path, string Content)[] Render(SshListenerDeclaration declaration, string hardening, string home)
    {
        if (home.Any(static character => char.IsControl(character) || character is '"' or '\\' or '%') || home.EndsWith(' ', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The path of the home directory has a character that a systemd unit reads in another way.");
        }

        // WHY: systemd takes the whole value as the path, so quotes would become a part of it and the condition would be ignored.
        var condition = $"[Unit]\nConditionFileNotEmpty={home}/.ssh/{AuthorizedKeysText.FileName}\n";
        var port = declaration.Port.ToString(CultureInfo.InvariantCulture);
        return
        [
            ("/etc/ssh/sshd_config.d/10-hardening.conf", hardening
                .Replace("{account}", declaration.Account, StringComparison.Ordinal)
                .Replace("{port}", port, StringComparison.Ordinal)),
            ("/etc/systemd/system/ssh.socket.d/10-port.conf",
                $"{condition}\n[Socket]\nListenStream=\nListenStream=0.0.0.0:{port}\nListenStream=[::]:{port}\nBindIPv6Only=ipv6-only\n"),
            ("/etc/systemd/system/ssh.service.d/10-authorized-keys.conf", condition),
        ];
    }
}
