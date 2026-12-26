namespace SharedKernel.Workstation;

/// <summary>The units whose limits can lock the operator out of the host or switch a protection off. The list cannot be complete.</summary>
internal static class ProtectedUnits
{
    private static readonly string[] Login =
    [
        "ssh", "sshd", "user", "user-runtime-dir", "getty", "serial-getty", "console-getty", "container-getty", "sssd", "dbus", "dbus-broker",
        "polkit", "NetworkManager", "gdm", "gdm3", "sddm", "lightdm",
    ];

    private static readonly string[] Protection =
        ["ufw", "firewalld", "nftables", "iptables", "ip6tables", "netfilter-persistent", "auditd", "apparmor", "fail2ban"];

    private static readonly HashSet<string> Names = new([.. Login, .. Protection], StringComparer.Ordinal);

    /// <summary>Reports whether a unit is one of them. A slice always is, because it holds other units.</summary>
    /// <param name="unit">The name of the unit with its kind. An instance counts as its template.</param>
    public static bool Contains(string unit)
    {
        var name = unit[..unit.LastIndexOf('.', StringComparison.Ordinal)].Split('@')[0];
        return unit.EndsWith(".slice", StringComparison.Ordinal) || name.StartsWith("systemd-", StringComparison.Ordinal) || Names.Contains(name);
    }
}
