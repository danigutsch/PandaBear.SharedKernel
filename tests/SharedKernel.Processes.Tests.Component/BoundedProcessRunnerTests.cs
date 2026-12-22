using System.ComponentModel;
using System.Diagnostics;

namespace SharedKernel.Processes.Tests.Component;

/// <summary>Tests the bounded runner with real child processes.</summary>
[Trait(TestTraitNames.CategoryName, TestTraitValues.SecurityCategory)]
[Trait(TestTraitNames.ScopeName, "component")]
public sealed class BoundedProcessRunnerTests
{
    [LinuxFact]
    public async Task Collects_the_output_and_exit_code()
    {
        // Arrange
        var startInfo = ShellStartInfo.Create("echo out; echo warn >&2; exit 3");

        // Act
        var output = await new BoundedProcessRunner().Run(startInfo, null, TestContext.Current.CancellationToken);

        // Assert
        output.ExitCode.ShouldBe(3);
        output.StandardOutput.ShouldBe("out\n");
        output.StandardError.ShouldBe("warn\n");
        startInfo.RedirectStandardOutput.ShouldBeTrue("The runner redirects the streams it captures.");
    }

    [LinuxFact]
    public async Task Forwards_each_line_and_keeps_no_output()
    {
        // Arrange
        using var forward = new InvariantStringWriter();

        // Act
        var output = await new BoundedProcessRunner().Run(ShellStartInfo.Create("echo first; echo second"), forward, TestContext.Current.CancellationToken);

        // Assert
        output.ExitCode.ShouldBe(0);
        output.StandardOutput.ShouldBeEmpty();
        forward.ToString().ShouldBe("first\n" + "second\n");
    }

    [LinuxFact]
    public async Task Endless_forwarded_output_still_ends_at_the_output_limit()
    {
        // Arrange
        // Act
        Func<Task> run = async () => await new BoundedProcessRunner().Run(ShellStartInfo.Create("yes"), TextWriter.Null, TestContext.Current.CancellationToken);

        // Assert
        var exception = await run.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("more output than the limit", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_relative_file_name_is_rejected_before_anything_starts()
    {
        // Act
        Func<Task> run = async () => await new BoundedProcessRunner().Run(new ProcessStartInfo("git"), null, TestContext.Current.CancellationToken);

        // Assert
        await run.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public async Task A_missing_executable_is_reported_with_its_file_name_and_reason()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var missing = Path.Combine(directory.Path, "missing-sharedkernel-command");

        // Act
        Func<Task> run = async () => await new BoundedProcessRunner().Run(new ProcessStartInfo(missing), null, TestContext.Current.CancellationToken);

        // Assert
        var exception = await run.ShouldThrow<InvalidOperationException>();
        exception.InnerException.ShouldBeOfType<Win32Exception>();
        exception.Message.ShouldBe($"Failed to start {missing}: {exception.InnerException.ShouldNotBeNull().Message}");
    }
}
