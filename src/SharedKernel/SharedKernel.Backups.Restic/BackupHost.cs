using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>What the checks use of the host that runs them.</summary>
public sealed class BackupHost
{
    /// <summary>Gets the home directory of the account, which <c>~</c> stands for.</summary>
    public required string Home { get; init; }

    /// <summary>Gets what runs restic and the vault program.</summary>
    public required IProcessRunner Runner { get; init; }

    /// <summary>Gets what opens the tool that decrypts the inventory.</summary>
    public required Func<ISopsTool> Sops { get; init; }

    /// <summary>Gets the runtime directory of the account, which holds the socket of the agent of the vault. <see cref="Restic.RuntimeDirectory"/> checks it.</summary>
    internal string? RuntimeDirectory { get; init; } = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");

    /// <summary>Gets the clock that the age of a snapshot is measured with.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;
}
