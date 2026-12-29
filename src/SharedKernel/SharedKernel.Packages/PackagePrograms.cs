using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Selects the unprivileged programs that a declaration asks for: the directories of
/// <see cref="PackageInstallationPolicy.SearchPaths"/> before <c>PATH</c>, and the npm of the active mise installation when
/// the declaration installs npm packages through mise. Homebrew comes only from its declared prefix, never from a search path
/// or <c>PATH</c>. With a <c>brew</c> section, PowerShell is also looked up beside that <c>brew</c>, after the search paths and before
/// <c>PATH</c>, unless a service account runs that <c>brew</c>. The programs of apt, Flatpak, and snap come only from
/// <c>/usr/bin</c>, where the elevated ones are. WinGet is used only on Windows and never in an elevated process.
/// </summary>
internal sealed class PackagePrograms : IExecutableResolver
{
    private static readonly string[] SystemPrograms =
    [
        PackageReaders.Executable(PackageManagerKind.Apt), PackageReaders.Executable(PackageManagerKind.Flatpak), PackageReaders.Executable(PackageManagerKind.Snap),
    ];

    private readonly IExecutableResolver _executables;
    private readonly string _searchPath;
    private readonly string _homeDirectory;
    private readonly HomebrewSudo? _sudo;
    private readonly Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> _runWithInput;
    private MisePackageTools? _mise;
    private HomebrewProgram? _homebrew;
    private string? _powerShellDirectory;
    private string? _wingetProblem;

    private PackagePrograms(PackageSetupHost host, string searchPath, bool allowSudo)
    {
        _executables = host.Executables;
        _runWithInput = host.RunWithInput;
        _searchPath = searchPath;
        _homeDirectory = host.HomeDirectory;
        _sudo = allowSudo ? host.HomebrewSudo : null;
    }

    /// <summary>Gets why the search paths are not used, or <see langword="null"/>.</summary>
    public string? SearchPathProblem { get; private init; }

    /// <summary>Gets the excluded account that owns the declared Homebrew prefix, or <see langword="null"/>.</summary>
    public string? ExcludedHomebrewOwner => _homebrew?.ExcludedOwner;

    /// <summary>Gets the prefix of <see cref="ExcludedHomebrewOwner"/>, or <see langword="null"/>.</summary>
    public string? ExcludedHomebrewPrefix => ExcludedHomebrewOwner is null ? null : _homebrew?.Prefix;

    /// <summary>Gets the Homebrew prefix that the current account owns and uses, or <see langword="null"/>.</summary>
    public string? AccountHomebrewPrefix => _homebrew is { Path: not null, Service: null } ? _homebrew.Prefix : null;

    /// <summary>Gets the service account that runs <c>brew</c>, or <see langword="null"/>.</summary>
    public string? HomebrewService => _homebrew?.Service;

    /// <summary>
    /// Creates the resolver of the programs that apt, Flatpak, and snap packages need. It runs no lookup and uses no search path, so
    /// no program that the account can change starts between elevated ones.
    /// </summary>
    /// <param name="host">The programs and the home directory of the host.</param>
    public static PackagePrograms System(PackageSetupHost host) => new(host, string.Empty, allowSudo: false);

    /// <summary>
    /// Selects the programs. It runs two read-only mise lookups when npm packages are declared through mise, two read-only
    /// ownership lookups and one to three of the accounts when Homebrew is declared, and nothing otherwise.
    /// </summary>
    /// <param name="configuration">The declaration.</param>
    /// <param name="host">The programs and the home directory of the host.</param>
    /// <param name="cancellationToken">Cancels the lookups.</param>
    /// <returns>The resolver.</returns>
    public static async Task<PackagePrograms> Select(PackagesConfiguration configuration, PackageSetupHost host, CancellationToken cancellationToken)
    {
        var directories = configuration.Installation.SearchPaths;
        var knowsHome = host.HomeDirectory != Path.GetPathRoot(host.HomeDirectory);
        var searchPath = !knowsHome ? string.Empty : string.Join(Path.PathSeparator, directories.Select(directory => Path.Combine(host.HomeDirectory, directory)));
        var homebrew = configuration.Setup.Homebrew;
        var managers = configuration.Packages.Managers;
        var programs = new PackagePrograms(host, searchPath, homebrew?.AllowSudo == true)
        {
            _wingetProblem = WingetProblem(host),
            SearchPathProblem = knowsHome || directories.Count == 0 ? null : "the home directory is unknown, so installation.searchPaths is not used.",
        };
        if (homebrew is not null || managers.Contains(PackageManagerKind.Brew))
        {
            programs._homebrew = await HomebrewProgram.Select(homebrew ?? new HomebrewDocument(), host, cancellationToken).ConfigureAwait(false);

            // WHY: Another account controls the programs of its prefix, so the account must not run them as itself.
            programs._powerShellDirectory = homebrew is null || programs._homebrew.Service is not null ? null : Path.GetDirectoryName(programs._homebrew.Path);
        }

        if (configuration.Installation.NpmThroughMise && managers.Contains(PackageManagerKind.Npm))
        {
            programs._mise = await MisePackageTools.Select(programs, programs.Wrap(host.Observer), host.HomeDirectory, cancellationToken).ConfigureAwait(false);
        }

        return programs;
    }

