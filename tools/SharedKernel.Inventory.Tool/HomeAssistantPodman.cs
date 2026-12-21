using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs bounded local native validators and reclaims their containers on interruption or timeout.</summary>
internal sealed class HomeAssistantPodman(string executable, Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> capture)
{
    private static readonly BoundedProcessRunner Runner = new(TimeSpan.FromMinutes(2));

    /// <summary>Creates a validator backed by the local Podman executable.</summary>
    public HomeAssistantPodman(string executable)
        : this(executable, async (start, input, ct) => await Runner.Capture(start, input, 128 * 1024, 128 * 1024, ct).ConfigureAwait(false))
    {
    }

    /// <summary>Runs one network-isolated container and removes only containers with this invocation's fresh ownership label.</summary>
    public async Task<SmokeVerdict> Check(string[] arguments, ReadOnlyMemory<byte> input, Func<CapturedProcessOutput, SmokeVerdict> classify, CancellationToken ct)
    {
        var ownership = $"io.pandabear.ha-validation={Guid.NewGuid():N}";
        SmokeVerdict verdict;
        bool cleaned;
        try
        {
            var command = Start(["run", "--rm", "--pull=never", "--network=none", "--http-proxy=false", "--label", ownership, .. arguments]);
            verdict = classify(await capture(command, input, ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        {
            verdict = HomeAssistantValidators.Unavailable;
        }
        finally
        {
            // WHY: A killed Podman client can leave conmon and its container alive. Cleanup needs a fresh cancellation budget.
            cleaned = await Cleanup(ownership).ConfigureAwait(false);
        }
        return cleaned ? verdict : HomeAssistantValidators.Unavailable;
    }

    private async Task<bool> Cleanup(string ownership)
    {
        var cleanup = Start(["rm", "--force", "--volumes", "--time", "0", "--filter", $"label={ownership}"]);
        try
        {
            var result = await capture(cleanup, ReadOnlyMemory<byte>.Empty, CancellationToken.None).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            return false;
        }
    }

    private ProcessStartInfo Start(string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        ProcessEnvironment.RemoveForgeTokens(start);
        start.ArgumentList.Add("--remote=false");
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        return start;
    }
}
