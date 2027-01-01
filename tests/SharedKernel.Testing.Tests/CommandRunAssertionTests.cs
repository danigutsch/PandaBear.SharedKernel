using Xunit.Sdk;

namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>Tests the command outcome assertions' success, failure and message diagnostics.</summary>
[TestScope(TestScope.Unit)]
public sealed class CommandRunAssertionTests
{
    [Fact]
    public void Should_succeed_returns_the_run_for_a_zero_exit_code()
    {
        // Arrange
        var run = new CommandRun(0, "done", "warning");

        // Act
        var returned = run.ShouldSucceed();

        // Assert
        returned.ShouldBeSameAs(run);
    }

    [Fact]
    public void Should_succeed_reports_the_exit_code_and_both_streams()
    {
        // Arrange
        var run = new CommandRun(2, "partial", "boom");
        Action expectSuccess = () => run.ShouldSucceed("The command should work.");

        // Act
        var failure = expectSuccess.ShouldThrow<XunitException>();

        // Assert
        failure.Message.ShouldStartWith("The command should work.", StringComparison.Ordinal);
        failure.Message.ShouldContain("received 2", StringComparison.Ordinal);
        failure.Message.ShouldContain("partial", StringComparison.Ordinal);
        failure.Message.ShouldContain("boom", StringComparison.Ordinal);
    }

    [Fact]
    public void Should_succeed_quietly_rejects_text_on_standard_error()
    {
        // Arrange
        var run = new CommandRun(0, string.Empty, "warning");
        Action expectQuiet = () => run.ShouldSucceedQuietly();

        // Act
        var failure = expectQuiet.ShouldThrow<TrueException>();

        // Assert
        failure.Message.ShouldContain("empty standard error", StringComparison.Ordinal);
    }

    [Fact]
    public void Should_fail_accepts_the_expected_code_and_error_text()
    {
        // Arrange
        var run = new CommandRun(1, string.Empty, "value must be positive.");

        // Act
        var returned = run.ShouldFail(1, "must be positive");

        // Assert
        returned.ShouldBeSameAs(run);
    }

    [Fact]
    public void Should_fail_rejects_a_different_exit_code()
    {
        // Arrange
        var run = new CommandRun(0, string.Empty, string.Empty);
        Action expectFailure = () => run.ShouldFail(1, string.Empty);

        // Act
        var failure = expectFailure.ShouldThrow<TrueException>();

        // Assert
        failure.Message.ShouldContain("Expected exit code 1 but received 0", StringComparison.Ordinal);
    }

    [Fact]
    public void Should_fail_rejects_a_missing_error_text()
    {
        // Arrange
        var run = new CommandRun(1, string.Empty, "something else");
        Action expectFailure = () => run.ShouldFail(1, "must be positive");

        // Act
        var failure = expectFailure.ShouldThrow<TrueException>();

        // Assert
        failure.Message.ShouldContain("must be positive", StringComparison.Ordinal);
    }

    [Fact]
    public void Should_fail_rejects_zero_as_the_expected_failure_code()
    {
        // Arrange
        var run = new CommandRun(0, string.Empty, string.Empty);
        Action rejectZero = () => run.ShouldFail(0, string.Empty);

        // Act
        var exception = rejectZero.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("expectedExitCode");
    }

    [Fact]
    public void Should_succeed_quietly_starts_its_failure_with_the_callers_reason()
    {
        // Arrange
        var run = new CommandRun(0, string.Empty, "warning");
        Action expectQuiet = () => run.ShouldSucceedQuietly("The command should not warn.");

        // Act
        var failure = expectQuiet.ShouldThrow<XunitException>();

        // Assert
        failure.Message.ShouldStartWith("The command should not warn.", StringComparison.Ordinal);
    }

    [Fact]
    public void Should_fail_starts_its_failure_with_the_callers_reason()
    {
        // Arrange
        var run = new CommandRun(0, string.Empty, string.Empty);
        Action expectFailure = () => run.ShouldFail(1, "bad input", "The command should reject the input.");

        // Act
        var failure = expectFailure.ShouldThrow<XunitException>();

        // Assert
        failure.Message.ShouldStartWith("The command should reject the input.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_command_run_requires_both_streams()
    {
        // Arrange
        Action withoutOutput = () => _ = new CommandRun(0, null!, string.Empty);
        Action withoutError = () => _ = new CommandRun(0, string.Empty, null!);

        // Act
        var missingOutput = withoutOutput.ShouldThrow<ArgumentNullException>();
        var missingError = withoutError.ShouldThrow<ArgumentNullException>();

        // Assert
        missingOutput.ParamName.ShouldBe("output");
        missingError.ParamName.ShouldBe("error");
    }
}
