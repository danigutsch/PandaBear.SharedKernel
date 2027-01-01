using System.Reflection;
using System.Reflection.Emit;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Tests how a tool names itself and its version in its requests.</summary>
public sealed class ToolUserAgentTests
{
    [Fact]
    public void The_version_has_no_build_metadata()
    {
        // Act
        var agent = ToolUserAgent.Create("some-tool", typeof(ToolUserAgentTests).Assembly).ToString();

        // Assert
        agent.ShouldStartWith("some-tool/", StringComparison.Ordinal);
        agent.ShouldNotContain("+", StringComparison.Ordinal);
    }

    [Fact]
    public void An_assembly_without_a_version_gives_zero()
    {
        // Arrange
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Unversioned"), AssemblyBuilderAccess.Run);

        // Act
        var agent = ToolUserAgent.Create("some-tool", assembly);

        // Assert
        agent.ToString().ShouldBe("some-tool/0");
    }
}
