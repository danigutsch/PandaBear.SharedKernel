namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Chooses which transaction a reporting purge of a PostgreSQL idempotency scenario runs in.
/// </summary>
internal enum PurgeTransaction
{
    /// <summary>No transaction is open on the context, so the store opens and commits its own.</summary>
    OwnedByStore,

    /// <summary>The caller opens a transaction on the context and commits it after the purge.</summary>
    CallerCommits,

    /// <summary>The caller opens a transaction on the context and rolls it back after the purge.</summary>
    CallerRollsBack,
}
