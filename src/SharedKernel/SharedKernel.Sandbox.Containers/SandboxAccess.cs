namespace SharedKernel.Sandbox.Containers;

/// <summary>What a command may reach beside its workspace.</summary>
public enum SandboxAccess
{
    /// <summary>No network. Changes to the home directory are thrown away with the container. For every command an agent starts or influences.</summary>
    Isolated,

    /// <summary>
    /// The network and a home directory that keeps its changes, such as a package cache. Only for trusted commands on trusted code: the
    /// command reaches the internet, the local network, and every service of this machine that listens on more than loopback.
    /// </summary>
    Setup,

    /// <summary>
    /// No network, except for HTTPS connections to the hosts that the command names in <see cref="SandboxCommand.RestoreHosts"/>.
    /// They go through a proxy that the sandbox owns. The home directory keeps its changes, as with <see cref="Setup"/>.
    /// </summary>
    Restore,
}
