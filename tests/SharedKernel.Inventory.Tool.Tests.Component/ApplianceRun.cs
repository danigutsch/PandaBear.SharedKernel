namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one command against the appliance, together with the grants that were still outstanding after it.</summary>
/// <param name="exitCode">The exit code.</param>
/// <param name="output">The text that the test reads as output.</param>
/// <param name="screening">What was visible to a reader and what must not appear in it.</param>
/// <param name="outstanding">The grants that the appliance had not revoked after the command.</param>
/// <param name="revocationRefused">Whether the appliance refused to revoke grants.</param>
internal sealed class ApplianceRun(int exitCode, string output, Screening screening, IReadOnlyList<FakeHomeAssistantGrant> outstanding, bool revocationRefused)
    : ScreenedRun(exitCode, output, string.Empty, screening)
{
    /// <summary>Asserts that the command left no grant outstanding, unless the appliance refused to revoke.</summary>
    public void ShouldHaveRevokedEveryGrant()
    {
        if (!revocationRefused)
        {
            outstanding.ShouldBeEmpty();
        }
    }
}
