using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.Caching.Tests.Unit;

/// <summary>A revision source, a fake clock and a cache over them, with named starting states.</summary>
internal sealed class RevisionCacheScenario
{
    private RevisionCacheScenario(long revision)
    {
        Source = new RevisionSource { Revision = revision };
        Time = new FakeTimeProvider();
        Cache = Source.Cache(Interval, Time);
    }

    /// <summary>Gets the revision check interval of the cache.</summary>
    public static TimeSpan Interval { get; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets the source of the revision and the values, which counts its calls.</summary>
    public RevisionSource Source { get; }

    /// <summary>Gets the clock of the cache.</summary>
    public FakeTimeProvider Time { get; }

    /// <summary>Gets the cache under test.</summary>
    public RevisionCache<string, string> Cache { get; }

    /// <summary>Starts with an empty cache over a source at <paramref name="revision"/>.</summary>
    /// <param name="revision">The revision the source reports.</param>
    public static RevisionCacheScenario Empty(long revision) => new(revision);

    /// <summary>Starts with the value of <c>pt</c> cached at <paramref name="revision"/>.</summary>
    /// <param name="revision">The revision the source reports and the value is cached at.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<RevisionCacheScenario> WithPortugueseCached(long revision, CancellationToken ct)
    {
        var scenario = new RevisionCacheScenario(revision);
        _ = await scenario.Cache.Get("pt", ct);
        return scenario;
    }

    /// <summary>Moves the clock to the last tick before the revision is due to be read again.</summary>
    public void JustBeforeTheIntervalEnds() => Time.Advance(Interval - TimeSpan.FromTicks(1));

    /// <summary>Moves the clock to the moment the revision is due to be read again.</summary>
    public void TheIntervalEnds() => Time.Advance(Interval);
}
