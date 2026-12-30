using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>What <see cref="WorkstationSteps"/> and <see cref="WorkstationConverge"/> use of the host that they converge.</summary>
public sealed class WorkstationHost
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

    /// <summary>Gets the private runtime directory of the account, or <see langword="null"/>.</summary>
    public required string? RuntimeDirectory { get; init; }

    /// <summary>Gets what opens the power schemes of the host with a marker key.</summary>
    public required Func<string, IAcPowerStore> OpenPowerStore { get; init; }

    /// <summary>Gets what returns the absolute path of Podman on <c>PATH</c>, or <see langword="null"/>.</summary>
    public required Func<string?> FindPodman { get; init; }

    /// <summary>Gets the addresses of the active network interfaces, or <see langword="null"/> to read them.</summary>
    public Func<IReadOnlyCollection<IPAddress>>? AssignedAddresses { get; init; }

    /// <summary>Gets the directory that holds the files of the system.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Gets what returns the IPv4 addresses of a network interface with their prefixes.</summary>
    internal Func<string, IReadOnlyList<string>> InterfaceAddresses { get; init; } = GuestInterfaces.Addresses;

    /// <summary>Gets what returns the addresses and ports on which the host accepts TCP connections.</summary>
    internal Func<IReadOnlyList<IPEndPoint>> TcpListeners { get; init; } = static () => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();

    /// <summary>Gets what checks that a guest accepts a connection through a network interface, or throws an <see cref="IOException"/>.</summary>
    internal Func<string, string, int, CancellationToken, Task> ProbeGuest { get; init; } = HostAccess.ProbeGuest;

    /// <summary>Gets what runs a program with content on its standard input. What the program may take and print is limited.</summary>
    internal Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> SendInput { get; init; } = HostAccess.SendInput;

    /// <summary>Gets what returns the absolute path of the Tailscale command, or <see langword="null"/>.</summary>
    internal Func<string?> FindTailscale { get; init; } = static () =>
    {
        var path = OperatingSystem.IsWindows()
            ? Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe")
            : "/usr/bin/tailscale";
        return File.Exists(path) ? path : null;
    };

    /// <summary>Gets what returns the absolute path of the SSH client on <c>PATH</c>, or <see langword="null"/>.</summary>
    internal Func<string?> FindSsh { get; init; } = static () => PathExecutableResolver.Default.Find("ssh");

    /// <summary>Gets what opens an address in the browser of the account, or <see langword="null"/> where a person opens it.</summary>
    internal Action<Uri>? OpenAddress { get; init; } = OperatingSystem.IsWindows()
        ? static address => Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose()
        : null;

    /// <summary>Gets what opens a task of Task Scheduler for the account.</summary>
    internal Func<string, AccountTask> OpenTask { get; init; } = static name => OperatingSystem.IsWindows()
        ? AccountTask.OfCurrent(name, new BoundedProcessRunner(TimeSpan.FromSeconds(30)))
        : throw new InvalidOperationException("A scheduled task needs Windows.");

    /// <summary>Gets what opens the fonts of the account.</summary>
    internal Func<IFontStore> OpenFonts { get; init; } = static () => OperatingSystem.IsWindows()
        ? new WindowsFontStore()
        : throw new InvalidOperationException("The fonts of the account need Windows.");

    /// <summary>Gets what opens the parts of Windows that the pipe of the engine needs.</summary>
    internal Func<IEnginePipeHost> OpenPipeHost { get; init; } = static () => OperatingSystem.IsWindows()
        ? new WindowsEnginePipeHost()
        : throw new InvalidOperationException("The pipe of the engine needs Windows.");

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
        RuntimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
        FindPodman = static () => PathExecutableResolver.Default.Find(OperatingSystem.IsWindows() ? "podman.exe" : "podman"),
        OpenPowerStore = static markerKey => OperatingSystem.IsWindows()
            ? new WindowsAcPowerStore(markerKey)
            : throw new InvalidOperationException("The power schemes need Windows."),
    };

    /// <summary>Returns the home directory of the account.</summary>
    /// <exception cref="InvalidOperationException">The account has none.</exception>
    public string RequireHome() => Path.IsPathFullyQualified(Home)
        ? Home
        : throw new InvalidOperationException("The account has no home directory.");
}
