using System.Net;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>What the commands use of the host that runs them.</summary>
internal sealed class WorkstationHost
{
    /// <summary>Gets what runs the programs that only read, with a time limit.</summary>
    public required IProcessRunner Observer { get; init; }

    /// <summary>Gets what runs the programs that change the host or may wait for a password, without a time limit.</summary>
    public required IProcessRunner Changer { get; init; }

    /// <summary>Gets whether the host runs Linux.</summary>
    public required bool IsLinux { get; init; }

    /// <summary>Gets whether the host runs Windows.</summary>
    public required bool IsWindows { get; init; }

    /// <summary>Gets whether the process has administrator rights.</summary>
    public required bool IsElevated { get; init; }

    /// <summary>Gets the home directory of the account, or an empty string.</summary>
    public required string Home { get; init; }

    /// <summary>Gets the login name of the account.</summary>
    public required string Account { get; init; }

    /// <summary>Gets what opens standard input, or returns <see langword="null"/> when it is a terminal.</summary>
    public required Func<Stream?> OpenInput { get; init; }

    /// <summary>Gets the private runtime directory of the account, or <see langword="null"/>.</summary>
    public required string? RuntimeDirectory { get; init; }

    /// <summary>Gets what opens the power schemes of the host with a marker key.</summary>
    public required Func<string, IAcPowerStore> OpenPowerStore { get; init; }

    /// <summary>Gets what replaces this process: the program, the count of its arguments, and the variables. It returns only by throwing.</summary>
    public required Action<GitHubCliLaunch, int> Replace { get; init; }

    /// <summary>Gets the addresses of the active network interfaces, or <see langword="null"/> to read them.</summary>
    public Func<IReadOnlyCollection<IPAddress>>? AssignedAddresses { get; init; }

    /// <summary>Gets the local application data directory of the account, or an empty string.</summary>
    public required string LocalData { get; init; }

    /// <summary>Gets what returns the absolute path of <c>podman.exe</c>, or <see langword="null"/>.</summary>
    public required Func<string?> FindPodman { get; init; }

    /// <summary>Gets the variables that select a container engine for the account.</summary>
    public required IEngineClientEnvironment EngineEnvironment { get; init; }

    /// <summary>Gets what sends a notification, or <see langword="null"/> for the default.</summary>
    public HttpMessageHandler? NotificationHandler { get; init; }

    /// <summary>Gets the directory that holds the files of the system.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Returns the host that runs this process.</summary>
    public static WorkstationHost Current() => new()
    {
        Observer = new BoundedProcessRunner(TimeSpan.FromSeconds(30)),
        Changer = new SystemProcessRunner(),
        IsLinux = OperatingSystem.IsLinux(),
        IsWindows = OperatingSystem.IsWindows(),
        IsElevated = Environment.IsPrivilegedProcess,
        Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Account = Environment.UserName,
        OpenInput = static () => Console.IsInputRedirected ? Console.OpenStandardInput() : null,
        RuntimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
        LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        FindPodman = static () => PathExecutableResolver.Default.Find("podman.exe"),
        EngineEnvironment = new WindowsEngineClientEnvironment(),
        OpenPowerStore = static markerKey => OperatingSystem.IsWindows()
            ? new WindowsAcPowerStore(markerKey)
            : throw new InvalidOperationException("The power schemes need Windows."),
        Replace = static (launch, argumentCount) =>
        {
            if (!OperatingSystem.IsLinux())
            {
                throw new InvalidOperationException("The replacement of a process needs Linux.");
            }

            ProcessReplacement.ForwardArguments(launch.Program, argumentCount, launch.Environment, launch.OwnerOnlyFiles);
        },
    };
}
