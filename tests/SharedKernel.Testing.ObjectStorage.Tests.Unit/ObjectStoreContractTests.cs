using SharedKernel.ObjectStorage;

namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>The write contract of <see cref="IObjectStore" />, compiled into the tests of each store, which derive from it.</summary>
public abstract class ObjectStoreContractTests
{
    /// <summary>Gets the store under test; each test gets its own.</summary>
    protected abstract StoreUnderTest Subject { get; }

    [Fact]
    public async Task Put_leaves_the_content_stream_open()
    {
        // Arrange
        using var content = new MemoryStream(SampleObject.Payload);

        // Act
        await Subject.Store.Put(SampleObject.Request(content), TestContext.Current.CancellationToken);

        // Assert
        content.CanRead.ShouldBeTrue();
        Subject.StoredBytes(SampleObject.Key).ShouldNotBeNull().ShouldBe(SampleObject.Payload);
    }

    [Fact]
    public async Task Put_reads_seekable_content_from_its_start()
    {
        // Arrange
        using var content = new MemoryStream(SampleObject.Payload) { Position = 2 };

        // Act
        await Subject.Store.Put(SampleObject.Request(content), TestContext.Current.CancellationToken);

        // Assert
        Subject.StoredBytes(SampleObject.Key).ShouldNotBeNull().ShouldBe(SampleObject.Payload);
    }

    [Fact]
    public async Task Put_stores_content_that_cannot_seek_and_leaves_it_open()
    {
        // Arrange
        using var content = new NonSeekableStream(SampleObject.Payload);

        // Act
        await Subject.Store.Put(SampleObject.Request(content, SampleObject.Checksum(SampleObject.Payload)), TestContext.Current.CancellationToken);

        // Assert
        Subject.StoredBytes(SampleObject.Key).ShouldNotBeNull().ShouldBe(SampleObject.Payload);
        content.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Put_refuses_content_that_does_not_match_its_checksum_and_stores_nothing(bool seekable)
    {
        // Arrange
        using var content = SampleObject.Content(SampleObject.Payload, seekable);

        // Act
        Func<Task> act = async () => await Subject.Store.Put(SampleObject.Request(content, SampleObject.Checksum([4, 3, 2, 1])), TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<InvalidDataException>();
        Subject.StoredBytes(SampleObject.Key).ShouldBeNull();
        content.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(3, false)]
    [InlineData(5, true)]
    [InlineData(5, false)]
    public async Task Put_refuses_content_whose_length_differs_from_the_declared_length_and_stores_nothing(long declaredLength, bool seekable)
    {
        // Arrange
        using var content = SampleObject.Content(SampleObject.Payload, seekable);

        // Act
        Func<Task> act = async () => await Subject.Store.Put(SampleObject.Request(content) with { Length = declaredLength }, TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<InvalidDataException>();
        Subject.StoredBytes(SampleObject.Key).ShouldBeNull();
        content.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData("sha256:abc")]
    [InlineData("md5:9f64a747e1b97f131fabb6b447296c9b")]
    [InlineData("9f64a747e1b97f131fabb6b447296c9b6f0201e79fb3c5356e6c77e89b6a806a")]
    public async Task Put_refuses_a_checksum_that_is_not_a_sha256_digest(string checksum)
    {
        // Arrange
        using var content = new MemoryStream(SampleObject.Payload);

        // Act
        Func<Task> act = async () => await Subject.Store.Put(SampleObject.Request(content, checksum), TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<ArgumentException>();
        Subject.StoredBytes(SampleObject.Key).ShouldBeNull();
    }

    [Fact]
    public async Task Put_refuses_a_negative_length()
    {
        // Arrange
        using var content = new MemoryStream(SampleObject.Payload);

        // Act
        Func<Task> act = async () => await Subject.Store.Put(SampleObject.Request(content) with { Length = -1 }, TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<ArgumentOutOfRangeException>();
        Subject.StoredBytes(SampleObject.Key).ShouldBeNull();
    }

    [Fact]
    public async Task Put_accepts_a_matching_checksum_in_any_letter_case_and_returns_it_unchanged()
    {
        // Arrange
        using var content = new MemoryStream(SampleObject.Payload);
        var checksum = SampleObject.Checksum(SampleObject.Payload).ToUpperInvariant();

        // Act
        var result = await Subject.Store.Put(SampleObject.Request(content, checksum), TestContext.Current.CancellationToken);

        // Assert
        result.Checksum.ShouldBe(checksum);
        result.Length.ShouldBe(SampleObject.Payload.Length);
        Subject.StoredBytes(SampleObject.Key).ShouldNotBeNull().ShouldBe(SampleObject.Payload);
    }

    [Fact]
    public async Task Put_stores_an_empty_object()
    {
        // Arrange
        using var content = new MemoryStream();

        // Act
        await Subject.Store.Put(SampleObject.Request(content, SampleObject.Checksum([])) with { Length = 0 }, TestContext.Current.CancellationToken);

        // Assert
        Subject.StoredBytes(SampleObject.Key).ShouldNotBeNull().ShouldBeEmpty();
    }
}
