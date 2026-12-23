using Microsoft.Playwright;
using SharedKernel.Testing.Playwright;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Tests that the Chromium probe installs a missing browser into an empty browser folder, leaves it alone when the installation
/// is turned off, and skips or fails when the installation cannot download.
/// </summary>
[TestScope(TestScope.System)]
[Collection("Environment variables")]
public sealed class ChromiumInstallationTests
{
    private const string BrowsersPathVariable = "PLAYWRIGHT_BROWSERS_PATH";
    private const string DownloadHostVariable = "PLAYWRIGHT_DOWNLOAD_HOST";
    private const string UnreachableHost = "http://127.0.0.1:1";

    [Fact(SkipType = typeof(BrowserDownload), SkipUnless = nameof(BrowserDownload.IsRequired), Skip = BrowserDownload.NotRequiredReason)]
    public static void Missing_browser_is_installed_and_launched()
    {
        // Arrange
        using var browsers = new TemporaryDirectory();
        using var path = new EnvironmentVariableScope(BrowsersPathVariable, browsers.Path);
        using var disabled = new EnvironmentVariableScope(Chromium.InstallDisabledVariable, null);

        // Act
        var launched = Chromium.Probe();

        // Assert
        launched.ShouldBeTrue("the probe installs the browser that the empty folder lacks and launches it");
        Directory.GetDirectories(browsers.Path, "chromium_headless_shell-*").ShouldNotBeEmpty();
        Directory.GetDirectories(browsers.Path, "chromium-*").ShouldBeEmpty("a headless launch needs only the headless shell");
    }

    [Fact]
    public static void Missing_browser_is_not_installed_when_the_installation_is_off()
    {
        // Arrange
        using var browsers = new TemporaryDirectory();
        using var path = new EnvironmentVariableScope(BrowsersPathVariable, browsers.Path);
        using var required = new EnvironmentVariableScope(Chromium.RequiredVariable, null);
        using var disabled = new EnvironmentVariableScope(Chromium.InstallDisabledVariable, "true");

        // Act
        var launched = Chromium.Probe();

        // Assert
        launched.ShouldBeFalse("the browser folder is empty and nothing may fill it");
        Directory.GetFileSystemEntries(browsers.Path).ShouldBeEmpty("the installer did not run");
    }

    [Fact]
    public static void Failed_installation_skips_when_the_run_does_not_require_the_browser()
    {
        // Arrange
        using var browsers = new TemporaryDirectory();
        using var path = new EnvironmentVariableScope(BrowsersPathVariable, browsers.Path);
        using var host = new EnvironmentVariableScope(DownloadHostVariable, UnreachableHost);
        using var required = new EnvironmentVariableScope(Chromium.RequiredVariable, null);
        using var disabled = new EnvironmentVariableScope(Chromium.InstallDisabledVariable, null);

        // Act
        var launched = Chromium.Probe();

        // Assert
        launched.ShouldBeFalse("the download host refuses the connection");
        Directory.GetFileSystemEntries(browsers.Path).ShouldNotBeEmpty("the installer ran and left its registry entries");
    }

    [Fact]
    public static void Failed_installation_fails_with_the_installer_output_when_the_run_requires_the_browser()
    {
        // Arrange
        using var browsers = new TemporaryDirectory();
        using var path = new EnvironmentVariableScope(BrowsersPathVariable, browsers.Path);
        using var host = new EnvironmentVariableScope(DownloadHostVariable, UnreachableHost);
        using var required = new EnvironmentVariableScope(Chromium.RequiredVariable, "true");
        using var disabled = new EnvironmentVariableScope(Chromium.InstallDisabledVariable, null);

        // Act
        var failure = Record.Exception(() => Chromium.Probe());

        // Assert
        var exception = failure.ShouldBeOfType<PlaywrightException>();
        exception.Message.ShouldStartWith("Installing Chromium failed with exit code 1", StringComparison.Ordinal);
        exception.Message.ShouldContain("ECONNREFUSED", StringComparison.Ordinal);
        exception.InnerException.ShouldBeOfType<PlaywrightException>().Message.ShouldContain("Executable doesn't exist", StringComparison.Ordinal);
    }
}
