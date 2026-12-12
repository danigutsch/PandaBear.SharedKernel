using SharedKernel.SiteAppHost.Testing;

namespace SharedKernel.SiteAppHost.Tests.Integration;

/// <summary>Uses the shared CI peers or starts the native fixtures on first use by a standalone test run.</summary>
public sealed class SyncthingFixture : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private SyncthingTrial? _owner;
    private Task<SyncthingDeployment>? _deployment;

    /// <summary>Returns the same isolated deployment to every test in this module.</summary>
    internal Task<SyncthingDeployment> Get(CancellationToken ct)
    {
        lock (_lock)
        {
            return _deployment ??= Start(ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_owner is not null)
        {
            await _owner.DisposeAsync();
        }
    }

    private async Task<SyncthingDeployment> Start(CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable(SyncthingTrial.ConnectionVariable) is { } borrowed)
        {
            return SyncthingDeployment.Read(borrowed);
        }

        _owner = new SyncthingTrial();
        return SyncthingDeployment.Read(await _owner.Prepare(ct));
    }
}
