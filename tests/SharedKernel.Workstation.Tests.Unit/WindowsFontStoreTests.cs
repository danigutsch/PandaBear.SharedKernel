using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests <see cref="WindowsFontStore"/> on Windows below a registry key of its own, which it removes.</summary>
[Trait(TestTraitNames.CapabilityName, "Fonts")]
[SupportedOSPlatform("windows")]
public sealed class WindowsFontStoreTests : IDisposable
{
    private readonly string _key = $@"Software\SharedKernel.Tests\{Guid.NewGuid():N}";

    [WindowsFact]
    public void A_registered_font_is_found_by_its_entry()
    {
        // Arrange
        WindowsFontStore store = new() { Key = _key };
        var file = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");

        // Act
        store.Register("Example (TrueType)", file);

        // Assert
        store.Registered("Example (TrueType)").ShouldBe(file);
        store.Registered("Other (TrueType)").ShouldBeNull();
    }

    [WindowsFact]
    public void A_file_that_is_no_font_is_refused()
    {
        // Arrange
        WindowsFontStore store = new() { Key = _key };
        using TemporaryDirectory directory = new();
        var file = Path.Join(directory.Path, "Example.ttf");
        File.WriteAllText(file, "no font");

        // Act
        var register = () => store.Register("Example (TrueType)", file);

        // Assert
        register.ShouldThrow<InvalidOperationException>().Message.ShouldBe($"Windows does not accept {file} as a font.");
        store.Registered("Example (TrueType)").ShouldBeNull();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        }
    }
}
