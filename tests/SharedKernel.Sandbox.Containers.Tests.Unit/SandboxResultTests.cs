namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Checks what the end of a command means.</summary>
public sealed class SandboxResultTests
{
    [Theory]
    [InlineData(0, true, false)]
    [InlineData(1, false, false)]
    [InlineData(137, false, false)]
    [InlineData(null, false, true)]
    public void Only_exit_code_zero_is_a_success(int? exitCode, bool succeeded, bool timedOut)
    {
        // Act
        var result = new SandboxResult(exitCode, new SandboxText("", false), new SandboxText("", false));

        // Assert
        (result.Succeeded, result.TimedOut).ShouldBe((succeeded, timedOut));
    }
}
