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

    /// <summary>Gets what finds the vault program.</summary>
    public IExecutableResolver Executables { get; init; } = PathExecutableResolver.Default;

    /// <summary>Gets the clock that the age of a snapshot is measured with.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;
}
