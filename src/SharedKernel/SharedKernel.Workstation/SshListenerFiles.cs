using System.Globalization;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Writes the system files of the SSH listener.</summary>
internal static class SshListenerFiles
{
    /// <summary>The first line of every file, which tells it from a file of another program.</summary>
    public const string Header = "# Written by the ssh-listener step of SharedKernel.Workstation. Changes by hand are replaced.\n";

    /// <summary>The file with the digest of the files that sshd accepted and the socket started with. Only root can write below <c>/var/lib</c>.</summary>
    public const string Accepted = "/var/lib/sharedkernel-workstation/ssh-listener.accepted";

    /// <summary>Returns the absolute path and the content of every file. The settings of the server come first.</summary>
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

        // WHY: systemd takes the whole value of a condition as the path, so quotes would become a part of it and the condition would be ignored.
        // RequiresMountsFor holds a list instead, so a path with a space needs them there.
        var mount = home.Contains(' ', StringComparison.Ordinal) ? $"\"{home}\"" : home;
        var unit = $"{Header}[Unit]\nRequiresMountsFor={mount}\nConditionFileNotEmpty={home}/.ssh/{AuthorizedKeysText.FileName}\n";
        var port = declaration.Port.ToString(CultureInfo.InvariantCulture);
        return
        [
            ("/etc/ssh/sshd_config.d/10-hardening.conf", Header + hardening
                .Replace("{account}", declaration.Account, StringComparison.Ordinal)
                .Replace("{port}", port, StringComparison.Ordinal)),
            ("/etc/systemd/system/ssh.socket.d/10-port.conf",
                $"{unit}\n[Socket]\nListenStream=\nListenStream=0.0.0.0:{port}\nListenStream=[::]:{port}\nBindIPv6Only=ipv6-only\n"),
            ("/etc/systemd/system/ssh.service.d/10-authorized-keys.conf", unit),
        ];
    }

    /// <summary>Returns the content of <see cref="Accepted"/> for rendered files.</summary>
    public static string Digest((string Path, string Content)[] files) =>
        AuthorizedKeysText.Digest(Encoding.UTF8.GetBytes(string.Concat(files.Select(static file => $"{file.Path}\0{file.Content}\0")))) + "\n";
}
