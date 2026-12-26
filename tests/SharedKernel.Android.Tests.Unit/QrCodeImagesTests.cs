using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests the images of a list.</summary>
[Trait(TestTraitNames.CapabilityName, "QrCodes")]
public sealed class QrCodeImagesTests : IDisposable
{
    private readonly ImageDirectory _images = new();

    [Fact]
    public async Task A_preview_names_the_files_and_writes_nothing()
    {
        // Act
        var pending = await _images.Write(apply: false);

        // Assert
        pending.ShouldBe(["qr-installer.svg", "qr-list.svg"]);
        _images.Path.ShouldNotExistAsDirectory();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Written_files_are_current_and_belong_to_the_owner()
    {
        // Act
        _ = await _images.Write(apply: true);
        var pending = await _images.Write(apply: false);

        // Assert
        pending.ShouldBeEmpty();
        var path = Path.Combine(_images.Path, "qr-installer.svg");
        path.ShouldExistAsFile();
        File.GetUnixFileMode(path).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_file_that_others_can_read_is_written_again()
    {
        // Arrange
        _ = await _images.Write(apply: true);
        File.SetUnixFileMode(Path.Combine(_images.Path, "qr-list.svg"), UnixFileMode.UserRead | UnixFileMode.OtherRead);

        // Act
        var pending = await _images.Write(apply: true);

        // Assert
        pending.ShouldHaveSingleItem().ShouldBe("qr-list.svg");
    }

    [Theory]
    [InlineData("{", "documented form")]
    [InlineData("""{ "version": 2, "codes": [{ "name": "a", "url": "https://phone.example.invalid/" }] }""", "needs version 1")]
    [InlineData("""{ "version": 1, "codes": [] }""", "needs version 1")]
    [InlineData("""{ "version": 1, "codes": [null] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "../a", "url": "https://phone.example.invalid/" }] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "a", "url": "https://phone.example.invalid/\u00e9" }] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "a", "url": "http://phone.example.invalid/" }] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "a", "url": "https://user:secret@phone.example.invalid/" }] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "a", "url": "https://phone.example.invalid/a b" }] }""", "Code 1")]
    [InlineData("""{ "version": 1, "codes": [{ "name": "a", "url": "https://phone.example.invalid/" }, { "name": "a", "url": "https://phone.example.invalid/" }] }""", "Code 2")]
    public void An_invalid_list_is_refused_without_its_addresses(string json, string expected)
    {
        // Act
        Func<object?> act = () => QrCodeImages.Parse(Encoding.UTF8.GetBytes(json));
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("example.invalid", StringComparison.Ordinal);
        exception.InnerException.ShouldBeNull();
    }

    /// <inheritdoc />
    public void Dispose() => _images.Dispose();
}
