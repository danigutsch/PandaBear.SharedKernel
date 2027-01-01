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

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<Win32Exception>(() => ProcessReplacement.ForwardArguments(program, 0, NoVariables, ownerOnlyFiles: true));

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

        // Act
        ShouldAssertionExtensions.ShouldThrow<Win32Exception>(() => ProcessReplacement.ForwardArguments(Path.Combine(directory.Path, "missing"), 0, NoVariables, ownerOnlyFiles: true));

        // Assert
        File.WriteAllText(after, string.Empty);
        File.GetUnixFileMode(after).ShouldBe(File.GetUnixFileMode(before));
    }

    [LinuxFact]
    public async Task A_failed_replacement_leaves_writes_to_a_closed_pipe_an_error_of_this_process()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var program = Path.Combine(directory.Path, "missing");
        using var writer = new ClosedPipeWriter();

        // Act
        var writes = writer.WriteUntilStopped(TestContext.Current.CancellationToken);
        for (var attempt = 0; attempt < 5000; attempt++)
        {
            ShouldAssertionExtensions.ShouldThrow<Win32Exception>(() => ProcessReplacement.ForwardArguments(program, 0, NoVariables));
        }

        writer.Stop();
        var failures = await writes;

        // Assert
        failures.ShouldBeGreaterThan(0, "the signal of a closed pipe must not end the process that stays");
    }

    [LinuxTheory]
    [InlineData("program")]
    [InlineData("bin/program")]
    [InlineData("/bin/pro\0gram")]
    public void A_program_without_an_absolute_path_is_refused(string program)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>(() => ProcessReplacement.ForwardArguments(program, 0, NoVariables));

        // Assert
        exception.ParamName.ShouldBe("program");
    }

    [LinuxTheory]
    [InlineData(-1)]
    [InlineData(100000)]
    public void A_count_that_this_process_does_not_have_is_refused(int argumentCount)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>(() => ProcessReplacement.ForwardArguments("/nonexistent/program", argumentCount, NoVariables));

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

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>(() => ProcessReplacement.ForwardArguments("/nonexistent/program", 0, environment));

        // Assert
        exception.ParamName.ShouldBe("environment");
    }
}
