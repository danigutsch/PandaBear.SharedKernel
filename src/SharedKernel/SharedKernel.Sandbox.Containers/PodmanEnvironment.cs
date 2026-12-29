using System.Diagnostics;

namespace SharedKernel.Sandbox.Containers;

/// <summary>
/// Chooses which variables of this process the Podman program gets. Podman passes some on to the container or acts on them: those of systemd
/// hand over the sockets of a service, and others point to settings that add variables and directories to every container.
/// </summary>
public static class PodmanEnvironment
{
    private const string SettingsFile = "CONTAINERS_CONF";

    private const string NoSettingsFile = "/dev/null";

    /// <summary>Gets the names of the variables that it keeps: where Podman finds its programs, storage and registries.</summary>
    public static IReadOnlyList<string> Kept { get; } =
    [
        "HOME", "PATH", "USER", "LOGNAME", "TMPDIR", "XDG_RUNTIME_DIR", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "DBUS_SESSION_BUS_ADDRESS",
        "CONTAINERS_STORAGE_CONF", "CONTAINERS_REGISTRIES_CONF", "REGISTRY_AUTH_FILE", "SSL_CERT_FILE", "SSL_CERT_DIR",
        "HTTP_PROXY", "HTTPS_PROXY", "NO_PROXY", "http_proxy", "https_proxy", "no_proxy",
    ];

    /// <summary>
    /// Returns the variables for a Podman program that something other than this package starts: the kept variables that this process has,
    /// and the one that sets aside the <c>containers.conf</c> files of the machine. Without them Podman does not find the programs that it
    /// starts itself, such as the one that gives a container its network.
    /// </summary>
    /// <returns>The variables by name.</returns>
    public static IReadOnlyDictionary<string, string> OfThisProcess()
    {
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in Kept)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                variables[name] = value;
            }
        }

        variables[SettingsFile] = NoSettingsFile;
        return variables;
    }

    /// <summary>Removes every other variable, and sets aside the <c>containers.conf</c> files of the machine.</summary>
    /// <param name="start">The start information of the Podman program.</param>
    internal static void Apply(ProcessStartInfo start)
    {
        foreach (var name in start.Environment.Keys.Except(Kept, StringComparer.Ordinal).ToArray())
        {
            start.Environment.Remove(name);
        }

        start.Environment[SettingsFile] = NoSettingsFile;
    }
}
