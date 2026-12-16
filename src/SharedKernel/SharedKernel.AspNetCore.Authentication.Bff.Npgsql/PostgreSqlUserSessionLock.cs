using Npgsql;
using SharedKernel.Npgsql;

namespace SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

/// <summary>
/// Serializes token refresh, exchange and sign-out of one session across every instance of the host with a PostgreSQL transaction
/// advisory lock. The lock lives on one connection and one transaction until the handle is disposed.
/// </summary>
public sealed class PostgreSqlUserSessionLock : IUserSessionLock
{
    private readonly NpgsqlDataSource dataSource;
    private readonly string lockKeyPurpose;

    /// <summary>Creates the lock.</summary>
    /// <param name="dataSource">The data source of the security database, named for pool metrics.</param>
    /// <param name="lockKeyPurpose">
    /// The prefix of the lock identity, which the session id completes. Every host that shares sessions uses the same prefix, and no
    /// other use of advisory locks in the same database uses it.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="lockKeyPurpose"/> is blank.</exception>
    public PostgreSqlUserSessionLock(NpgsqlDataSource dataSource, string lockKeyPurpose)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(lockKeyPurpose);
        this.dataSource = dataSource;
        this.lockKeyPurpose = lockKeyPurpose;
    }

    /// <inheritdoc />
    public async ValueTask<IAsyncDisposable> Acquire(string sessionId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        NpgsqlTransaction? transaction = null;
        try
        {
            transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await PostgreSqlTransactionAdvisoryLock.AcquireKey(connection, transaction, LockKey(sessionId), ct).ConfigureAwait(false);
            return new Lease(connection, transaction);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private PostgreSqlLockKey LockKey(string sessionId) => PostgreSqlLockKey.FromIdentity(lockKeyPurpose + sessionId);

    private sealed class Lease(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        private int released;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref released, 1) != 0)
            {
                return;
            }

            await transaction.DisposeAsync().ConfigureAwait(false);
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }
}
