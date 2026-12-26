namespace SharedKernel.Packages;

/// <summary>The systemd units that the upstream Nix installer creates.</summary>
internal static class NixDaemonUnits
{
    /// <summary>The socket, which starts the daemon when a client connects.</summary>
    public const string Socket = "nix-daemon.socket";

    /// <summary>The daemon.</summary>
    public const string Service = "nix-daemon.service";
}
