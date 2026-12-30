using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// The steps that set up a machine through SSH: its committed files, the .NET SDK, the pinned tools, and a comparison of its settings. Observing
/// them leaves nothing on the machine, and no step changes the settings.
/// </summary>
public sealed class RemoteSteps
{
    private const int Current = 0;
    private const int Differs = 1;

    private readonly RemoteDeclaration _declaration;
    private readonly RemoteFiles _files;
    private readonly RemoteHost _host;
    private readonly Dictionary<string, string[]> _notes = new(StringComparer.Ordinal);
    private bool _hasFiles;
    private bool _hasDotnet;
    private bool _hasTools;

    private RemoteSteps(RemoteDeclaration declaration, RemoteFiles files, RemoteHost host)
    {
        _declaration = declaration;
        _files = files;
        _host = host;
        Steps =
        [
            Step("remote-files", ObserveFiles),
            Step("remote-dotnet", ObserveDotnet),
            Step("remote-tools", ObserveTools),
            Step("remote-settings", ObserveSettings),
        ];
    }

    /// <summary>Gets the steps in the order in which they run. Each needs the one before it.</summary>
    public IReadOnlyList<IConvergenceStep> Steps { get; }

    /// <summary>Gets what the machine reported in the last observation of each step. The text comes from the machine and can have control characters.</summary>
    public IReadOnlyList<string> Notes => [.. Steps.SelectMany(step => _notes.GetValueOrDefault(step.Name, []).Select(note => $"{step.Name}: {note}"))];

    /// <summary>Reads the committed files of the profile and creates the steps. It does not connect to the machine.</summary>
    /// <param name="configuration">The configuration of the profile, with a <c>remote</c> section.</param>
    /// <param name="root">The absolute directory of the profile below its Git repository, without links in its path.</param>
    /// <param name="host">The computer that connects to the machine.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The steps.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The configuration has no <c>remote</c> section, the computer has no SSH client or Git, or the files are not all committed.
    /// </exception>
    public static async Task<RemoteSteps> Create(WorkstationConfiguration configuration, string root, WorkstationHost host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        var declaration = configuration.Remote ?? throw new InvalidOperationException($"{WorkstationConfiguration.RelativePath} has no remote section, which this command needs.");
        var ssh = host.FindSsh() ?? throw new InvalidOperationException("ssh was not found on PATH.");
        var files = await RemoteFiles.Read(root, cancellationToken).ConfigureAwait(false);
        return new RemoteSteps(declaration, files, new RemoteHost(declaration.Host, ssh));
    }

