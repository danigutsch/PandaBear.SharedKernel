using System.CommandLine;
using System.Runtime.InteropServices;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Tests that a signalled command is canceled and awaited whenever the signal arrives.</summary>
public sealed class TerminationInvocationTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_signal_during_the_synchronous_start_of_the_action_waits_for_its_cleanup()
    {
        // Arrange
        var command = new SignalledCommand();
        PosixSignalContext? context = null;

        // Act
        var exitCode = await command.Run(
            async (signalled, ct) =>
            {
                context = signalled.Raise(PosixSignal.SIGTERM, ct);
                await Task.Yield();
                signalled.CleanedUp = true;
                return 7;
            },
            Generous);

        // Assert
        exitCode.ShouldBe(7, "the action finished within its timeout, so its own exit code stands");
        command.CleanedUp.ShouldBeTrue("the process must not exit while the action cleans up");
        context.ShouldNotBeNull().Cancel.ShouldBeTrue("the runtime must not apply the signal's default action");
    }

    [Fact]
    public async Task A_signal_after_the_action_yielded_cancels_its_token_and_waits_for_it()
    {
        // Arrange
        var command = new SignalledCommand();

        // Act
        var exitCode = await command.Run(
            async (signalled, ct) =>
            {
                await Task.Yield();
                signalled.Raise(PosixSignal.SIGINT, ct);
                signalled.CleanedUp = ct.IsCancellationRequested;
                return 1;
            },
            Generous);

        // Assert
        exitCode.ShouldBe(1);
        command.CleanedUp.ShouldBeTrue("the action saw its token canceled");
    }

    [Theory]
    [InlineData(PosixSignal.SIGINT, 130)]
    [InlineData(PosixSignal.SIGTERM, 143)]
    public async Task An_action_that_outlives_the_timeout_gives_the_exit_code_of_the_signal(PosixSignal signal, int expected)
    {
        // Arrange
        var command = new SignalledCommand();
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var exitCode = await command.Run(
            async (signalled, ct) =>
            {
                signalled.Raise(signal, ct);
                return await release.Task;
            },
            TimeSpan.FromMilliseconds(50));

        // Assert
        exitCode.ShouldBe(expected);
        release.SetResult(0);
    }

    [Fact]
    public async Task A_failing_cancellation_callback_still_lets_the_action_report_its_exit_code()
    {
        // Arrange
        var command = new SignalledCommand();

        // Act
        var exitCode = await command.Run(
            async (signalled, ct) =>
            {
                await using var failing = ct.Register(static () => throw new InvalidOperationException("The callback failed."));
                signalled.Raise(PosixSignal.SIGTERM, ct);
                await Task.Yield();
                return 3;
            },
            Generous);

        // Assert
        exitCode.ShouldBe(3);
    }

    [Fact]
    public async Task A_signal_that_arrives_after_the_command_ended_changes_nothing()
    {
        // Arrange
        var command = new SignalledCommand();
        var exitCode = await command.Run(static (_, _) => Task.FromResult(5), Generous);

        // Act
        var exception = Record.Exception(() => command.RaiseAndWait(PosixSignal.SIGTERM));

        // Assert
        exception.ShouldBeNull();
        exitCode.ShouldBe(5);
        command.Unregistered.ShouldBeTrue("the handler is removed when the command ends");
    }

    [Fact]
    public async Task Without_a_termination_timeout_no_signal_handler_is_registered()
    {
        // Arrange
        var command = new SignalledCommand();

        // Act
        var exitCode = await command.Run(static (_, _) => Task.FromResult(4), timeout: null);

        // Assert
        exitCode.ShouldBe(4);
        command.Registered.ShouldBeFalse();
    }

    [Fact]
    public async Task The_public_invocation_returns_the_exit_code_of_the_action()
    {
        // Arrange
        var root = new RootCommand();
        root.SetAction(static (_, _) => Task.FromResult(6));
        var configuration = new InvocationConfiguration { ProcessTerminationTimeout = Generous };

        // Act
        var exitCode = await root.Parse([]).InvokeUntilTerminated(configuration, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(6);
    }
}
