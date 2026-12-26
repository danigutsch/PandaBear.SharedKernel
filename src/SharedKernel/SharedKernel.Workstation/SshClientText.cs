using System.Globalization;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Writes the files of the SSH client.</summary>
internal static class SshClientText
{
    /// <summary>The first line of the files that the step writes, which tells them from files of the user.</summary>
    public const string Header = "# Written by the ssh-client step of SharedKernel.Workstation. Changes by hand are replaced.\n";

    /// <summary>Returns why the hosts are invalid, or <see langword="null"/>. The problem never quotes a value.</summary>
    public static string? Problem(IReadOnlyList<SshHost> hosts)
    {
        HashSet<string> aliases = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < hosts.Count; index++)
        {
            var host = hosts[index];
            var problem = host is null ? "alias is missing."
                : host.Problem
                ?? (aliases.Add(host.Alias) ? null : "alias is used by an earlier host.")
                ?? (pins.TryAdd(host.KeyName, Pins(host)) || pins[host.KeyName] == Pins(host) ? null : "ed25519HostKeys differ from those of an earlier host with the same hostKeyAlias.");
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"hosts[{index}].{problem}");
            }
        }

        return null;
    }

    /// <summary>Returns the known-hosts file: every accepted key under the name that the host block uses.</summary>
    public static string KnownHosts(IReadOnlyList<SshHost> hosts) => Header + string.Concat(hosts
        .DistinctBy(static host => host.KeyName, StringComparer.OrdinalIgnoreCase)
        .OrderBy(static host => host.KeyName, StringComparer.OrdinalIgnoreCase)
        .Select(Pins));

    /// <summary>
    /// Returns the host blocks. A block accepts only the pinned keys, offers only the named identity, and looks the keys up by name, so a
    /// changed address needs no new pin.
    /// </summary>
    public static string Fragment(IReadOnlyList<SshHost> hosts, string knownHosts)
    {
        StringBuilder text = new(Header);
        foreach (var host in hosts)
        {
            Append(text, "Host", host.Alias, indent: string.Empty);
            Append(text, "HostName", host.HostName);
            Append(text, "User", host.User);
            Append(text, "Port", Number(host.Port));
            Append(text, "IdentityFile", host.IdentityFile is null ? null : $"~/.ssh/{host.IdentityFile}");
            Append(text, "IdentitiesOnly", "yes");
            Append(text, "StrictHostKeyChecking", "yes");
            Append(text, "CheckHostIP", "no");
            Append(text, "HostKeyAlias", host.KeyName);
            Append(text, "UserKnownHostsFile", $"~/.ssh/{knownHosts}");
            Append(text, "GlobalKnownHostsFile", "/dev/null");
            Append(text, "VerifyHostKeyDNS", "no");
            Append(text, "ServerAliveInterval", Number(host.ServerAliveInterval));
            Append(text, "ServerAliveCountMax", Number(host.ServerAliveCountMax));
        }

        return text.ToString();
    }

    /// <summary>
    /// Returns the client configuration with the <c>Include</c> of the fragment as its first line and every other byte kept. A later one
    /// could stand inside a <c>Host</c> block and count only there.
    /// </summary>
    /// <param name="installed">The configuration, or <see langword="null"/> when there is none.</param>
    /// <param name="fragment">The file name of the fragment.</param>
    public static ReadOnlyMemory<byte> Including(ReadOnlyMemory<byte>? installed, string fragment)
    {
        var include = Encoding.ASCII.GetBytes($"Include {fragment}");
        var current = installed ?? ReadOnlyMemory<byte>.Empty;
        var end = current.Span.IndexOf((byte)'\n');
        var first = end < 0 ? current.Span : current.Span[..end];
        return first.TrimEnd((byte)'\r').SequenceEqual(include) ? current : (byte[])[.. include, (byte)'\n', .. current.Span];
    }

    private static string Pins(SshHost host) => string.Concat(host.Ed25519HostKeys
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .Select(key => $"{host.KeyName} ssh-ed25519 {key}\n"));

    private static string? Number(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static void Append(StringBuilder text, string name, string? value, string indent = "  ")
    {
        if (value is not null)
        {
            text.Append(indent).Append(name).Append(' ').Append(value).Append('\n');
        }
    }
}
