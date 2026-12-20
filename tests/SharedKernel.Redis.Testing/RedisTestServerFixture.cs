using Aspire.Hosting.Testing;
using Xunit;

namespace SharedKernel.Redis.Testing;

/// <summary>Gives the tests of an assembly one Redis server, resolved on demand.</summary>
/// <remarks>
/// <para>
/// Creating and initializing the fixture starts nothing, so an assembly whose selected tests need no Redis pays for no container. The
/// first test that needs the server resolves it: the one another process owns when the <c>SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING</c>
/// environment variable carries its connection string, otherwise a container that <see cref="CreateBuilder"/> composes and the fixture
/// starts once and later stops. A set variable always borrows: a value that is no Redis connection string fails every test that needs
/// the server with a message that names the variable, and never falls back to a second container.
/// </para>
/// <para>
/// A failed start is cached, so it fails every test that needs the server instead of repeating a long startup timeout. Tests share the
/// server, so each test uses keys of its own.
/// </para>
/// </remarks>
public abstract class RedisTestServerFixture : IAsyncLifetime
{
    private readonly RedisTestServerSource _source;

    /// <summary>Creates a fixture that finds a server another process owns in the process environment.</summary>
    protected RedisTestServerFixture()
    {
        _source = new RedisTestServerSource(async ct => await RedisTestServer.Start(CreateBuilder(), ct));
    }

    /// <summary>Creates the testing builder from the consuming Aspire AppHost assembly.</summary>
    /// <returns>A builder with the consuming assembly's Aspire metadata.</returns>
    /// <remarks>
    /// Override it in the executable test assembly with <see cref="System.Runtime.CompilerServices.MethodImplOptions.NoInlining"/>. It runs
    /// only when this fixture starts a server of its own, on the thread of the first test that needs the server.
    /// </remarks>
    protected abstract IDistributedApplicationTestingBuilder CreateBuilder();

    /// <inheritdoc />
    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    /// <summary>Gets the connection string of the server, resolving the server on first use.</summary>
    /// <param name="ct">Abandons only this caller's wait.</param>
    /// <returns>The connection string; it carries the server's password.</returns>
    internal async Task<string> GetConnectionString(CancellationToken ct) => await _source.GetConnectionString(ct);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        await _source.DisposeAsync().ConfigureAwait(false);
    }
}
