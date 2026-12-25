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

    /// <summary>Creates the installer of external assets below <paramref name="home"/> for the repository at <paramref name="root"/>.</summary>
    public ExternalAssetInstaller Externals(HttpClient client, string home, string root) => new(client, executables, home, root);

    /// <summary>Creates the read-only inventory for <paramref name="configuration"/>.</summary>
    public async Task<PackageInventory> Inventory(PackagesConfiguration configuration, CancellationToken cancellationToken)
    {
        var programs = await PackagePrograms.Select(configuration, executables, observer, _startDirectory, cancellationToken).ConfigureAwait(false);
        return new PackageInventory(programs.Wrap(observer), programs);
    }

    /// <summary>Creates the setup of this host for the declaration of the repository at <paramref name="root"/>.</summary>
    public PackageSetup Setup(PackagesConfiguration configuration, string root) => new(
        configuration,
        new PackageSetupHost(executables, observer, installer, createClient ?? ExternalsCommand.CreateClient, _startDirectory, root));
}
