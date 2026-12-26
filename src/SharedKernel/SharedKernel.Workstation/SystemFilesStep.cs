using System.Runtime.Versioning;
using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Installs the declared files below <c>/etc</c> as root, readable by everyone. Only the account or root may be able to change a source. A file
/// that this step did not write is kept beside the new one, and all previous files come back when a part fails.
/// </summary>
public sealed class SystemFilesStep : IConvergenceStep
{
    /// <summary>The record of what this step installed, one digest and path in each line. Only root can write below <c>/var/lib</c>.</summary>
    private const string Receipt = "/var/lib/sharedkernel-workstation/system-files.accepted";

    private static readonly string[] UpdateDconf = ["/usr/bin/dconf", "update"];

    private readonly SystemFilesDeclaration _declaration;
    private readonly string _root;
    private readonly string? _runtimeDirectory;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="root">The absolute repository root that the sources are below, with its symbolic links resolved by the caller.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), where files wait until root copies them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs the programs that change the host: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or <paramref name="root"/> is not absolute.</exception>
    public SystemFilesStep(SystemFilesDeclaration declaration, string root, string? runtimeDirectory, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(root) ? null : "The repository root must be an absolute path.", nameof(root));
        _declaration = declaration;
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _runtimeDirectory = runtimeDirectory;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Gets how long one command of root may run, which only a test changes.</summary>
    internal TimeSpan CommandLimit { get; init; } = SshListenerPrograms.DefaultLimit;

    /// <inheritdoc />
    public string Name => "system-files";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step needs Linux.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        if (_declaration.UpdateDconf && !File.Exists(Path.Join(SystemRoot, UpdateDconf[0])))
        {
            throw new InvalidOperationException($"{UpdateDconf[0]} is not installed, and updateDconf needs it.");
        }

        SystemFile.RequireDirectories(SystemRoot, Receipt);
        var record = await InstalledFile.ReadSystem(Path.Join(SystemRoot, Receipt), cancellationToken).ConfigureAwait(false);
        var accepted = record is null ? string.Empty : TemplateText.Decode(record.Content.Span);
        var known = accepted.Split('\n');
        List<SystemFile> files = [];
        foreach (var entry in _declaration.Files)
        {
            files.Add(await Read(entry, known, cancellationToken).ConfigureAwait(false));
        }

        var receipt = string.Concat(files.Select(static file => Line(file.Path, file.Content.Span) + "\n"));
        SystemFile[] changed = [.. files.Where(static file => !file.IsInstalled)];
        if (changed.Length == 0 && accepted == receipt)
        {
            return StepObservation.Satisfied();
        }

        _ = StagingDirectory.Require(_runtimeDirectory);
        SshListenerPrograms programs = new(_observer, _privileged, CommandLimit);
        SystemFilesChange change = new(changed, programs, SystemRoot, _runtimeDirectory)
        {
            Activate = _declaration.UpdateDconf ? async token => await programs.Run(UpdateDconf, token).ConfigureAwait(false) : static _ => Task.CompletedTask,
            Reactivation = _declaration.UpdateDconf ? [UpdateDconf] : [],
            Receipt = (Receipt, Encoding.UTF8.GetBytes(receipt)),
        };
        string[] parts = [.. changed.Select(static file => file.Description), .. _declaration.UpdateDconf ? ["update dconf"] : (string[])[], $"record the files in {Receipt}"];
        return StepObservation.Changes([StepGuard.Change(string.Join("; ", parts), ChangePrivilege.Elevated, change.Apply)]);
    }

    [SupportedOSPlatform("linux")]
    private async Task<SystemFile> Read(SystemFileEntry entry, string[] known, CancellationToken cancellationToken)
    {
        var source = await TrustedSource.Read(_root, RepositoryPath.Parse(entry.Source), cancellationToken).ConfigureAwait(false);
        if (source.IsEmpty)
        {
            throw new InvalidOperationException($"{entry.Source} is empty.");
        }

        var file = await SystemFile.Read(_observer, SystemRoot, entry.Target, _ => source, cancellationToken).ConfigureAwait(false);
        var isForeign = file.Previous is { } previous
            && !previous.Content.Span.SequenceEqual(source.Span)
            && !known.Contains(Line(entry.Target, previous.Content.Span), StringComparer.Ordinal);
        return isForeign && InstalledFile.Status(Path.Join(SystemRoot, file.Backup)) is not null
            ? throw new InvalidOperationException($"Another program wrote {file.Path}, and {file.Backup} already exists. Move one of them away.")
            : file with { KeepsPrevious = isForeign };
    }

    private static string Line(string path, ReadOnlySpan<byte> content) => $"{AuthorizedKeysText.Digest(content)}  {path}";
}
