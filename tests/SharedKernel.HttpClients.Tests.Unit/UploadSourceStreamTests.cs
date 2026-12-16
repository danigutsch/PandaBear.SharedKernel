using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that a failed read of an upload source is told apart from a failed request.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class UploadSourceStreamTests
{
    [Fact]
    public async Task A_read_passes_the_bytes_of_the_source_through()
    {
        // Arrange
        await using var stream = new UploadSourceStream(new MemoryStream([1, 2, 3]));
        var buffer = new byte[3];

        // Act
        var read = await stream.ReadAsync(buffer.AsMemory(), TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(3);
        buffer.ShouldBe([1, 2, 3]);
        stream.CanRead.ShouldBeTrue();
        stream.CanSeek.ShouldBeTrue();
        stream.Length.ShouldBe(3);
    }

    [Fact]
    public async Task A_failed_async_read_becomes_a_not_supported_exception_that_names_the_original()
    {
        // Arrange
        var failure = new IOException("disk");
        await using var stream = new UploadSourceStream(new FailingUploadSource(failure));

        // Act
        var read = async () => await stream.ReadAsync(new byte[2].AsMemory(), TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<NotSupportedException>();
        UploadSourceStream.TryGetReadFailure(exception, out var found).ShouldBeTrue();
        found.ShouldBeSameAs(failure);
    }

    [Fact]
    public void A_failed_array_read_that_blocks_becomes_a_not_supported_exception_that_names_the_original()
    {
        // Arrange
        var failure = new IOException("disk");
        using var stream = new UploadSourceStream(new FailingUploadSource(failure));

        // Act
        Func<object?> read = () => stream.Read(new byte[2], 0, 2);

        // Assert
        var exception = read.ShouldThrow<NotSupportedException>();
        UploadSourceStream.TryGetReadFailure(exception, out var found).ShouldBeTrue();
        found.ShouldBeSameAs(failure);
    }

    [Fact]
    public void A_failed_span_read_that_blocks_becomes_a_not_supported_exception_that_names_the_original()
    {
        // Arrange
        var failure = new IOException("disk");
        using var stream = new UploadSourceStream(new FailingUploadSource(failure));

        // Act
        Func<object?> read = () => stream.Read(new byte[2].AsSpan());

        // Assert
        var exception = read.ShouldThrow<NotSupportedException>();
        UploadSourceStream.TryGetReadFailure(exception, out var found).ShouldBeTrue();
        found.ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task A_canceled_read_stays_a_cancellation()
    {
        // Arrange
        await using var stream = new UploadSourceStream(new FailingUploadSource(new IOException("canceled")));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var read = async () => await stream.ReadAsync(new byte[2].AsMemory(), cancellation.Token);

        // Assert
        await read.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public void An_exception_from_elsewhere_has_no_read_failure()
    {
        // Arrange
        var exception = new NotSupportedException("other");

        // Act
        var found = UploadSourceStream.TryGetReadFailure(exception, out var failure);

        // Assert
        found.ShouldBeFalse();
        failure.ShouldBeNull();
    }

    [Fact]
    public void Seeking_writing_and_disposing_reach_the_source()
    {
        // Arrange
        var source = new MemoryStream();
        var stream = new UploadSourceStream(source);

        // Act
        stream.SetLength(4);
        stream.Write([9, 8], 0, 2);
        stream.Position = 0;
        var seek = stream.Seek(1, SeekOrigin.Begin);
        stream.Flush();
        stream.Dispose();

        // Assert
        seek.ShouldBe(1);
        stream.CanWrite.ShouldBeFalse();
        source.CanRead.ShouldBeFalse();
    }

    [Fact]
    public void A_missing_source_is_refused()
    {
        // Arrange / Act
        var create = () => new UploadSourceStream(null!);

        // Assert
        create.ShouldThrow<ArgumentNullException>();
    }
}
