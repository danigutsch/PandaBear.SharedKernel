using System.Runtime.Versioning;
using System.Text;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Installs drop-in files for units of the system manager as root, and makes systemd read them. It never starts, stops, or restarts a unit. When a
/// part fails, or systemd can no longer load a unit, the previous files come back.
/// </summary>
public sealed class SystemdDropInsStep : IConvergenceStep
{
    private const string Header = "# Written by the systemd-dropins step of SharedKernel.Workstation. Changes by hand are replaced.\n";

    private static readonly string[] Reload = ["/usr/bin/systemctl", "daemon-reload"];

    private readonly SystemdDropInsDeclaration _declaration;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public SystemdDropInsStep(SystemdDropInsDeclaration declaration, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "systemd-dropins";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step needs Linux.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        List<SystemFile> changed = [];
        foreach (var entry in _declaration.Files)
        {
            var content = Encoding.UTF8.GetBytes(Header + entry.Text());
            var file = await SystemFile.Read(_observer, SystemRoot, entry.Path, _ => content, cancellationToken).ConfigureAwait(false);
            if (file.Previous is { } previous && !previous.Content.Span.StartsWith(Encoding.UTF8.GetBytes(Header)))
            {
                throw new InvalidOperationException($"Another program wrote {entry.Path}. Move it away first.");
            }

            if (!file.IsInstalled)
            {
                changed.Add(file);
            }
        }

        var needsReload = await RequireUnits(cancellationToken).ConfigureAwait(false);
        if (changed.Count == 0 && !needsReload)
        {
            return StepObservation.Satisfied();
        }

        _ = StagingDirectory.Require(_runtimeDirectory);
        SshListenerPrograms programs = new(_observer, _privileged, SshListenerPrograms.DefaultLimit);
        SystemFilesChange change = new(changed, programs, SystemRoot, _runtimeDirectory)
        {
            Activate = async token =>
            {
                await programs.Run(Reload, token).ConfigureAwait(false);
                _ = await RequireUnits(token).ConfigureAwait(false);
            },
            Reactivation = [Reload],
        };
        var description = string.Join("; ", [.. changed.Select(static file => file.Description), "reload systemd"]);
        return StepObservation.Changes([StepGuard.Change(description, ChangePrivilege.Elevated, change.Apply)]);
    }

    /// <summary>Checks that systemd has every unit, and that the options of a mount are for a tmpfs.</summary>
    /// <returns>Whether systemd still has to read a file of one of the units.</returns>
    private async Task<bool> RequireUnits(CancellationToken cancellationToken)
    {
        var needsReload = false;
        foreach (var entry in _declaration.Files)
        {
            var startInfo = HostProgram.StartInfo(Reload[0], "show", "--property=Id,LoadState,NeedDaemonReload,Type", "--", entry.Unit);
            var output = await HostProgram.Output(_observer, startInfo, $"systemctl show {entry.Unit}", cancellationToken).ConfigureAwait(false);
            var state = HostProgram.Lines(output);
            var load = Property(state, "LoadState=");
            if (load != "loaded")
            {
                throw new InvalidOperationException($"systemd reports {entry.Unit} as {load}, not as loaded.");
            }

            // WHY: The declaration compares names, so another name of a unit would pass by the units that need an acknowledgement.
            var id = Property(state, "Id=");
            if (id != entry.Unit)
            {
                throw new InvalidOperationException($"{entry.Unit} is another name of {id}. Declare that one.");
            }

            if (entry.HasMountOptions && !state.Contains("Type=tmpfs", StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"{entry.Unit} is no mount of a tmpfs, and only the options of one can be set.");
            }

            needsReload |= state.Contains("NeedDaemonReload=yes", StringComparer.Ordinal);
        }

        return needsReload;
    }

    private static string Property(string[] state, string name) =>
        state.FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal))?[name.Length..] ?? "unknown";
}
