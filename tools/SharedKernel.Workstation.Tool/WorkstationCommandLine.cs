using System.CommandLine;
using System.ComponentModel;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>Builds the <c>workstation</c> command tree.</summary>
internal static class WorkstationCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="toolHost">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static RootCommand Create(string workingDirectory, ToolHost toolHost)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(toolHost);
        var host = toolHost.Workstation;
        RootCommand root = new(
            "Converges the parts of a workstation that .config/sharedkernel-workstation.json declares. plan reports what differs and changes nothing; apply changes the host.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(ConvergeCommand.Create(workingDirectory, host));
        root.Subcommands.Add(UnitsCommand.Create(workingDirectory, host));
        root.Subcommands.Add(PowerCommand.Create(workingDirectory, host));
        root.Subcommands.Add(HyperVFirewallCommand.Create(workingDirectory, host));
        root.Subcommands.Add(UfwCommand.Create(workingDirectory, host));
        root.Subcommands.Add(LibvirtNetworkCommand.Create(workingDirectory, host));
        root.Subcommands.Add(PodmanCommand.Create(workingDirectory, host));
        root.Subcommands.Add(GitHubCliBridgeCommand.Create(workingDirectory, toolHost));
        foreach (var command in HomeCommands.Create(workingDirectory, toolHost))
        {
            root.Subcommands.Add(command);
        }

        root.Subcommands.Add(SshListenerCommand.Create(workingDirectory, host));
        root.Subcommands.Add(EngineCommand.Create(workingDirectory, host));
        root.Subcommands.Add(WslCommand.Create(workingDirectory, toolHost));
        foreach (var command in HostCommands.Create(workingDirectory, host))
        {
            root.Subcommands.Add(command);
        }

        return root;
    }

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
            return ToolExitCodes.NoResult;
        }
    }

    /// <summary>
    /// Reads the configuration for every command. On Linux and macOS no other account may be able to change it. Windows checks that only for the
    /// commands that ask for it.
    /// </summary>
    /// <param name="directory">The root.</param>
    /// <param name="checksAccessOnWindows">Whether the command also needs the check on Windows.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Another account can change the configuration, or it is missing or invalid.</exception>
    /// <exception cref="IOException">The configuration is a link or cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system cannot check who can change the configuration.</exception>
    public static async Task<WorkstationConfiguration> Configuration(string directory, bool checksAccessOnWindows, CancellationToken cancellationToken) =>
        OperatingSystem.IsWindows() && !checksAccessOnWindows
            ? await WorkstationConfiguration.Read(directory, cancellationToken).ConfigureAwait(false)
            : await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(directory), cancellationToken).ConfigureAwait(false);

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
