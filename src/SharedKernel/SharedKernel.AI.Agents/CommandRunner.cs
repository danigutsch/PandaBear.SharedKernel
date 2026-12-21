using System.ComponentModel;
using System.Globalization;
using System.Text;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>Runs commands in a sandbox and describes to a model how they ended.</summary>
internal sealed class CommandRunner(ICommandSandbox sandbox, SandboxCommand shell)
{
    // Linux takes at most 128 KiB for one argument.
    private const int MostKibibytes = 120;

    /// <summary>Runs a command in the shell.</summary>
    /// <exception cref="AgentToolException">The command is empty.</exception>
    public async Task<string> Run([Description("The command, as you would type it in a shell. It starts in the root of the workspace.")] string command, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(command)
            ? throw new AgentToolException("The command is empty.")
            : await Run(sandbox, shell with { Arguments = [.. shell.Arguments, command] }, ct).ConfigureAwait(false);

    /// <summary>Runs a command.</summary>
    /// <param name="sandbox">Where it runs.</param>
    /// <param name="command">The command.</param>
    /// <param name="ct">Cancels the command.</param>
    /// <returns>How it ended.</returns>
    /// <exception cref="AgentToolException">The command cannot be passed on.</exception>
    public static async Task<string> Run(ICommandSandbox sandbox, SandboxCommand command, CancellationToken ct)
    {
        if (command.Arguments.Any(static argument => argument.Contains('\0', StringComparison.Ordinal)))
        {
            throw new AgentToolException("The command has a null character.");
        }

        if (command.Arguments.Sum(static argument => (long)Encoding.UTF8.GetByteCount(argument)) > MostKibibytes * 1024)
        {
            throw new AgentToolException(string.Create(CultureInfo.InvariantCulture, $"The command is longer than {MostKibibytes} KiB. Write the text to a file first."));
        }

        var result = await Start(sandbox, command, ct).ConfigureAwait(false);
        var end = result switch
        {
            { ExitCode: { } code } => string.Create(CultureInfo.InvariantCulture, $"Exit code {code}."),
            { DiskLimitReached: true } => string.Create(CultureInfo.InvariantCulture, $"Stopped, because its files took more than {command.Limits.Disk} bytes or the disk ran out of space. Remove what is not needed."),
            _ => string.Create(CultureInfo.InvariantCulture, $"Stopped, because it took longer than {command.Limits.Time.TotalSeconds} seconds."),
        };
        return end + Describe("Output", result.Output) + Describe("Errors", result.Error);
    }

    // The model cannot correct the settings of the sandbox, so a mistake in them must not look like one in its call.
    private static async Task<SandboxResult> Start(ICommandSandbox sandbox, SandboxCommand command, CancellationToken ct)
    {
        try
        {
            return await sandbox.Run(command, ct).ConfigureAwait(false);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException($"The sandbox is not set up correctly: {exception.Message}", exception);
        }
    }

    private static string Describe(string name, SandboxText text) =>
        text.Text.TrimEnd() is { Length: > 0 } content ? $"\n{name}{(text.IsShortened ? " (only the end)" : "")}:\n{content}" : "";
}
