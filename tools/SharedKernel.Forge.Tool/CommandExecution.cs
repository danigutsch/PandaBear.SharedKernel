using System.CommandLine;
using System.Globalization;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tool;

/// <summary>Runs a command and turns its expected failures into one escaped line on standard error and <see cref="ToolExitCodes.NoResult"/>.</summary>
internal static class CommandExecution
{
    /// <summary>
    /// Runs <paramref name="action"/>, which returns whether the answer is yes. A refused or unanswered forge request, a failed
    /// <c>git</c> call, an invalid configuration file, and an input or output error exit with <see cref="ToolExitCodes.NoResult"/>.
    /// </summary>
    public static async Task<int> Execute(ParseResult parseResult, Func<Task<bool>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action().ConfigureAwait(false) ? ToolExitCodes.Success : ToolExitCodes.Failed;
        }
        catch (Exception exception) when (exception is ForgeException or GitCommandException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            await parseResult.InvocationConfiguration.Error.WriteLineAsync(ControlCharacters.Escape(exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    /// <summary>Returns a reporter that writes each line, with control characters escaped, to <paramref name="output"/>, with the time of day when <paramref name="time"/> is given.</summary>
    public static Action<string> Reporter(TextWriter output, TimeProvider? time = null) => line =>
    {
        // WHY: a line can hold the title of a pull request, which anyone can write.
        var text = ControlCharacters.Escape(line);
        output.WriteLine(time is null ? text : string.Create(CultureInfo.InvariantCulture, $"[{time.GetLocalNow():HH:mm:ss}] {text}"));
        output.Flush();
    };
}
