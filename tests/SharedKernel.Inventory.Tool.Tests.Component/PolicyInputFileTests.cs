using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how a file named on the command line is read.</summary>
public sealed class PolicyInputFileTests
{
    [Fact]
    public async Task Standard_input_is_read_only_when_it_is_allowed_and_is_bounded_too()
    {
        // Act
        var bytes = await PolicyInputFile.Read("-", true, TestContext.Current.CancellationToken, () => new MemoryStream(Encoding.UTF8.GetBytes("{}")));

        // Assert
        Encoding.UTF8.GetString(bytes).ShouldBe("{}");
        var exception = await ShouldAssertionExtensions.ShouldThrow<InputFileException>(async () => await PolicyInputFile.Read("-", true, TestContext.Current.CancellationToken, () => new MemoryStream(new byte[8 * 1024 * 1024 + 1])));
        exception.Message.ShouldBe("The file is larger than 8 MiB.");
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<IOException>(async () => await PolicyInputFile.Read("-", false, TestContext.Current.CancellationToken, () => new MemoryStream()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("directory")]
    public async Task A_path_that_cannot_be_read_is_refused_without_the_framework_message(string kind)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(kind);
        using var directory = new TemporaryDirectory();
        var path = kind.Length == 0 ? kind : directory.Path;

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InputFileException>(async () => await PolicyInputFile.Read(path, false, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("The file cannot be read.");
    }
}
