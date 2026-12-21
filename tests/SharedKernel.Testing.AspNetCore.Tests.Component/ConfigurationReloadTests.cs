namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>
/// Tests that the test hosts do not watch configuration files: one file watcher per file and host exhausts the per-user inotify limit when
/// many test hosts run in parallel.
/// </summary>
public sealed class ConfigurationReloadTests
{
    [Fact]
    public void A_web_application_test_host_does_not_reload_configuration_files()
    {
        // Arrange
        using var factory = WebApplicationTestHost.Create<Program>();

        // Act
        var services = factory.Services;

        // Assert
        services.ShouldNotWatchConfigurationFiles();
    }

    [Fact]
    public async Task A_kestrel_test_host_does_not_reload_configuration_files()
    {
        // Arrange
        await using var host = KestrelTestHost.Start<Program>();

        // Act
        var services = host.Services;

        // Assert
        services.ShouldNotWatchConfigurationFiles();
    }
}
