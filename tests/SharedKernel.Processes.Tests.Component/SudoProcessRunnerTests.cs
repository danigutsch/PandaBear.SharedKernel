using System.Diagnostics;

namespace SharedKernel.Processes.Tests.Component;

/// <summary>Tests how <see cref="SudoProcessRunner"/> starts elevated programs and forgets the cached credentials.</summary>
[Trait(TestTraitNames.CapabilityName, "Processes")]
public sealed class SudoProcessRunnerTests
{
    private static readonly ProcessOutput Success = new(0, string.Empty);

    [Fact]
    public async Task A_program_runs_through_sudo_with_only_the_fixed_environment()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner);

        // Act
        await runner.Run(new ProcessStartInfo("/usr/bin/example", ["install", "two words"]), null, TestContext.Current.CancellationToken);

        // Assert
        var run = inner.Runs.ShouldHaveSingleItem();
        run.FileName.ShouldBe("/usr/bin/sudo");
        run.Arguments.ShouldBe(
            ["--", "/usr/bin/env", "-i", "PATH=/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL=C", "/usr/bin/example", "install", "two words"]);
    }

    [Fact]
    public async Task The_variables_of_the_caller_follow_the_fixed_ones()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner, new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" });

        // Act
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Assert
        inner.Runs.ShouldHaveSingleItem().Arguments.ShouldBe(
            ["--", "/usr/bin/env", "-i", "PATH=/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL=C", "DEBIAN_FRONTEND=noninteractive", "/usr/bin/example"]);
    }

    [Fact]
    public async Task A_non_interactive_runner_makes_sudo_fail_instead_of_asking_for_a_password()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner) { NonInteractive = true };

        // Act
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Assert
        inner.Runs.ShouldHaveSingleItem().Arguments.Take(2).ShouldBe(["-n", "--"]);
    }

    [Theory]
    [InlineData("example")]
    [InlineData("bin/example")]
    [InlineData("")]
    [InlineData("/opt/a=b/example")]
    [InlineData("/usr/bin/example=")]
    public async Task A_program_that_is_not_an_absolute_path_or_that_env_reads_as_a_variable_does_not_run(string program)
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner);
        Func<Task> run = async () => await runner.Run(new ProcessStartInfo(program, ["id"]), null, TestContext.Current.CancellationToken);

        // Act
        await run.ShouldThrow<ArgumentException>();

        // Assert
        inner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("PATH", "/tmp")]
    [InlineData("LC_ALL", "C.UTF-8")]
    [InlineData("", "value")]
    [InlineData("1NAME", "value")]
    [InlineData("-u", "value")]
    [InlineData("NAME=X", "value")]
    [InlineData("NAME", "a\0b")]
    public void A_variable_that_could_change_the_command_is_refused(string name, string value)
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        Action create = () => _ = new SudoProcessRunner(inner, new Dictionary<string, string> { [name] = value });

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("environment");
    }

    [Fact]
    public async Task Forget_runs_nothing_when_no_program_ran()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner);

        // Act
        var failure = await runner.Forget(inner, TestContext.Current.CancellationToken);

        // Assert
        failure.ShouldBeNull();
        inner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Forget_clears_the_credentials_once_after_a_program_ran()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        var observer = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner);
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Act
        var first = await runner.Forget(observer, TestContext.Current.CancellationToken);
        var second = await runner.Forget(observer, TestContext.Current.CancellationToken);

        // Assert
        first.ShouldBeNull();
        second.ShouldBeNull();
        inner.Runs.ShouldHaveCount(2);
        inner.Runs[1].FileName.ShouldBe("/usr/bin/sudo");
        inner.Runs[1].Arguments.ShouldBe(["-k"]);
    }

    [Fact]
    public async Task Forget_clears_the_credentials_after_a_program_that_failed_to_run()
    {
        // Arrange
        var inner = ScriptedProcessRunner.AnswersInOrder(static (_, _) => throw new TimeoutException("too long"), static (_, _) => Success);
        SudoProcessRunner runner = new(inner);
        Func<Task> run = async () => await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);
        await run.ShouldThrow<TimeoutException>();

        // Act
        var failure = await runner.Forget(ScriptedProcessRunner.Returning(Success), TestContext.Current.CancellationToken);

        // Assert
        failure.ShouldBeNull();
        inner.Runs.ShouldHaveCount(2);
    }

    [Fact]
    public async Task Forget_reports_a_failure_and_tries_again_the_next_time()
    {
        // Arrange
        var inner = ScriptedProcessRunner.InOrder(Success, new ProcessOutput(1, string.Empty, "\nsudo: \u001b[31mno\nmore"), Success);
        var observer = ScriptedProcessRunner.Returning(Success);
        SudoProcessRunner runner = new(inner);
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Act
        var first = await runner.Forget(observer, TestContext.Current.CancellationToken);
        var second = await runner.Forget(observer, TestContext.Current.CancellationToken);

        // Assert
        first.ShouldBe("sudo failed with exit code 1. sudo:  [31mno");
        second.ShouldBeNull();
        inner.Runs.ShouldHaveCount(3);
    }

    [Fact]
    public async Task Forget_runs_nothing_when_sudo_does_not_exist()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(new ProcessOutput(127, string.Empty));
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(1, string.Empty, "stat: cannot statx '/usr/bin/sudo': No such file or directory"));
        SudoProcessRunner runner = new(inner);
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Act
        var failure = await runner.Forget(observer, TestContext.Current.CancellationToken);

        // Assert
        failure.ShouldBeNull();
        inner.Runs.ShouldHaveCount(1);
        runner.MayHaveCredentials.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Credentials_can_stay_cached_from_the_first_program_until_sudo_forgets_them(int exitCode, bool remain)
    {
        // Arrange
        var inner = ScriptedProcessRunner.InOrder(Success, new ProcessOutput(exitCode, string.Empty));
        SudoProcessRunner runner = new(inner);
        var before = runner.MayHaveCredentials;
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);
        var between = runner.MayHaveCredentials;

        // Act
        await runner.Forget(ScriptedProcessRunner.Returning(Success), TestContext.Current.CancellationToken);

        // Assert
        before.ShouldBeFalse();
        between.ShouldBeTrue();
        runner.MayHaveCredentials.ShouldBe(remain);
    }

    [Fact]
    public async Task Forget_still_runs_when_the_program_that_looks_for_sudo_cannot_start()
    {
        // Arrange
        var inner = ScriptedProcessRunner.Returning(Success);
        var observer = ScriptedProcessRunner.Throwing(new InvalidOperationException("Failed to start /usr/bin/stat: No such file or directory"));
        SudoProcessRunner runner = new(inner);
        await runner.Run(new ProcessStartInfo("/usr/bin/example"), null, TestContext.Current.CancellationToken);

        // Act
        var failure = await runner.Forget(observer, TestContext.Current.CancellationToken);

        // Assert
        failure.ShouldBeNull();
        inner.Runs.ShouldHaveCount(2);
    }
}
