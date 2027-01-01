namespace SharedKernel.Processes.Tests.Component;

/// <summary>Tests the command that starts the running program again.</summary>
[Trait(TestTraitNames.CapabilityName, "Processes")]
public sealed class CurrentProgramTests
{
    [Theory]
    [InlineData("/usr/share/dotnet/dotnet", "/usr/share/dotnet/dotnet /tool/Example.Tool.dll")]
    [InlineData("/tool/example", "/tool/example")]
    public void A_program_starts_itself_again_also_as_a_local_tool(string process, string expected)
    {
        // Act
        var command = CurrentProgram.Command("Example.Tool", process, "/tool");

        // Assert
        string.Join(' ', command).Replace('\\', '/').ShouldBe(expected);
    }

    [Fact]
    public void An_unknown_path_of_the_program_is_refused()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => CurrentProgram.Command("Example.Tool", null, "/tool"));

        // Assert
        exception.Message.ShouldBe("The path of this program is unknown.");
    }
}
