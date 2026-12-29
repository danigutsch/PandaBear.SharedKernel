using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>What the checks use of the host that runs them.</summary>
public sealed class BackupHost
{
    /// <summary>Gets the home directory of the account, which <c>~</c> stands for.</summary>
    public required string Home { get; init; }

    /// <summary>Gets the directory for temporary files, in which no other account may be able to replace files. It is that of the process by default.</summary>
    public string TemporaryDirectory { get; init; } = Path.GetTempPath();

    /// <summary>Gets what runs restic and the vault program.</summary>
    public required IProcessRunner Runner { get; init; }

    /// <summary>Gets what opens the tool that decrypts the inventory.</summary>
    public required Func<ISopsTool> Sops { get; init; }

    /// <summary>Gets the runtime directory of the account, which holds the socket of the agent of the vault. <see cref="Restic.RuntimeDirectory"/> checks it.</summary>
    internal string? RuntimeDirectory { get; init; } = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");

    /// <summary>Gets what finds the programs of <see cref="RestoreProofDeclaration.Reader"/>, or <see langword="null"/> for <see cref="TrustedPrograms"/>.</summary>
    internal IExecutableResolver? ReaderPrograms { get; init; }

    /// <summary>Gets the clock that the age of a snapshot is measured with.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;
}
