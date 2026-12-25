using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Selects the unprivileged programs that a declaration asks for: the directories of
/// <see cref="PackageInstallationPolicy.SearchPaths"/> before <c>PATH</c>, and the npm of the active mise installation when
/// the declaration installs npm packages through mise. Homebrew comes only from its declared prefix, never from a search path
/// or <c>PATH</c>. WinGet is used only on Windows and never in an elevated process. A program that runs through <c>sudo</c> is never affected.
/// </summary>
internal sealed class PackagePrograms : IExecutableResolver
{
    private readonly IExecutableResolver _executables;
    private readonly string _searchPath;
    private readonly string _homeDirectory;
    private readonly bool _allowSudo;
    private MisePackageTools? _mise;
    private HomebrewProgram? _homebrew;
    private string? _wingetProblem;

    private PackagePrograms(IExecutableResolver executables, string searchPath, string homeDirectory, bool allowSudo)
    {
        _executables = executables;
        _searchPath = searchPath;
        _homeDirectory = homeDirectory;
        _allowSudo = allowSudo;
    }

    /// <summary>
    /// Selects the programs. It runs two read-only mise lookups when npm packages are declared through mise, two read-only
    /// ownership lookups when Homebrew is declared, and nothing otherwise.
    /// </summary>
    /// <param name="configuration">The declaration.</param>
    /// <param name="host">The programs and the home directory of the host.</param>
    /// <param name="cancellationToken">Cancels the lookups.</param>
    /// <returns>The resolver.</returns>
    public static async Task<PackagePrograms> Select(PackagesConfiguration configuration, PackageSetupHost host, CancellationToken cancellationToken)
    {
        var searchPath = string.Join(Path.PathSeparator, configuration.Installation.SearchPaths.Select(directory => Path.Combine(host.HomeDirectory, directory)));
        var homebrew = configuration.Setup.Homebrew;
        var managers = configuration.Packages.Managers;
        var programs = new PackagePrograms(host.Executables, searchPath, host.HomeDirectory, homebrew?.AllowSudo == true) { _wingetProblem = WingetProblem(host) };
        if (homebrew is not null || managers.Contains(PackageManagerKind.Brew))
        {
            programs._homebrew = await HomebrewProgram.Select(homebrew?.Prefix ?? HomebrewProgram.Native, host, cancellationToken).ConfigureAwait(false);
        }

        if (configuration.Installation.NpmThroughMise && managers.Contains(PackageManagerKind.Npm))
        {
            programs._mise = await MisePackageTools.Select(programs, programs.Wrap(host.Observer), host.HomeDirectory, cancellationToken).ConfigureAwait(false);
        }

        return programs;
    }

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

        if (_wingetProblem is not null && command == PackageReaders.Executable(PackageManagerKind.Winget))
        {
            return null;
        }

        return _mise is not null
            ? _mise.Find(command)
            : (_searchPath.Length == 0 ? null : new PathExecutableResolver(_searchPath, OperatingSystem.IsWindows()).Find(command)) ?? _executables.Find(command);
    }

    /// <summary>
    /// Returns a runner that starts the selected npm through mise and puts the search paths before the <c>PATH</c> of every
    /// program except <c>sudo</c> and Homebrew, which gets its fixed environment.
    /// </summary>
    /// <param name="runner">Runs the processes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
    public IProcessRunner Wrap(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        var searching = _searchPath.Length == 0 ? runner : new SearchPathRunner(_searchPath, runner);
        var selected = _mise?.Wrap(searching) ?? searching;
        return _homebrew?.Path is { } brew ? new HomebrewRunner(brew, _allowSudo, _homeDirectory, runner, selected) : selected;
    }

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
            if (startInfo.FileName != SudoProcessRunner.Sudo)
            {
                startInfo.Environment.TryGetValue("PATH", out var inherited);
                startInfo.Environment["PATH"] = string.IsNullOrEmpty(inherited) ? searchPath : searchPath + Path.PathSeparator + inherited;
            }

            return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
        }
    }
}
