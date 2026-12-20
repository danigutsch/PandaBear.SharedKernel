using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal validator entry point and private input boundaries.</summary>
public sealed class HomeAssistantCommandTests
{
    [Theory]
    [InlineData("registry.test/automation:latest")]
    [InlineData("--privileged")]
    public async Task Refuses_mutable_images_before_reading_any_site_inputs(string image)
    {
        // Act
        var result = await Invoke("home-assistant", "validate", "--image", image, "--configuration", "private-config", "--http-settings", "private-http");

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("digest", StringComparison.Ordinal);
        result.Error.ShouldNotContain("private-config", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    [InlineData(1048577, 2)]
    [InlineData(1, 131073)]
    public async Task Refuses_empty_or_oversized_site_inputs(int configurationSize, int settingsSize)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var configuration = Path.Join(root.Path, "configuration.yaml");
        var settings = Path.Join(root.Path, "settings.json");
        await File.WriteAllBytesAsync(configuration, new byte[configurationSize], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(settings, new byte[settingsSize], TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("home-assistant", "validate", "--image", "registry.test/ha@sha256:" + new string('b', 64), "--configuration", configuration, "--http-settings", settings);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("empty or exceed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_input_is_reported_without_revealing_the_local_filename()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var missing = Path.Join(root.Path, "sensitive-site-file");

        // Act
        var result = await Invoke("home-assistant", "validate", "--image", "registry.test/ha@sha256:" + new string('b', 64), "--configuration", missing, "--http-settings", missing);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("could not be used", StringComparison.Ordinal);
        result.Error.ShouldNotContain("sensitive-site-file", StringComparison.Ordinal);
    }
}
