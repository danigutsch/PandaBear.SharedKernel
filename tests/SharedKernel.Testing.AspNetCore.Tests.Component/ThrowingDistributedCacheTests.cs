using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Tests the asynchronous operations of the distributed cache fake that fails on demand.</summary>
public sealed class ThrowingDistributedCacheTests
{
    private readonly InvalidOperationException _failure = new("cache down");
    private readonly MemoryDistributedCache _memory = new(Options.Create(new MemoryDistributedCacheOptions()));

    [Fact]
    public async Task Every_asynchronous_operation_fails_with_the_supplied_exception_and_is_counted()
    {
        // Arrange
        var cache = new ThrowingDistributedCache(_failure);
        Func<Task> get = async () => await cache.GetAsync("k", TestContext.Current.CancellationToken);
        Func<Task> set = async () => await cache.SetAsync("k", [1], new DistributedCacheEntryOptions(), TestContext.Current.CancellationToken);
        Func<Task> refresh = async () => await cache.RefreshAsync("k", TestContext.Current.CancellationToken);
        Func<Task> remove = async () => await cache.RemoveAsync("k", TestContext.Current.CancellationToken);

        // Act
        var getFailure = await get.ShouldThrow<InvalidOperationException>();
        var setFailure = await set.ShouldThrow<InvalidOperationException>();
        var refreshFailure = await refresh.ShouldThrow<InvalidOperationException>();
        var removeFailure = await remove.ShouldThrow<InvalidOperationException>();

        // Assert
        getFailure.ShouldBeSameAs(_failure);
        setFailure.ShouldBeSameAs(_failure);
        refreshFailure.ShouldBeSameAs(_failure);
        removeFailure.ShouldBeSameAs(_failure);
        Enum.GetValues<DistributedCacheOperation>().ShouldAllSatisfy(operation => cache.CallCount(operation).ShouldBe(1));
    }

    [Fact]
    public async Task Asynchronous_operations_that_are_not_selected_reach_the_inner_cache()
    {
        // Arrange
        var cache = new ThrowingDistributedCache(_memory, _failure, static (_, _, _) => false);
        var options = new DistributedCacheEntryOptions { SlidingExpiration = TimeSpan.FromMinutes(1) };

        // Act
        await cache.SetAsync("k", [1, 2], options, TestContext.Current.CancellationToken);
        await cache.RefreshAsync("k", TestContext.Current.CancellationToken);
        var stored = await cache.GetAsync("k", TestContext.Current.CancellationToken);
        await cache.RemoveAsync("k", TestContext.Current.CancellationToken);
        var removed = await cache.GetAsync("k", TestContext.Current.CancellationToken);

        // Assert
        stored.ShouldBe([1, 2]);
        removed.ShouldBeNull();
        cache.LastSetOptions.ShouldBeSameAs(options);
        cache.LastRemoveCancellationToken.ShouldBe(TestContext.Current.CancellationToken);
        cache.CallCount(DistributedCacheOperation.Refresh).ShouldBe(1);
    }

    [Fact]
    public async Task Only_the_selected_asynchronous_call_fails()
    {
        // Arrange
        var cache = new ThrowingDistributedCache(
            _memory,
            _failure,
            static (operation, key, call) => operation == DistributedCacheOperation.Get && key == "k" && call == 2);
        await cache.SetAsync("k", [7], new DistributedCacheEntryOptions(), TestContext.Current.CancellationToken);
        Func<Task> secondGet = async () => await cache.GetAsync("k", TestContext.Current.CancellationToken);

        // Act
        var first = await cache.GetAsync("k", TestContext.Current.CancellationToken);
        var thrown = await secondGet.ShouldThrow<InvalidOperationException>();
        var third = await cache.GetAsync("k", TestContext.Current.CancellationToken);

        // Assert
        first.ShouldBe([7]);
        thrown.ShouldBeSameAs(_failure);
        third.ShouldBe([7]);
    }
}
