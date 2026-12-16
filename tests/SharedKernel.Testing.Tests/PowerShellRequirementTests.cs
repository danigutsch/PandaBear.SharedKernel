namespace SharedKernel.Testing.Tests;

/// <summary>Tests that a missing <c>pwsh</c> fails instead of skipping when the run requires the <c>powershell</c> capability.</summary>
[TestScope(TestScope.Unit)]
[Collection("Environment variables")]
public sealed class PowerShellRequirementTests
{
    [Fact]
    public static void Missing_pwsh_fails_with_the_skip_reason_when_the_run_requires_it()
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(HostCapabilities.RequiredVariable, PowerShell.Capability);

        // Act
        var failure = Record.Exception(() => PowerShell.IsAvailable);

        // Assert
        if (failure is null)
        {
            PowerShell.IsAvailable.ShouldBeTrue("a host that has pwsh reports it whether or not the run requires it");
            return;
        }

        failure.ShouldBeOfType<InvalidOperationException>().Message.ShouldStartWith(PowerShell.UnavailableReason, StringComparison.Ordinal);
    }

    [Fact]
    public static void Missing_pwsh_skips_when_the_run_does_not_require_it()
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(HostCapabilities.RequiredVariable, null);

        // Act
        var available = Record.Exception(() => PowerShell.IsAvailable);

        // Assert
        available.ShouldBeNull("without the requirement the probe answers instead of throwing");
    }
}
