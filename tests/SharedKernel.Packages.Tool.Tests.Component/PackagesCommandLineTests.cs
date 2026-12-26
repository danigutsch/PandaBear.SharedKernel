using System.CommandLine;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests how the tool ends when the host cannot run a command.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackagesCommandLineTests
{
    [Fact]
    public async Task A_platform_without_the_file_status_ends_with_a_reason()
    {
        // Arrange
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        var parsed = new RootCommand().Parse([]);
        parsed.InvocationConfiguration.Output = output;
        parsed.InvocationConfiguration.Error = error;

        // Act
        var exitCode = await PackagesCommandLine.Execute(parsed, static (_, _) => throw new PlatformNotSupportedException("The C library has no statx."));

        // Assert
        exitCode.ShouldBe(2);
        output.ToString().ShouldBe(string.Empty);
        error.ToString().ShouldBe("The C library has no statx.\n");
    }
}
