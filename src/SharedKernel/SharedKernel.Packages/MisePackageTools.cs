using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Selects the npm of the active mise installation and runs it through <c>mise exec</c>. The npm launcher finds
/// <c>node</c> through <c>PATH</c>, so starting it directly can reach an unrelated Node. mise installs nothing and stays
/// offline, and runs from the given directory, so the caller's directory never selects the tools.
/// </summary>
public sealed class MisePackageTools : IExecutableResolver
{
    private readonly IExecutableResolver _executables;
    private readonly string? _mise;
    private readonly string? _npm;
    private readonly string _workingDirectory;

    private MisePackageTools(IExecutableResolver executables, string? mise, string? npm, string workingDirectory)
    {
        _executables = executables;
        _mise = mise;
        _npm = npm;
        _workingDirectory = workingDirectory;
    }

    /// <summary>Asks mise for the selected <c>node</c> and <c>npm</c>. Without both, <see cref="Find"/> finds no npm.</summary>
    /// <param name="executables">Finds <c>mise</c> and every program other than npm.</param>
    /// <param name="observer">Runs the two read-only mise lookups.</param>
    /// <param name="workingDirectory">The absolute directory whose mise configuration selects the tools, such as the home directory.</param>
    /// <param name="cancellationToken">Cancels the lookups.</param>
    /// <returns>The resolver.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is not an absolute path.</exception>
    public static async Task<MisePackageTools> Select(
        IExecutableResolver executables, IProcessRunner observer, string workingDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(observer);
        PackageReaderSupport.RequireAbsolute(workingDirectory, nameof(workingDirectory));
        var mise = executables.Find("mise");
        var npm = mise is null || await Which(observer, mise, "node", workingDirectory, cancellationToken).ConfigureAwait(false) is null
            ? null
            : await Which(observer, mise, "npm", workingDirectory, cancellationToken).ConfigureAwait(false);
        return new MisePackageTools(executables, mise, npm, workingDirectory);
    }

    /// <inheritdoc />
    public string? Find(string command) => command == "npm" ? _npm : _executables.Find(command);

    /// <summary>Returns a runner that starts the selected npm through mise and every other program unchanged.</summary>
    /// <param name="runner">Runs the processes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
    public IProcessRunner Wrap(IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        return new Runner(this, runner);
    }

    private static async Task<string?> Which(IProcessRunner observer, string mise, string tool, string workingDirectory, CancellationToken cancellationToken)
    {
        var lookup = PackageReaderSupport.CreateStartInfo(mise, ["which", tool]);
        Isolate(lookup, workingDirectory);
        var result = await observer.Run(lookup, null, cancellationToken).ConfigureAwait(false);
        var path = result.StandardOutput.Trim();

        return result.ExitCode == 0 && Path.IsPathFullyQualified(path) && Path.GetFileNameWithoutExtension(path) == tool ? path : null;
    }

    /// <summary>Makes a mise run read only its configuration in <paramref name="workingDirectory"/>, install nothing, and stay offline.</summary>
    internal static void Isolate(ProcessStartInfo startInfo, string workingDirectory)
    {
        startInfo.WorkingDirectory = workingDirectory;
        startInfo.Environment["MISE_AUTO_INSTALL"] = "false";
        startInfo.Environment["MISE_EXEC_AUTO_INSTALL"] = "false";
        startInfo.Environment["MISE_OFFLINE"] = "true";
    }

    private sealed class Runner(MisePackageTools tools, IProcessRunner inner) : IProcessRunner
    {
        public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(startInfo);
            if (tools._npm is { } npm && startInfo.FileName == npm)
            {
                startInfo.FileName = tools._mise!;
                string[] prefix = ["exec", "--no-deps", "--", npm];
                for (var index = 0; index < prefix.Length; index++)
                {
                    startInfo.ArgumentList.Insert(index, prefix[index]);
                }

                Isolate(startInfo, tools._workingDirectory);
            }

            return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
        }
    }
}
