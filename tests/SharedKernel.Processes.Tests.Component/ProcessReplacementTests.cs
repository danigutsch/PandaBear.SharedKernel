using System.ComponentModel;
using System.Runtime.Versioning;

namespace SharedKernel.Processes.Tests.Component;

/// <summary>
/// Tests the refusals and the failure of <see cref="ProcessReplacement"/>, after which this process goes on. The component tests of the
/// workstation tool replace a real process.
/// </summary>
[SupportedOSPlatform("linux")]
[Trait(TestTraitNames.CapabilityName, "Processes")]
public sealed class ProcessReplacementTests
{
    private const int NoSuchFile = 2;

    private static readonly Dictionary<string, string?> NoVariables = [];

    [LinuxFact]
    public void A_program_that_does_not_exist_fails_with_the_error_of_the_system()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var program = Path.Combine(directory.Path, "missing");
        Action replace = () => ProcessReplacement.ForwardArguments(program, 0, NoVariables, ownerOnlyFiles: true);

        // Act
        var exception = replace.ShouldThrow<Win32Exception>();

        // Assert
        exception.NativeErrorCode.ShouldBe(NoSuchFile);
        exception.Message.ShouldStartWith($"Failed to start {program}: ", StringComparison.Ordinal);
    }

    [LinuxFact]
    public void A_failed_replacement_keeps_the_file_mask_of_this_process()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var before = Path.Combine(directory.Path, "before");
        var after = Path.Combine(directory.Path, "after");
        File.WriteAllText(before, string.Empty);
        Action replace = () => ProcessReplacement.ForwardArguments(Path.Combine(directory.Path, "missing"), 0, NoVariables, ownerOnlyFiles: true);

        // Act
        replace.ShouldThrow<Win32Exception>();

        // Assert
        File.WriteAllText(after, string.Empty);
        File.GetUnixFileMode(after).ShouldBe(File.GetUnixFileMode(before));
    }

    [LinuxTheory]
    [InlineData("program")]
    [InlineData("bin/program")]
    [InlineData("/bin/pro\0gram")]
    public void A_program_without_an_absolute_path_is_refused(string program)
    {
        // Arrange
        Action replace = () => ProcessReplacement.ForwardArguments(program, 0, NoVariables);

        // Act
        var exception = replace.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("program");
    }

    [LinuxTheory]
    [InlineData(-1)]
    [InlineData(100000)]
    public void A_count_that_this_process_does_not_have_is_refused(int argumentCount)
    {
        // Arrange
        Action replace = () => ProcessReplacement.ForwardArguments("/nonexistent/program", argumentCount, NoVariables);

        // Act
        var exception = replace.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("argumentCount");
    }

    [LinuxTheory]
    [InlineData("", "value")]
    [InlineData("NAME=X", "value")]
    [InlineData("NA\0ME", "value")]
    [InlineData("NAME", "a\0b")]
    public void A_variable_that_cannot_be_set_is_refused(string name, string value)
    {
        // Arrange
        Dictionary<string, string?> environment = new() { [name] = value };
        Action replace = () => ProcessReplacement.ForwardArguments("/nonexistent/program", 0, environment);

        // Act
        var exception = replace.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("environment");
    }
}
