namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests the environment of a program with the name rules of each platform.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretRun")]
public sealed class RunEnvironmentTests
{
    [Fact]
    public void Names_that_differ_in_case_only_are_one_variable_where_the_platform_ignores_case()
    {
        // Arrange
        var directory = Path.GetFullPath("bin");
        RunSettings settings = new()
        {
            Secret = "a.sops.json#key",
            IdentityPath = "/keys/id.txt",
            Program = "/bin/client",
            VariableNames = ["CLIENT_KEY", "client_key"],
            PassedVariableNames = ["Path"],
            HostEnvironment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Path"] = $"relative{Path.PathSeparator}{directory}" },
        };

        // Act
        var environment = RunEnvironment.Create(settings, "value", StringComparer.OrdinalIgnoreCase);

        // Assert
        environment.Count.ShouldBe(2);
        environment["PATH"].ShouldBe(directory);
        environment["CLIENT_KEY"].ShouldBe("value");
    }
}
