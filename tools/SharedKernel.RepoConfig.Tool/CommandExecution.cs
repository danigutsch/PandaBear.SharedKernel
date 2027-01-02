using System.CommandLine;
using System.Text.Json;
using SharedKernel.InputNormalization;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Runs the commands and prints their messages and expected failures.</summary>
internal static class CommandExecution
{
    /// <summary>Sets the action, reporting its expected failures on the error writer.</summary>
    public static void SetGuardedAction(Command command, Func<ParseResult, TextWriter, TextWriter, CancellationToken, Task<int>> action) =>
        command.SetAction(async (parseResult, ct) =>
        {
            var output = parseResult.InvocationConfiguration.Output;
            var error = parseResult.InvocationConfiguration.Error;
            return await Guard(error, async () => await action(parseResult, output, error, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        });

    /// <summary>Writes one line for each message.</summary>
    public static async Task WriteMessages(TextWriter output, IEnumerable<string> messages, CancellationToken ct)
    {
        foreach (var message in messages)
        {
            await output.WriteLineAsync(ControlCharacters.Escape(message).AsMemory(), ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs a command and reports expected failures on standard error with exit code 1.
    /// Caller cancellation propagates so System.CommandLine handles it.
    /// </summary>
    private static async Task<int> Guard(TextWriter error, Func<Task<int>> command, CancellationToken ct)
    {
        try
        {
            return await command().ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            await WriteError(error, exception.Message, ct).ConfigureAwait(false);
            return 1;
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            await WriteError(error, exception.Message, ct).ConfigureAwait(false);
            return 1;
        }
        catch (HttpRequestException)
        {
            // WHY: The transport message can carry request details, so it is never echoed.
            await error.WriteLineAsync("repo: GitHub sync request failed.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or JsonException
            or NotSupportedException
            or UnauthorizedAccessException
            or InvalidOperationException)
        {
            await WriteError(error, exception.Message, ct).ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task WriteError(TextWriter error, string message, CancellationToken ct) =>
        await error.WriteLineAsync($"repo: {ControlCharacters.Escape(message)}".AsMemory(), ct).ConfigureAwait(false);
}
