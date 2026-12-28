namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Checks which variables of this process a Podman program gets that something other than the sandbox starts.</summary>
public sealed class PodmanEnvironmentTests
{
    [Fact]
    public void Podman_gets_the_kept_variables_that_this_process_has_and_no_settings_file_of_the_machine()
    {
        // Arrange
        var here = PodmanEnvironment.Kept
            .Where(static name => Environment.GetEnvironmentVariable(name) is not null)
            .ToDictionary(static name => name, static name => Environment.GetEnvironmentVariable(name)!, StringComparer.Ordinal);

        // Act
        var variables = PodmanEnvironment.OfThisProcess();

        // Assert
        variables.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe([.. here.Keys.Append("CONTAINERS_CONF").Order(StringComparer.Ordinal)]);
        variables.Where(static variable => variable.Key != "CONTAINERS_CONF").OrderBy(static variable => variable.Key, StringComparer.Ordinal).ToArray()
            .ShouldBe([.. here.OrderBy(static variable => variable.Key, StringComparer.Ordinal)]);
        variables["CONTAINERS_CONF"].ShouldBe("/dev/null");
        variables.Keys.ShouldContain("PATH");
    }
}
