namespace SharedKernel.Workstation;

/// <summary>
/// What the members of common groups can do. No list of dangerous groups can be complete, so every group counts as one that needs an
/// acknowledgement, except for the few that are harmless.
/// </summary>
internal static class PrivilegedGroups
{
    /// <summary>The group with the number 0.</summary>
    public const string Root = "root";

    private static readonly string[] Harmless = ["users", "render", "kvm", "games"];

    private static readonly Dictionary<string, string> Reasons = new(StringComparer.Ordinal)
    {
        [Root] = "is the group of root and of most system files",
        ["sudo"] = "may run every program as root",
        ["wheel"] = "may run every program as root",
        ["admin"] = "may run every program as root",
        ["docker"] = "can start a container that mounts the whole file system as root",
        ["lxd"] = "can start a container that mounts the whole file system as root",
        ["incus"] = "can start containers through a service of root",
        ["incus-admin"] = "can start a container that mounts the whole file system as root",
        ["microk8s"] = "can start a container that mounts the whole file system as root",
        ["libvirt"] = "can give a guest every disk and file of the host",
        ["disk"] = "can read and write the raw disks below every file permission",
        ["kmem"] = "can read the memory of the kernel",
        ["shadow"] = "can read the password hashes",
        ["adm"] = "can read the system logs, which can hold secrets",
        ["systemd-journal"] = "can read the system logs, which can hold secrets",
        ["staff"] = "can replace programs below /usr/local, which root also runs",
        ["input"] = "can read every key that is pressed, also a password",
    };

    /// <summary>Reports whether a group needs no acknowledgement. The comparison is exact, as the names of groups are.</summary>
    public static bool IsHarmless(string group) => Harmless.Contains(group, StringComparer.Ordinal);

    /// <summary>Returns what a member of a group can do as the end of a sentence, or <see langword="null"/> when that is not known.</summary>
    public static string? Reason(string group) => Reasons.GetValueOrDefault(group);
}
