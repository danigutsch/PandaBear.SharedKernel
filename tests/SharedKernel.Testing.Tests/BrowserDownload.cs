using SharedKernel.Testing.Playwright;

namespace SharedKernel.Testing.Tests;

/// <summary>Reports whether the run may download a browser, which only a run that requires browser tests does.</summary>
public static class BrowserDownload
{
    /// <summary>The skip reason of a test that downloads a browser in a run that does not require browser tests.</summary>
    public const string NotRequiredReason = "The test downloads Chromium; set " + Chromium.RequiredVariable + "=true to run it.";

    /// <summary>Gets a value indicating whether <see cref="Chromium.RequiredVariable"/> is <c>true</c>.</summary>
    public static bool IsRequired =>
        string.Equals(Environment.GetEnvironmentVariable(Chromium.RequiredVariable), "true", StringComparison.OrdinalIgnoreCase);
}
