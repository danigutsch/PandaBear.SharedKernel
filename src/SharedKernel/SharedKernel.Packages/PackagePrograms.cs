using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Selects the unprivileged programs that a declaration asks for: the directories of
/// <see cref="PackageInstallationPolicy.SearchPaths"/> before <c>PATH</c>, and the npm of the active mise installation when
/// the declaration installs npm packages through mise. A program that runs through <c>sudo</c> is never affected.
/// </summary>
public sealed class PackagePrograms : IExecutableResolver
{
    private readonly IExecutableResolver _executables;
    private readonly string _searchPath;
    private readonly MisePackageTools? _mise;

    private PackagePrograms(IExecutableResolver executables, string searchPath, MisePackageTools? mise)
    {
        _executables = executables;
        _searchPath = searchPath;
        _mise = mise;
    }

    /// <summary>Selects the programs. It runs two read-only mise lookups when npm packages are declared through mise, and nothing otherwise.</summary>
    /// <param name="configuration">The declaration.</param>
    /// <param name="executables">Finds the programs that no search path holds.</param>
    /// <param name="observer">Runs the mise lookups.</param>
    /// <param name="homeDirectory">The absolute home directory.</param>
    /// <param name="cancellationToken">Cancels the lookups.</param>
    /// <returns>The resolver.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="homeDirectory"/> is not an absolute path.</exception>
    public static async Task<PackagePrograms> Select(
        PackagesConfiguration configuration, IExecutableResolver executables, IProcessRunner observer, string homeDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(observer);
        PackageReaderSupport.RequireAbsolute(homeDirectory, nameof(homeDirectory));
        var searchPath = string.Join(Path.PathSeparator, configuration.Installation.SearchPaths.Select(directory => Path.Combine(homeDirectory, directory)));
        var programs = new PackagePrograms(executables, searchPath, mise: null);
        if (!configuration.Installation.NpmThroughMise || !configuration.Packages.Managers.Contains(PackageManagerKind.Npm))
        {
            return programs;
        }

        var mise = await MisePackageTools.Select(programs, programs.Wrap(observer), homeDirectory, cancellationToken).ConfigureAwait(false);
        return new PackagePrograms(executables, searchPath, mise);
    }

    /// <inheritdoc />
    public string? Find(string command) => _mise is not null
        ? _mise.Find(command)
        : (_searchPath.Length == 0 ? null : new PathExecutableResolver(_searchPath, OperatingSystem.IsWindows()).Find(command)) ?? _executables.Find(command);

    /// <summary>
    /// Returns a runner that starts the selected npm through mise and puts the search paths before the <c>PATH</c> of every
    /// program except <c>sudo</c>.
    /// </summary>
    /// <param name="runner">Runs the processes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
    public IProcessRunner Wrap(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        var searching = _searchPath.Length == 0 ? runner : new SearchPathRunner(_searchPath, runner);
        return _mise?.Wrap(searching) ?? searching;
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
