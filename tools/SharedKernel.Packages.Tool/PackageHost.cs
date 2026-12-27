using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages.Tool;

/// <summary>The programs of this host, and how a declaration wants them selected.</summary>
/// <param name="executables">Finds a program by name.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="installer">Runs the installing programs.</param>
/// <param name="homeDirectory">The user's home directory, or <see langword="null"/> when it is unknown.</param>
/// <param name="createClient">Creates the client of a declared package file; the client of <c>externals</c> when <see langword="null"/>.</param>
internal sealed class PackageHost(
    IExecutableResolver executables, IProcessRunner observer, IProcessRunner installer, string? homeDirectory, Func<HttpClient>? createClient = null)
{
    // A service account can have no home; the root directory holds no user configuration.
    private readonly string _startDirectory = homeDirectory ?? Path.GetPathRoot(Environment.CurrentDirectory)!;

    /// <summary>Gets the user's home directory, or <see langword="null"/> when it is unknown.</summary>
    public string? HomeDirectory => homeDirectory;

    /// <summary>Gets the platform to act for, or <see langword="null"/> for the one this process runs on.</summary>
    public string? Platform { get; init; }

    /// <summary>Gets whether the programs would run elevated, or <see langword="null"/> to ask the current process.</summary>
    public bool? IsElevated { get; init; }

    /// <summary>Gets what runs a changing Homebrew command as a service account, or <see langword="null"/> for the default of <see cref="PackageSetupHost"/>.</summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>>? RunWithInput { get; init; }

    /// <summary>Creates the installer of external assets below <paramref name="home"/> for the repository at <paramref name="root"/>.</summary>
    public ExternalAssetInstaller Externals(HttpClient client, string home, string root) => new(client, executables, home, root);

    /// <summary>Creates the setup of this host for the declaration of the repository at <paramref name="root"/>.</summary>
    public PackageSetup Setup(PackagesConfiguration configuration, string root) => new(configuration, SetupHost(root));

    private PackageSetupHost SetupHost(string root)
    {
        var create = createClient ?? PackageHttp.CreateDownloadClient;
        return RunWithInput is { } run
            ? new PackageSetupHost(executables, observer, installer, create, _startDirectory, root) { Platform = Platform, IsElevated = IsElevated, RunWithInput = run }
            : new PackageSetupHost(executables, observer, installer, create, _startDirectory, root) { Platform = Platform, IsElevated = IsElevated };
    }
}
