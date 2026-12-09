namespace SharedKernel.Redis.Testing;

/// <summary>A Redis test server that an Aspire application of the test assembly started, together with the way to stop it.</summary>
/// <param name="connectionString">The connection string of the started server.</param>
/// <param name="stop">Stops the server by disposing the application that owns its container.</param>
internal sealed class StartedRedisTestServer(string connectionString, Func<ValueTask> stop) : IAsyncDisposable
{
    /// <summary>Gets the connection string of the started server; it carries the server's password.</summary>
    public string ConnectionString { get; } = connectionString;

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await stop();
}
