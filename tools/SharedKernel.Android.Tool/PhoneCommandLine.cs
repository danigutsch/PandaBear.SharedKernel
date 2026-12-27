using System.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Android.Tool;

/// <summary>Builds the <c>phone</c> command tree.</summary>
internal static class PhoneCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that relative paths and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static RootCommand Create(string workingDirectory, PhoneHost host)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(host);
        RootCommand root = new("Manages an Android phone through adb and keeps the state of its apps encrypted. Every plan only compares; only apply changes a file or the phone.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(new Command("obtainium", "The apps that Obtainium installs and updates.")
        {
            RenderCommand.Create(workingDirectory, host),
            DeliverCommand.Create(workingDirectory, host),
            ObtainiumCaptureCommand.Create(workingDirectory, host),
        });
        root.Subcommands.Add(PackagesCommand.Create(workingDirectory, host));
        root.Subcommands.Add(ReleasesCommand.Create(workingDirectory, host));
        root.Subcommands.Add(InboxCommand.Create(workingDirectory, host));
        root.Subcommands.Add(QrCommand.Create(workingDirectory, host));
        return root;
    }

    /// <summary>Creates the pair of commands of which one compares and the other one changes.</summary>
    /// <param name="name">The name of the parent.</param>
    /// <param name="description">The description of the parent.</param>
    /// <param name="plan">What the first command does.</param>
    /// <param name="apply">What the second command does.</param>
    /// <param name="create">Fills a command with its options and its action, and learns whether it applies.</param>
    public static Command Pair(string name, string description, string plan, string apply, Action<Command, bool> create)
    {
        Command planCommand = new("plan", plan);
        create(planCommand, false);
        Command applyCommand = new("apply", apply);
        create(applyCommand, true);
        return new Command(name, description) { planCommand, applyCommand };
    }

    /// <summary>Sets an action that prints the message of a refusal or a host failure instead of failing.</summary>
    /// <param name="command">The command.</param>
    /// <param name="action">The action, which gets the writer of its output.</param>
    public static void SetAction(Command command, Func<ParseResult, TextWriter, CancellationToken, Task<int>> action) => command.SetAction(async (parseResult, cancellationToken) =>
    {
        try
        {
            return await action(parseResult, parseResult.InvocationConfiguration.Output, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, "The command was canceled.").ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException or NotSupportedException or ArgumentException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, exception.Message).ConfigureAwait(false);
        }

        return ToolExitCodes.NoResult;
    });

    /// <summary>Writes a message with its control characters escaped, also after a cancellation.</summary>
    public static async Task WriteLines(TextWriter writer, string message)
    {
        foreach (var line in ControlCharacters.EscapeLines(message))
        {
            // WHY: The reason of a canceled run must still appear, and its canceled token would drop it.
            await writer.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Reads a file, or standard input for <c>-</c>.</summary>
    /// <exception cref="InvalidOperationException">The input is larger than <paramref name="maxBytes"/>.</exception>
    public static async Task<byte[]> ReadInput(string path, string workingDirectory, PhoneHost host, int maxBytes, CancellationToken cancellationToken)
    {
        byte[]? content;
        if (path == "-")
        {
            var input = host.OpenStandardInput();
            await using (input.ConfigureAwait(false))
            {
                content = await BoundedReader.ReadToEnd(input, maxBytes, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            content = await BoundedReader.ReadFile(Path.GetFullPath(path, workingDirectory), maxBytes, cancellationToken).ConfigureAwait(false);
        }

        return content ?? throw new InvalidOperationException("An input is larger than its limit.");
    }
}
