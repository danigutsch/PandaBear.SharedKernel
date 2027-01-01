using System.CommandLine;
using System.ComponentModel;
using SharedKernel.IO;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Workstation.Tool;

/// <summary>Runs the commands, reads their configuration and prints their messages.</summary>
internal static class CommandExecution
{
    // The exit code of a command that changed nothing because the vault is locked.
    private const int VaultLocked = 3;

    /// <summary>Runs a command and prints the message of a refusal or a host failure instead of failing.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="action">The command, which gets the output and the error writer.</param>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, TextWriter, Task<int>> action)
    {
        var error = parseResult.InvocationConfiguration.Error;
        try
        {
            return await action(parseResult.InvocationConfiguration.Output, error).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception or PlatformNotSupportedException)
        {
            await WriteLines(error, exception.Message).ConfigureAwait(false);
            return exception is VaultLockedException ? VaultLocked : ToolExitCodes.NoResult;
        }
    }

    /// <summary>The option that skips on Windows the check of who can change the configuration.</summary>
    public const string SkipAccessCheckName = "--skip-access-check";

    /// <summary>The description of <see cref="SkipAccessCheckName"/>.</summary>
    public const string SkipAccessCheckDescription =
        "Windows only: read the configuration without checking who can change it. For a checkout whose access control list you cannot narrow.";

    /// <summary>
    /// Reads the configuration for every command. No other account may be able to change it. Only on Windows, and only for a command that takes
    /// <see cref="SkipAccessCheckName"/>, the caller can skip that check.
    /// </summary>
    /// <param name="directory">The root.</param>
    /// <param name="skipsAccessCheck">Whether the command line asks to skip the check.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the configuration, it is missing or invalid, or <paramref name="skipsAccessCheck"/> is set outside Windows.
    /// </exception>
    /// <exception cref="IOException">The configuration is a link or cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system cannot check who can change the configuration.</exception>
    public static async Task<WorkstationConfiguration> Configuration(string directory, bool skipsAccessCheck, CancellationToken ct)
    {
        if (!skipsAccessCheck)
        {
            return await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(directory), ct).ConfigureAwait(false);
        }

        // WHY: An option that is silently ignored lets a caller believe that the check was skipped, or that skipping is harmless everywhere.
        return OperatingSystem.IsWindows()
            ? await WorkstationConfiguration.Read(directory, ct).ConfigureAwait(false)
            : throw new InvalidOperationException($"{SkipAccessCheckName} applies only on Windows. On this system the check always runs.");
    }

    /// <summary>Returns a section of the configuration.</summary>
    /// <exception cref="InvalidOperationException">The configuration has no such section.</exception>
    public static T Required<T>(T? section, string name)
        where T : class =>
        section ?? throw new InvalidOperationException($"{WorkstationConfiguration.RelativePath} has no {name} section, which this command needs.");

    /// <summary>Checks the operating system of a command.</summary>
    /// <exception cref="InvalidOperationException">The host runs another operating system.</exception>
    public static void RequirePlatform(bool isSupported, string name)
    {
        if (!isSupported)
        {
            throw new InvalidOperationException($"This command needs {name}.");
        }
    }

    /// <summary>Writes a message with its control characters escaped, also after a cancellation.</summary>
    public static async Task WriteLines(TextWriter writer, string message)
    {
        foreach (var line in ControlCharacters.EscapeLines(message))
        {
            // WHY: The reason of a canceled run must still appear, and its canceled token would drop it.
            await writer.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }
}
