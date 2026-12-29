using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// The command line of <c>win-sshproxy.exe</c>, the program of Podman that offers a socket behind an SSH server at a named pipe. See
/// https://github.com/containers/gvisor-tap-vsock/blob/main/cmd/win-sshproxy/main.go for its arguments.
/// </summary>
/// <param name="program">The absolute path of the helper.</param>
/// <param name="stateDirectory">The directory for its state, which also tells this helper from one of a Podman machine.</param>
/// <param name="pipe">The name of the pipe.</param>
/// <param name="address">The SSH address of the socket.</param>
/// <param name="identity">The path of the private key.</param>
internal sealed class EnginePipeHelper(string program, string stateDirectory, string pipe, string address, string identity)
{
    /// <summary>The file name of the helper, which Podman installs beside itself.</summary>
    public const string FileName = "win-sshproxy.exe";

    // WHY: Windows documents this limit for a command that runs at sign-in:
    // https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys
    private const int MaxCommandLength = 260;

    /// <summary>Gets the absolute path of the helper.</summary>
    public string Program => program;

    /// <summary>Gets the arguments as one text.</summary>
    public string Arguments { get; } = string.Join(
        ' ',
        ((string[])["pipe", stateDirectory, SourceOf(pipe), $"{address}?secure=true", identity]).Select(Quoted));

    /// <summary>Gets the whole command line, as Windows runs it at sign-in.</summary>
    public string CommandLine => $"\"{program}\" {Arguments}";

    /// <summary>Checks that Windows can run the command line at sign-in, and that every part of it stays one part.</summary>
    /// <exception cref="InvalidOperationException">It cannot.</exception>
    public void Require()
    {
        if (((string[])[program, stateDirectory, identity]).Any(static path => path.Contains('"', StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"The path of {FileName}, of its state, or of the identity file has a quote.");
        }

        if (CommandLine.Length > MaxCommandLength)
        {
            throw new InvalidOperationException(
                $"The command that starts {FileName} at sign-in has {CommandLine.Length} characters, and Windows allows {MaxCommandLength}. Choose a shorter identityFile.");
        }
    }

    /// <summary>
    /// Reports whether a process is a helper with the own state directory for this pipe, with any other setting. An update can move Podman, so the
    /// directory of the program does not count.
    /// </summary>
    public bool IsOwn(PipeOwner owner) =>
        string.Equals(owner.Program?.Split('/', '\\')[^1], FileName, StringComparison.OrdinalIgnoreCase)
        && Words(owner.CommandLine) is [_, _, var state, var source, ..]
        && string.Equals(state, stateDirectory, StringComparison.OrdinalIgnoreCase)
        && string.Equals(source, SourceOf(pipe), StringComparison.OrdinalIgnoreCase);

    /// <summary>Reports whether a process is this helper with exactly these settings.</summary>
    public bool IsCurrent(PipeOwner owner) =>
        IsOwn(owner)
        && string.Equals(owner.Program, program, StringComparison.OrdinalIgnoreCase)
        && Words(owner.CommandLine).Skip(1).SequenceEqual(Words(CommandLine).Skip(1), StringComparer.Ordinal);

    /// <summary>
    /// Describes the start of the helper for now. It goes on without this process, and gets no handle of it: a caller that reads the output of this
    /// command would otherwise wait until the helper ends.
    /// </summary>
    /// <param name="home">The home directory of the account, below which the helper looks for the known servers.</param>
    public ProcessStartInfo StartInfo(string home)
    {
        ProcessStartInfo startInfo = new(program, Arguments)
        {
            UseShellExecute = false,
            StartDetached = true,
            InheritedHandles = [],
            WorkingDirectory = Environment.SystemDirectory,
        };
        startInfo.Environment["USERPROFILE"] = home;
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        return startInfo;
    }

    private static string SourceOf(string pipe) => $"npipe:////./pipe/{pipe}";

    private static string Quoted(string value) => value.Contains(' ', StringComparison.Ordinal) ? $"\"{value}\"" : value;

    /// <summary>Splits a command line at the spaces outside quotes. No argument of the helper has a quote or ends with a backslash.</summary>
    private static string[] Words(string? commandLine)
    {
        List<string> words = [];
        var parts = (commandLine ?? string.Empty).Split('"');
        for (var index = 0; index < parts.Length; index++)
        {
            if (index % 2 == 1)
            {
                words.Add(parts[index]);
            }
            else
            {
                words.AddRange(parts[index].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            }
        }

        return [.. words];
    }
}
