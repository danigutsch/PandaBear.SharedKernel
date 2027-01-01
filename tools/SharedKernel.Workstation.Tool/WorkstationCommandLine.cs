using System.CommandLine;
using System.Diagnostics;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Workstation.Tool;

/// <summary>Builds the <c>workstation</c> command tree, and holds what the commands use of the process that runs them.</summary>
internal sealed class WorkstationCommandLine
{
    /// <summary>Gets the host that the steps converge.</summary>
    public required WorkstationHost Workstation { get; init; }

    /// <summary>Gets what opens standard input, or returns <see langword="null"/> when it is a terminal.</summary>
    public required Func<Stream?> OpenInput { get; init; }

    /// <summary>Gets how long standard input may take until it ends, which only a test changes.</summary>
    public TimeSpan InputLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets what finds the program that decrypts. It is called only by an apply and by <c>authorized-keys match</c>, and throws <see cref="InvalidOperationException"/> without one.</summary>
    public required Func<ISopsTool> FindSops { get; init; }

    /// <summary>Gets what finds the programs of the declared packages.</summary>
    public required IExecutableResolver Executables { get; init; }

    /// <summary>Gets what runs the programs that list packages, which can take longer than the other programs that only read.</summary>
    public required IProcessRunner PackageObserver { get; init; }

    /// <summary>Gets what runs the programs of root for a guest, whose answers can come from the guest. It limits their time and their output.</summary>
    public required IProcessRunner GuestChanger { get; init; }

    /// <summary>Gets what replaces this process: the program, the count of its arguments, and the variables. It returns only by throwing.</summary>
    public required Action<GitHubCliLaunch, int> Replace { get; init; }

    /// <summary>Gets what sends a notification, or <see langword="null"/> for the default.</summary>
    public HttpMessageHandler? NotificationHandler { get; init; }

    /// <summary>Gets what opens standard output for bytes.</summary>
    public required Func<Stream> OpenOutput { get; init; }

    /// <summary>Gets the program, and its first arguments, that start this tool again.</summary>
    public required IReadOnlyList<string> Self { get; init; }

    /// <summary>Gets what sends the requests to GitHub, or <see langword="null"/> for the default.</summary>
    public HttpMessageHandler? GitHubHandler { get; init; }

    /// <summary>Gets the program that reads and writes the keyring of the desktop session, which only a test changes.</summary>
    public string SecretTool { get; init; } = "/usr/bin/secret-tool";

    /// <summary>Gets the address of the session bus of the desktop session, or <see langword="null"/> without one.</summary>
    public required string? SessionBus { get; init; }

    /// <summary>
    /// Gets what runs the program of the keyring with content on its standard input, and returns the bytes of its standard output. It limits
    /// the time and the output of the program.
    /// </summary>
    public required Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> RunKeyring { get; init; }

    /// <summary>Gets what runs the program of the password vault. It limits the time and the output of the program.</summary>
    public required IToolRunner VaultRunner { get; init; }

    /// <summary>Returns the host that runs this process.</summary>
    public static WorkstationCommandLine Current() => new()
    {
        Workstation = WorkstationHost.Current(),
        OpenInput = ProtectedInput.OpenRedirected,
        FindSops = static () => ProcessSopsTool.Find(new SystemToolRunner(), PathExecutableResolver.Default),
        Executables = PathExecutableResolver.Default,
        PackageObserver = new BoundedProcessRunner(),
        GuestChanger = new BoundedProcessRunner(TimeSpan.FromMinutes(31)),
        OpenOutput = static () => Console.OpenStandardOutput(),
        Self = CurrentProgram.Command("SharedKernel.Workstation.Tool"),
        SessionBus = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"),
        RunKeyring = static async (startInfo, input, ct) =>
        {
            // WHY: The limit leaves time for the session to ask for the password of a locked keyring, and ends a keyring that never answers.
            const int MaxOutput = 64 * 1024;
            return await new BoundedProcessRunner(TimeSpan.FromSeconds(30)).Capture(startInfo, input, MaxOutput, MaxOutput, ct).ConfigureAwait(false);
        },
        // WHY: The limit leaves time for a distribution that has to start, and ends a program that waits for an answer that nobody can give.
        VaultRunner = new SystemToolRunner(TimeSpan.FromSeconds(60)),
        Replace = static (launch, argumentCount) =>
        {
            if (!OperatingSystem.IsLinux())
            {
                throw new InvalidOperationException("The replacement of a process needs Linux.");
            }

            ProcessReplacement.ForwardArguments(launch.Program, argumentCount, launch.Environment, launch.OwnerOnlyFiles);
        },
    };

    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workingDirectory"/> is <see langword="null"/>.</exception>
    public RootCommand Create(string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        return new WorkstationRootCommand(workingDirectory, this);
    }

    /// <summary>Reads the configuration of the vault, and returns what reads its items.</summary>
    /// <param name="root">The root of the repository, with its links resolved.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The configuration is missing, not valid, or one that another account can change.</exception>
    public async Task<VaultClient> OpenVault(string root, CancellationToken ct) => new(
        await VaultConfiguration.ReadTrusted(root, ct).ConfigureAwait(false),
        Workstation.Home,
        Workstation.IsWindows ? Environment.SystemDirectory : null,
        VaultRunner);
}