    /// <summary>Returns the packages of <paramref name="declared"/> that this host gets: without those of Homebrew when an excluded account owns it.</summary>
    public DeclaredPackages Applicable(DeclaredPackages declared) => ExcludedHomebrewOwner is null ? declared : declared.Without(PackageManagerKind.Brew);

    /// <summary>Returns why the program of <paramref name="manager"/> must not be started on this host, or <see langword="null"/>.</summary>
    public string? Problem(PackageManagerKind manager) => manager switch
    {
        PackageManagerKind.Brew => _homebrew?.Problem,
        PackageManagerKind.Winget => _wingetProblem,
        _ => null,
    };

    /// <inheritdoc />
    public string? Find(string command)
    {
        if (command == PackageReaders.Executable(PackageManagerKind.Brew))
        {
            return _homebrew?.Path;
        }

        if (SystemPrograms.Contains(command, StringComparer.Ordinal))
        {
            return _executables.Find(command) is null ? null : "/usr/bin/" + command;
        }

        if (_wingetProblem is not null && command == PackageReaders.Executable(PackageManagerKind.Winget))
        {
            return null;
        }

        return _mise is not null && command == PackageReaders.Executable(PackageManagerKind.Npm)
            ? _mise.Find(command)
            : FindIn(_searchPath, command) ?? (command == PowerShellModuleSetup.Program ? FindIn(_powerShellDirectory, command) : null) ?? _executables.Find(command);
    }

    /// <summary>
    /// Returns a runner that starts the selected npm through mise and puts the search paths before the <c>PATH</c> of every
    /// program except Homebrew, which gets its fixed environment. Elevated programs never run through it.
    /// </summary>
    /// <param name="runner">Runs the processes.</param>
    /// <param name="changes">Whether the programs change the host.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
    public IProcessRunner Wrap(IProcessRunner runner, bool changes = false)
    {
        ArgumentNullException.ThrowIfNull(runner);
        var searching = _searchPath.Length == 0 ? runner : new SearchPathRunner(_searchPath, runner);
        var selected = _mise?.Wrap(searching) ?? searching;
        return _homebrew switch
        {
            { Path: { } brew, Service: { } service } => new HomebrewServiceRunner(brew, service, runner, _runWithInput, selected),
            { Path: { } brew } => new HomebrewRunner(brew, _sudo, changes, _homeDirectory, runner, selected),
            _ => selected,
        };
    }

    /// <summary>Reports whether a path is <paramref name="directory"/> or below it.</summary>
    public static bool IsWithin(string path, string? directory) =>
        directory is not null && (path == directory || path.StartsWith(directory + "/", StringComparison.Ordinal));

    private static string? FindIn(string? searchPath, string command) =>
        string.IsNullOrEmpty(searchPath) ? null : new PathExecutableResolver(searchPath, OperatingSystem.IsWindows()).Find(command);

    private static string? WingetProblem(PackageSetupHost host)
    {
        if (!host.EffectivePlatform.StartsWith("win-", StringComparison.Ordinal))
        {
            return $"WinGet needs Windows, and this host is {host.EffectivePlatform}.";
        }

        return host.RunsElevated ? "WinGet is refused in an elevated process; run again without elevation." : null;
    }

    private sealed class SearchPathRunner(string searchPath, IProcessRunner inner) : IProcessRunner
    {
        public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(startInfo);
            startInfo.Environment.TryGetValue("PATH", out var inherited);
            startInfo.Environment["PATH"] = string.IsNullOrEmpty(inherited) ? searchPath : searchPath + Path.PathSeparator + inherited;
            return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
        }
    }
}
