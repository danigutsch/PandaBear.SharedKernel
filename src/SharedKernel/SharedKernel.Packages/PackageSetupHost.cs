using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>The programs, directories, and downloads of the host that <see cref="PackageSetup"/> prepares.</summary>
public sealed class PackageSetupHost
{
    private const int OutputLimit = 16 * 1024 * 1024;

    /// <summary>Creates the description of a host.</summary>
    /// <param name="executables">Finds the unprivileged programs. Elevated programs run from fixed system paths instead.</param>
    /// <param name="observer">Runs the read-only programs; hosts pass <see cref="BoundedProcessRunner"/>.</param>
    /// <param name="installer">Runs the changing programs. Installations take long, so do not pass a runner with a short time limit.</param>
    /// <param name="createClient">
    /// Creates the client of one download, which is disposed after it. It is called only when a download is about to be installed.
    /// Give the client a timeout above ten minutes, which is the limit of one download, and let it follow HTTPS redirects.
    /// </param>
    /// <param name="homeDirectory">The absolute home directory, in which the unprivileged programs start and that search paths are relative to. The root of a file system means that it is unknown; search paths are then a problem of the plan and are not used.</param>
    /// <param name="repositoryRoot">The absolute directory that key files are relative to. Except on Windows, its path must not lead through a symbolic link.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A directory is not an absolute path.</exception>
    public PackageSetupHost(
        IExecutableResolver executables,
        IProcessRunner observer,
        IProcessRunner installer,
        Func<HttpClient> createClient,
        string homeDirectory,
        string repositoryRoot)
    {
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(installer);
        ArgumentNullException.ThrowIfNull(createClient);
        Executables = executables;
        Observer = observer;
        Installer = installer;
        CreateClient = createClient;
        HomeDirectory = PackageReaderSupport.RequireAbsolute(homeDirectory, nameof(homeDirectory));
        RepositoryRoot = PackageReaderSupport.RequireAbsolute(repositoryRoot, nameof(repositoryRoot));
        HomebrewSudo = new HomebrewSudo(this);
    }

    /// <summary>
    /// Gets the platform to act for, such as <c>osx-arm64</c>, <c>linux-x64</c>, or <c>win-x64</c>, or <see langword="null"/> for the
    /// one this process runs on. It selects the native Homebrew prefix and whether WinGet can be used.
    /// </summary>
    public string? Platform { get; init; }

    /// <summary>
    /// Gets whether the programs would run elevated, or <see langword="null"/> to ask the current process. Homebrew and WinGet
    /// packages are never installed elevated.
    /// </summary>
    public bool? IsElevated { get; init; }

    /// <summary>
    /// Gets what runs the changing Homebrew commands of a declared <c>brew.serviceOwner</c>: a process with a standard input, which returns
    /// its exit code and captured output. The default ends the process after one hour or above 16 MiB of output.
    /// </summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> RunWithInput { get; init; } = RunBoundedWithInput;

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    internal string SystemRoot { get; init; } = "/";

    /// <summary>Gets the credentials that Homebrew or a setup command can have made <c>sudo</c> cache.</summary>
    internal HomebrewSudo HomebrewSudo { get; }

    /// <summary>Gets the lookup of unprivileged programs.</summary>
    internal IExecutableResolver Executables { get; }

    /// <summary>Gets the runner of read-only programs.</summary>
    internal IProcessRunner Observer { get; }

    /// <summary>Gets the runner of changing programs.</summary>
    internal IProcessRunner Installer { get; }

    /// <summary>Gets the factory of download clients.</summary>
    internal Func<HttpClient> CreateClient { get; }

    /// <summary>Gets the home directory.</summary>
    internal string HomeDirectory { get; }

    /// <summary>Gets the repository root.</summary>
    internal string RepositoryRoot { get; }

    /// <summary>Gets the platform after the default.</summary>
    internal string EffectivePlatform => Platform ?? ExternalPlatform.Current;

    /// <summary>Gets whether the programs would run elevated, after the default.</summary>
    internal bool RunsElevated => IsElevated ?? Environment.IsPrivilegedProcess;

    /// <summary>Runs a real process with <paramref name="standardInput"/> for at most one hour.</summary>
    internal static async Task<ProcessOutput> RunBoundedWithInput(ProcessStartInfo startInfo, ReadOnlyMemory<byte> standardInput, CancellationToken cancellationToken)
    {
        var output = await new BoundedProcessRunner(TimeSpan.FromHours(1))
            .Capture(startInfo, standardInput, OutputLimit, OutputLimit, cancellationToken).ConfigureAwait(false);
        return new ProcessOutput(output.ExitCode, Encoding.UTF8.GetString(output.StandardOutput.Span), output.StandardError);
    }
}
