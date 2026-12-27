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
        Func<Task> oversized = async () => await PolicyInputFile.Read("-", true, TestContext.Current.CancellationToken, () => new MemoryStream(new byte[8 * 1024 * 1024 + 1]));
        var exception = await oversized.ShouldThrow<InputFileException>();
        exception.Message.ShouldBe("The file is larger than 8 MiB.");
        Func<Task> refused = async () => await PolicyInputFile.Read("-", false, TestContext.Current.CancellationToken, () => new MemoryStream());
        await refused.ShouldThrowAssignableTo<IOException>();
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
        Func<Task> unreadable = async () => await PolicyInputFile.Read(path, false, TestContext.Current.CancellationToken);
        var exception = await unreadable.ShouldThrow<InputFileException>();

        // Assert
        exception.Message.ShouldBe("The file cannot be read.");
    }
}
