using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tests the bounded reads that take the place of the whole-file reads of <see cref="File"/>.</summary>
public sealed class BoundedReaderTextTests
{
    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    public async Task Text_is_decoded_as_the_framework_decodes_it(string encoding)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "notes.md");
        await File.WriteAllTextAsync(path, "Olá, 世界\r\n", Encoding.GetEncoding(encoding), ct);
        Func<string, int, string> read = BoundedReader.ReadAllText;

        // Act
        var blocking = read(path, 100);
        var awaited = await BoundedReader.ReadAllText(path, 100, ct);

        // Assert
        blocking.ShouldBe("Olá, 世界\r\n");
        awaited.ShouldBe(blocking);
    }

    [Fact]
    public async Task Bytes_up_to_the_limit_are_read()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "data.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3], ct);
        Func<string, int, byte[]> read = BoundedReader.ReadAllBytes;

        // Act
        var blocking = read(path, 3);
        var awaited = await BoundedReader.ReadAllBytes(path, 3, ct);

        // Assert
        blocking.ShouldBe(new byte[] { 1, 2, 3 });
        awaited.ShouldBe(blocking);
    }

    [Fact]
    public async Task A_file_over_the_limit_fails_with_an_error_that_names_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "data.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3], ct);

        // Act
        var blocking = ShouldAssertionExtensions.ShouldThrow<IOException>(() => BoundedReader.ReadAllText(path, 2));
        var awaited = await ShouldAssertionExtensions.ShouldThrow<IOException>(async () => await BoundedReader.ReadAllText(path, 2, ct));

        // Assert
        blocking.Message.ShouldBe($"The file '{path}' has more than 2 bytes.");
        awaited.Message.ShouldBe(blocking.Message);
    }

    [Fact]
    public void A_stream_that_hides_its_length_is_refused_when_it_passes_the_limit()
    {
        // Arrange
        using var source = new NonSeekableStream([1, 2, 3]);
        Func<Stream, int, byte[]?> read = BoundedReader.ReadToEnd;

        // Act
        var content = read(source, 2);

        // Assert
        content.ShouldBeNull();
    }

    [Fact]
    public async Task A_text_reader_within_the_limit_is_read_to_its_end()
    {
        // Arrange
        using var reader = new StringReader("abc");

        // Act
        var text = await BoundedReader.ReadAllText(reader, 3, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldBe("abc");
    }

    [Fact]
    public async Task A_text_reader_over_the_limit_is_drained_before_the_failure()
    {
        // Arrange
        using var reader = new StringReader(new string('a', 200_000));

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<IOException>(async () =>
            await BoundedReader.ReadAllText(reader, 100_000, TestContext.Current.CancellationToken));

        // Assert
        failure.Message.ShouldBe("The text has more than 100000 characters.");
        reader.Peek().ShouldBe(-1, "a process that writes the text must not block on a full pipe");
    }
}
