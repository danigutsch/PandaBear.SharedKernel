namespace SharedKernel.ConfigurationFiles.Tests.Unit;

/// <summary>Tests reading bounded, strict UTF-8 configuration text.</summary>
public sealed class ConfigurationTextFileTests
{
    [Fact]
    public async Task The_text_is_read_without_a_leading_byte_order_mark()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "site.yaml");
        await File.WriteAllBytesAsync(path, [0xEF, 0xBB, 0xBF, .. "version: 1\n"u8], TestContext.Current.CancellationToken);

        // Act
        var text = await ConfigurationTextFile.Read(path, "The declaration", 1024, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldBe("version: 1\n");
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused_by_its_description()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "site.yaml");
        await File.WriteAllTextAsync(path, new string('a', 2049), TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await ConfigurationTextFile.Read(path, "The declaration", 2048, TestContext.Current.CancellationToken);

        // Assert
        var declarationException = await read.ShouldThrow<FormatException>();
        declarationException.Message.ShouldBe("The declaration is larger than 2 KiB.");
    }

    [Fact]
    public async Task Invalid_utf8_is_refused_by_its_description()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "site.yaml");
        await File.WriteAllBytesAsync(path, [0x76, 0xFF, 0x0A], TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await ConfigurationTextFile.Read(path, "The credentials document", 1024, TestContext.Current.CancellationToken);

        // Assert
        var encodingException = await read.ShouldThrow<FormatException>();
        encodingException.Message.ShouldBe("The credentials document is not valid UTF-8.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task A_limit_that_is_not_whole_kibibytes_is_refused(int maxBytes)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "site.yaml");

        // Act
        Func<Task> read = async () => await ConfigurationTextFile.Read(path, "The declaration", maxBytes, TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
