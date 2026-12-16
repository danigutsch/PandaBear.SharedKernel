using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the tag eviction that reports a store failure instead of throwing it.</summary>
public sealed class OutputCacheEvictionTests
{
    [Fact]
    public async Task Eviction_evicts_the_tag_and_reports_success()
    {
        // Arrange
        var store = new RecordingOutputCacheStore();

        // Act
        var result = await store.TryEvictByTag("public-content");

        // Assert
        result.Succeeded.ShouldBeTrue();
        result.Failure.ShouldBeNull();
        store.EvictionTag.ShouldBe("public-content");
    }

    [Fact]
    public async Task A_store_failure_is_reported_not_thrown()
    {
        // Arrange
        var failure = new InvalidOperationException("store down");
        var store = new RecordingOutputCacheStore { EvictionException = failure };

        // Act
        var result = await store.TryEvictByTag("public-content");

        // Assert
        result.Succeeded.ShouldBeFalse();
        result.Failure.ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task Eviction_does_not_observe_a_cancellation_token()
    {
        // Arrange
        var store = new RecordingOutputCacheStore();

        // Act
        await store.TryEvictByTag("tag");

        // Assert
        store.EvictionCancellationToken.CanBeCanceled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_store_or_blank_tag_is_refused()
    {
        // Arrange
        var store = new RecordingOutputCacheStore();

        // Act
        var noStore = async () => await OutputCacheEviction.TryEvictByTag(null!, "tag");
        var blank = async () => await store.TryEvictByTag(" ");

        // Assert
        await noStore.ShouldThrow<ArgumentNullException>();
        await blank.ShouldThrow<ArgumentException>();
    }
}
