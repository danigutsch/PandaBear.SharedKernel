using Microsoft.Extensions.Time.Testing;
using SharedKernel.ObjectStorage;

namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>Builds a sweeper over an in-memory store whose clock the tests control.</summary>
internal static class ObjectOrphanSweeperTestFactory
{
    /// <summary>The instant the fake clock starts at.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a store and a sweeper that share one fake clock.</summary>
    public static (InMemoryObjectStore Store, ObjectOrphanSweeper Sweeper) Create()
    {
        var clock = new FakeTimeProvider(Now);
        var store = new InMemoryObjectStore { TimeProvider = clock };

        return (store, new ObjectOrphanSweeper(store, clock));
    }
}
