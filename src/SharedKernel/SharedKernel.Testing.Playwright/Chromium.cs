using Microsoft.Playwright;

namespace SharedKernel.Testing.Playwright;

/// <summary>
/// Reports whether the Playwright Chromium browser can be launched, for xUnit <c>SkipUnless</c> conditions, and launches it for
/// tests that need a real page. Mark such a test <see cref="ChromiumFactAttribute"/> or <see cref="ChromiumTheoryAttribute"/>,
/// which skip with <see cref="NotInstalledReason"/> unless <see cref="IsInstalled"/>.
/// </summary>
public static class Chromium
{
    /// <summary>
    /// The skip reason of a browser test that cannot run because Chromium cannot be launched and was not installed on demand.
    /// </summary>
    public const string NotInstalledReason =
        "The Playwright Chromium browser cannot be launched. A missing browser is installed on first use unless "
        + InstallDisabledVariable + "=true; when that is off or failed, run dotnet ci install-playwright.";

    /// <summary>
    /// The environment variable that, set to <c>true</c>, makes a missing or broken browser fail the tests instead of skipping them,
    /// for a run that installed Chromium on purpose.
    /// </summary>
    public const string RequiredVariable = "REQUIRE_BROWSER_TESTS";

    /// <summary>
    /// The environment variable that, set to <c>true</c>, keeps <see cref="IsInstalled"/> from installing a missing Chromium, for
    /// a machine that must not download it.
    /// </summary>
    public const string InstallDisabledVariable = "SKIP_BROWSER_INSTALL";

    private static readonly Lazy<bool> Available = new(Probe);

    /// <summary>
    /// Gets a value indicating whether Chromium can be launched. The first read launches it once for the test run; when the
    /// browser executable is missing, it first installs the Chromium of the referenced Playwright version, unless
    /// <see cref="InstallDisabledVariable"/> is <c>true</c>. When <see cref="RequiredVariable"/> is <c>true</c>, a failed launch
    /// or installation throws a <see cref="PlaywrightException"/> instead.
    /// </summary>
    /// <exception cref="PlaywrightException">
    /// Chromium cannot be launched or installed and <see cref="RequiredVariable"/> is <c>true</c>.
    /// </exception>
    public static bool IsInstalled => Available.Value;

    /// <summary>Starts Playwright and a headless Chromium without its own sandbox, which an application started by the test does not need.</summary>
    /// <returns>The Playwright instance and the browser; the caller disposes both.</returns>
    /// <exception cref="PlaywrightException">Chromium cannot be launched.</exception>
    public static async Task<(IPlaywright Playwright, IBrowser Browser)> Launch()
    {
        var playwright = await Microsoft.Playwright.Playwright.CreateAsync().ConfigureAwait(false);
        try
        {
            var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Args = ["--no-sandbox"] }).ConfigureAwait(false);
            return (playwright, browser);
        }
        catch
        {
            playwright.Dispose();
            throw;
        }
    }

    private static bool BrowserRequired => IsTrue(RequiredVariable);

    private static bool InstallDisabled => IsTrue(InstallDisabledVariable);

    /// <summary>
    /// Launches Chromium once, without the cache of <see cref="IsInstalled"/>. When the launch fails because the browser
    /// executable is missing and <see cref="InstallDisabledVariable"/> is not <c>true</c>, installs Chromium and launches again.
    /// </summary>
    /// <returns>Whether Chromium launched.</returns>
    /// <exception cref="PlaywrightException">
    /// Chromium cannot be launched or installed and <see cref="RequiredVariable"/> is <c>true</c>.
    /// </exception>
    internal static bool Probe()
    {
        try
        {
            try
            {
                LaunchAndClose();
            }
            catch (PlaywrightException missing) when (IsMissingExecutable(missing) && !InstallDisabled)
            {
                Install(missing);
                LaunchAndClose();
            }

            return true;
        }
        catch (PlaywrightException) when (!BrowserRequired)
        {
            return false;
        }
    }

    private static bool IsTrue(string variable) =>
        string.Equals(Environment.GetEnvironmentVariable(variable), "true", StringComparison.OrdinalIgnoreCase);

    // WHY: Playwright reports a missing browser only through this message, which its own driver also matches; a launch that
    // fails for another reason, such as missing operating system libraries, must not start a download on every run.
    private static bool IsMissingExecutable(PlaywrightException failure) =>
        failure.Message.Contains("Executable doesn't exist", StringComparison.Ordinal);

    private static void LaunchAndClose() =>
        Task.Run(static async () =>
        {
            var (playwright, browser) = await Launch().ConfigureAwait(false);
            await browser.DisposeAsync().ConfigureAwait(false);
            playwright.Dispose();
        }).GetAwaiter().GetResult();

    // WHY: RunWithResult captures the installer's output; Program.Main lets the installer write to the test host's own
    // standard streams. The installer takes a lock on the browser folder, so test processes that start together install once.
    // Launch starts a headless browser, which Playwright runs from the headless shell alone, so the full browser is left out.
    private static void Install(PlaywrightException missing)
    {
        var result = new Program().RunWithResult(["install", "chromium", "--only-shell"]);
        if (result.ExitCode != 0)
        {
            throw new PlaywrightException($"Installing Chromium failed with exit code {result.ExitCode}: {result.StandardError}", missing);
        }
    }
}
