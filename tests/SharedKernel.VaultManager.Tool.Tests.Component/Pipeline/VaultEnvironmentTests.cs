
namespace SharedKernel.VaultManager.Tool.Tests.Component.Pipeline;

/// <summary>Tests the console-backed <see cref="VaultEnvironment"/>.</summary>
public sealed class VaultEnvironmentTests
{
    [Fact]
    public void FromConsole_reports_whether_input_is_a_terminal_and_uses_the_system_clock_without_prompting()
    {
        // Act
        var environment = VaultEnvironment.FromConsole();

        // Assert
        environment.IsInteractive.ShouldBe(!Console.IsInputRedirected);
        environment.Time.ShouldBeSameAs(TimeProvider.System);
    }
}
