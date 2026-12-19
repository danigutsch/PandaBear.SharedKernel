using System.Diagnostics;

namespace SharedKernel.Sandbox.Containers;

/// <summary>
/// Chooses which variables of this process the Podman program gets. Podman passes some on to the container or acts on them: those of systemd
/// hand over the sockets of a service, and others point to settings that add variables and directories to every container.
/// </summary>
internal static class PodmanEnvironment
{
    /// <summary>Gets the names of the variables that it keeps: where Podman finds its programs, storage and registries.</summary>
    internal static IReadOnlyList<string> Kept { get; } =
    [
        "HOME", "PATH", "USER", "LOGNAME", "TMPDIR", "XDG_RUNTIME_DIR", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "DBUS_SESSION_BUS_ADDRESS",
        "CONTAINERS_STORAGE_CONF", "CONTAINERS_REGISTRIES_CONF", "REGISTRY_AUTH_FILE", "SSL_CERT_FILE", "SSL_CERT_DIR",
        "HTTP_PROXY", "HTTPS_PROXY", "NO_PROXY", "http_proxy", "https_proxy", "no_proxy",
    ];

    /// <summary>Removes every other variable, and sets aside the <c>containers.conf</c> files of the machine.</summary>
    /// <param name="start">The start information of the Podman program.</param>
    internal static void Apply(ProcessStartInfo start)
    {
        foreach (var name in start.Environment.Keys.Except(Kept, StringComparer.Ordinal).ToArray())
        {
            start.Environment.Remove(name);
        }

        start.Environment["CONTAINERS_CONF"] = "/dev/null";
    }
}
