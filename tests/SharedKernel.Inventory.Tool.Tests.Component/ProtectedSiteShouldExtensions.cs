namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions about what a protected-site command touched.</summary>
internal static class ProtectedSiteShouldExtensions
{
    /// <summary>Verifies that the command neither read a credential nor sent a request.</summary>
    /// <param name="run">The site run to inspect.</param>
    public static void ShouldNotHaveReadOrSent(this ProtectedSiteRun run)
    {
        run.Reads.ShouldBe(0);
        run.Requests.ShouldBe(0);
    }
}
