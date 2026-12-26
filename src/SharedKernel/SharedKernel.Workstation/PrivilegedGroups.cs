namespace SharedKernel.Workstation;

/// <summary>The groups whose members are root or can come close to it on common distributions. The list cannot be complete.</summary>
internal static class PrivilegedGroups
{
    /// <summary>The group with the number 0.</summary>
    public const string Root = "root";

    /// <summary>Gets what each group gives.</summary>
    public static IReadOnlyDictionary<string, string> Reasons { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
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
}