    private static IConvergenceStep Step(string name, Func<CancellationToken, Task<StepObservation>> observe) =>
        ConvergenceStep.From(name, async cancellationToken => await StepGuard.Observe(async () => await observe(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));

    private async Task<StepObservation> ObserveFiles(CancellationToken cancellationToken)
    {
        _hasFiles = false;
        var output = await _host.Run(RemoteScripts.List, default, [_declaration.Directory], cancellationToken).ConfigureAwait(false);
        var installed = Installed(output.ExitCode == 0 ? output.StandardOutput : throw HostProgram.Failed("Reading the files of the machine", output));
        string[] differences =
        [
            .. _files.Hashes.Where(file => !installed.ContainsKey(file.Key)).Select(static file => $"new: {file.Key}").Order(StringComparer.Ordinal),
            .. _files.Hashes.Where(file => installed.TryGetValue(file.Key, out var hash) && hash != file.Value).Select(static file => $"changed: {file.Key}").Order(StringComparer.Ordinal),
            .. installed.Keys.Where(path => !_files.Hashes.ContainsKey(path)).Select(static path => $"removed: {path}").Order(StringComparer.Ordinal),
        ];
        _notes["remote-files"] = differences;
        _hasFiles = differences.Length == 0;
        return _hasFiles ? StepObservation.Satisfied() : Change(
            $"put the {_files.Hashes.Count} files of commit {_files.Commit[..12]} into ~/{_declaration.Directory}/files of {_host.Name}",
            RemoteScripts.Replace,
            _files.Archive,
            [_declaration.Directory, _files.ArchiveHash]);
    }

    private async Task<StepObservation> ObserveDotnet(CancellationToken cancellationToken)
    {
        _hasDotnet = await Matches("remote-dotnet", RemoteScripts.CheckDotnet, _files.Archive, [_files.ArchiveHash], cancellationToken).ConfigureAwait(false);
        return _hasDotnet
            ? StepObservation.Satisfied()
            : Change($"install the .NET SDK of global.json into ~/.dotnet of {_host.Name}", RemoteScripts.InstallDotnet, default, [_declaration.Directory]);
    }

    private async Task<StepObservation> ObserveTools(CancellationToken cancellationToken)
    {
        // WHY: Only the pinned CI tool can compare the tools, and it needs the SDK.
        _hasTools = _hasDotnet
            && await Matches("remote-tools", RemoteScripts.CheckTools, _files.Archive, [_files.ArchiveHash, _files.Profile], cancellationToken).ConfigureAwait(false);
        return _hasTools ? StepObservation.Satisfied() : Change(
            _hasDotnet ? $"install or update the pinned tools of {_host.Name}" : $"compare the tools of {_host.Name} after the SDK is there, and install what differs",
            RemoteScripts.InstallTools,
            default,
            [_declaration.Directory, _files.Profile]);
    }

    private async Task<StepObservation> ObserveSettings(CancellationToken cancellationToken)
    {
        if (!_hasFiles || !_hasTools)
        {
            return StepGuard.Planned([Manual("compare the settings after the files and the tools are there")]);
        }

        return await Matches("remote-settings", RemoteScripts.CheckSettings, default, [_declaration.Directory, _files.Profile], cancellationToken).ConfigureAwait(false)
            ? StepObservation.Satisfied()
            : StepGuard.Planned([Manual("change the settings that differ")]);
    }

    /// <summary>Runs a script that exits with 0 when the machine matches and with 1 when it differs, and keeps what it reported.</summary>
    private async Task<bool> Matches(string step, string script, ReadOnlyMemory<byte> input, string[] arguments, CancellationToken cancellationToken)
    {
        _notes[step] = [];
        var output = await _host.Run(script, input, arguments, cancellationToken).ConfigureAwait(false);
        // WHY: converge names on the error output the sections that it did not compare, also when everything else matches.
        string[] printed = output.ExitCode == Current ? [] : HostProgram.Lines(output.StandardOutput);
        _notes[step] = [.. printed, .. HostProgram.Lines(output.StandardError)];
        return output.ExitCode is Current or Differs ? output.ExitCode == Current : throw HostProgram.Failed("The check on the machine", output);
    }

    private StepObservation Change(string description, string script, ReadOnlyMemory<byte> input, string[] arguments) =>
        StepGuard.Planned([StepGuard.Change(description, ChangePrivilege.Unprivileged, async cancellationToken =>
        {
            var output = await _host.Run(script, input, arguments, cancellationToken).ConfigureAwait(false);
            if (output.ExitCode != 0)
            {
                throw HostProgram.Failed("The change on the machine", output);
            }
        })]);

    /// <summary>Creates a change that only a person can start on the machine.</summary>
    private static PlannedChange Manual(string description) => StepGuard.Change(description, ChangePrivilege.Unprivileged, static _ =>
        throw new InvalidOperationException("This command does not change the settings. Run workstation converge apply on the machine."));

    /// <summary>Reads lines with a hash of 64 characters or a word, two separators, and a path that starts with <c>./</c>.</summary>
    private static Dictionary<string, string> Installed(string output)
    {
        Dictionary<string, string> installed = new(StringComparer.Ordinal);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var start = Array.IndexOf(lines, RemoteScripts.ListStart);
        if (start < 0)
        {
            throw new InvalidOperationException("The machine did not list its files.");
        }

        foreach (var line in lines[(start + 1)..])
        {
            var end = line.IndexOf(' ', StringComparison.Ordinal);
            var isEntry = end > 0 && line.Length > end + 4 && line.AsSpan(end + 2).StartsWith("./", StringComparison.Ordinal);
            installed[isEntry ? line[(end + 4)..] : line] = isEntry ? line[..end] : string.Empty;
        }

        return installed;
    }
}
