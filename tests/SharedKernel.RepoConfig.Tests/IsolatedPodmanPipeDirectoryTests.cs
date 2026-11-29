using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tests;

/// <summary>Tests the private Microsoft.Testing.Platform pipe directory that <c>run-isolated-podman</c> gives its child.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[UnsupportedOSPlatform("windows")]
public sealed class IsolatedPodmanPipeDirectoryTests
{
    private const string PipeDirectoryVariable = "TESTINGPLATFORM_PIPE_DIRECTORY";
    private const string Skip = "Needs POSIX permissions that bind the current user.";

    // The longest socket name Microsoft.Testing.Platform puts in the directory, and the Unix domain socket path limit.
    private const int SocketName = 54;
    private const int SocketPathLimit = 103;

    [Theory(SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions), SkipType = typeof(PosixTestSupport), Skip = Skip)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_child_with_a_long_temporary_path_gets_a_short_private_pipe_directory(bool withRuntimeParent)
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext();
        using var runtimeParent = new ShortTemporaryDirectory();
        var longTemp = Path.Combine(context.ImageStore, new string('t', 120));
        Directory.CreateDirectory(longTemp);
        var child = new ProcessStartInfo(context.Executable);
        child.Environment["TMPDIR"] = longTemp;
        child.Environment.Remove(PipeDirectoryVariable);
        string? pipeDirectory = null;
        UnixFileMode? mode = null;
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            pipeDirectory = run.StartInfo.Environment[PipeDirectoryVariable];
            mode = File.GetUnixFileMode(pipeDirectory!);
            run.StartInfo.Environment["TMPDIR"].ShouldBe(longTemp);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var exitCode = await IsolatedPodman.Run(
            context.Host, context.ImageStore, "pasta", withRuntimeParent ? runtimeParent.Path : null, child, runner, TextWriter.Null, TextWriter.Null,
            TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        pipeDirectory.ShouldNotBeNull();
        Path.GetDirectoryName(pipeDirectory).ShouldBe(withRuntimeParent ? runtimeParent.Path : "/tmp");
        var socketPathBytes = Encoding.UTF8.GetByteCount(pipeDirectory) + SocketName;
        socketPathBytes.ShouldBeLessThanOrEqualTo(SocketPathLimit);
        mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.Exists(pipeDirectory).ShouldBeFalse("Teardown removes the pipe directory.");
        child.Environment.ContainsKey(PipeDirectoryVariable).ShouldBeFalse("The caller's start information is not changed.");
        Directory.GetFileSystemEntries(runtimeParent.Path).ShouldBeEmpty();
    }

    [Fact(SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions), SkipType = typeof(PosixTestSupport), Skip = Skip)]
    public async Task A_caller_supplied_pipe_directory_passes_through_unchanged()
    {
        // Arrange
        const string supplied = "/caller/owned pipes";
        using var context = new IsolatedPodmanTestContext();
        using var runtimeParent = new ShortTemporaryDirectory();
        var child = new ProcessStartInfo(context.Executable);
        child.Environment[PipeDirectoryVariable] = supplied;
        string? received = null;
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            received = run.StartInfo.Environment[PipeDirectoryVariable];
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var exitCode = await IsolatedPodman.Run(
            context.Host, context.ImageStore, "pasta", runtimeParent.Path, child, runner, TextWriter.Null, TextWriter.Null,
            TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        received.ShouldBe(supplied);
        Directory.GetFileSystemEntries(runtimeParent.Path).ShouldBeEmpty();
    }

    [Theory(SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions), SkipType = typeof(PosixTestSupport), Skip = Skip)]
    [InlineData("canceled")]
    [InlineData("timed-out")]
    public async Task A_forced_stop_still_removes_the_pipe_directory(string stop)
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var child = new ProcessStartInfo(context.Executable);
        child.Environment.Remove(PipeDirectoryVariable);
        string? pipeDirectory = null;
        var runner = new ScriptedProcessRunner(async (startInfo, _, ct) =>
        {
            pipeDirectory = startInfo.Environment[PipeDirectoryVariable];
            Directory.Exists(pipeDirectory).ShouldBeTrue();
            await File.WriteAllTextAsync(Path.Combine(pipeDirectory!, "testingplatform.pipe.left-behind"), string.Empty, CancellationToken.None);
            if (stop == "timed-out")
            {
                throw new TimeoutException("The fixture child exceeded its deadline.");
            }

            await cancellation.CancelAsync();
            return await Task.FromCanceled<ProcessOutput>(ct);
        });

        // Act
        Func<Task> run = () => IsolatedPodman.Run(
            context.Host, context.ImageStore, "pasta", child, runner, TextWriter.Null, TextWriter.Null, cancellation.Token);

        // Assert
        if (stop == "timed-out")
        {
            await run.ShouldThrow<TimeoutException>();
        }
        else
        {
            await run.ShouldThrow<TaskCanceledException>();
        }

        pipeDirectory.ShouldNotBeNull();
        Directory.Exists(pipeDirectory).ShouldBeFalse();
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse();
    }

    [Theory(SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions), SkipType = typeof(PosixTestSupport), Skip = Skip)]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task A_pipe_directory_that_the_child_replaced_is_retained_and_reported(bool replace, int expectedExitCode)
    {
        // Arrange: the child either removes its pipe directory or replaces it with a link to a directory it must not delete.
        using var context = new IsolatedPodmanTestContext();
        using var runtimeParent = new ShortTemporaryDirectory();
        using var error = new InvariantStringWriter();
        var target = Path.Combine(context.ImageStore, "link-target");
        Directory.CreateDirectory(target);
        var marker = Path.Combine(target, "kept");
        await File.WriteAllTextAsync(marker, "kept", TestContext.Current.CancellationToken);
        var child = new ProcessStartInfo(context.Executable);
        child.Environment.Remove(PipeDirectoryVariable);
        string? pipeDirectory = null;
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            pipeDirectory = run.StartInfo.Environment[PipeDirectoryVariable]!;
            Directory.Delete(pipeDirectory);
            if (replace)
            {
                _ = Directory.CreateSymbolicLink(pipeDirectory, target);
            }

            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var exitCode = await IsolatedPodman.Run(
            context.Host, context.ImageStore, "pasta", runtimeParent.Path, child, runner, TextWriter.Null, error,
            TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(expectedExitCode);
        File.Exists(marker).ShouldBeTrue();
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse("The engine is still cleaned up.");
        if (replace)
        {
            error.ToString().ShouldContain("retained private test platform pipe directory at " + pipeDirectory, StringComparison.Ordinal);
        }
        else
        {
            error.ToString().ShouldBeEmpty();
        }
    }

    [Fact(SkipUnless = nameof(PosixTestSupport.CanRestrictPermissions), SkipType = typeof(PosixTestSupport), Skip = Skip)]
    public async Task A_runtime_parent_too_long_for_the_socket_path_fails_before_the_engine_starts()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext();
        var runtimeParent = Path.Combine(context.ImageStore, new string('r', 100));
        Directory.CreateDirectory(runtimeParent);
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));

        // Act
        var result = await context.RunCommand(runner, runtimeParent: runtimeParent);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain(PipeDirectoryVariable, StringComparison.Ordinal);
        result.Error.ShouldContain("103", StringComparison.Ordinal);
        runner.Runs.ShouldBeEmpty();
        context.Operations.ShouldBeEmpty();
        Directory.GetFileSystemEntries(runtimeParent).ShouldBeEmpty();
    }
}
