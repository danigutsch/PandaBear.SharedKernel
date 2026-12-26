using System.Diagnostics;
using System.Text;
using System.Text.Json;
using SharedKernel.ConfigurationFiles;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Runs configured checks on nonempty Git-index file selections.</summary>
public static class TrackedCheckRunner
{
    /// <summary>The owner-editable configuration that the scaffold can write.</summary>
    public const string ConfigurationPath = ".config/sharedkernel-checks.json";

    private const int OutputLimit = 8 * 1024 * 1024;

    /// <summary>Runs each configured lane and reports checks, skips, and failures, each executed lane and the run with its duration.</summary>
    /// <param name="directory">A directory in the Git work tree.</param>
    /// <param name="configuration">The path of the configuration relative to the top level of the work tree.</param>
    /// <param name="baseCommit">
    /// The commit to compare <c>HEAD</c> with, so that only a lane whose inputs changed runs. Every lane runs when it is
    /// <see langword="null"/>, and also, with a reported reason, when it is empty, Git cannot compare it, or the configuration changed.
    /// </param>
    /// <param name="strict">Whether an unavailable tool is a failure.</param>
    /// <param name="output">Receives the report.</param>
    /// <param name="error">Receives the error output of the lanes.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>0 when no lane failed and a lane ran or was skipped as unchanged, otherwise 1.</returns>
    /// <exception cref="ArgumentNullException">An output writer is null.</exception>
    /// <exception cref="InvalidOperationException">The configuration is too large or invalid.</exception>
    public static async Task<int> Run(string directory, string configuration, string? baseCommit, bool strict, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var report = new TrackedCheckReport(output);
        var root = await FindRoot(GitProcess.Default, directory, ct).ConfigureAwait(false);
        if (root is null)
        {
            await report.Fail("checks require a Git work tree", ct).ConfigureAwait(false);
            return await report.Complete(ct).ConfigureAwait(false);
        }

        return await RunLanes(new Selection(root, configuration, baseCommit, strict, Isolated: false), report, output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Checks the commit that is checked out, not the work tree: fetches <c>HEAD</c> into a scratch repository, applies the
    /// repository baseline there when the commit holds <see cref="ConsumerConfigurationFile.RelativePath"/>, fails when that
    /// changes a tracked file or creates a file, and then runs the lanes as <see cref="Run"/> does. A lane starts with the environment variables of <see cref="IsolatedEnvironment"/> only.
    /// </summary>
    /// <param name="directory">A directory in the Git work tree.</param>
    /// <param name="configuration">The path of the configuration relative to the top level of the work tree.</param>
    /// <param name="baseCommit">The commit to compare <c>HEAD</c> with, as for <see cref="Run"/>. It is fetched when the work tree holds it.</param>
    /// <param name="strict">Whether an unavailable tool is a failure.</param>
    /// <param name="output">Receives the report.</param>
    /// <param name="error">Receives the error output of the baseline and the lanes.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>0 when the commit matches its baseline, no lane failed and a lane ran or was skipped as unchanged, otherwise 1.</returns>
    /// <exception cref="ArgumentNullException">An output writer is null.</exception>
    /// <exception cref="InvalidOperationException">The configuration is too large or invalid, or Git cannot fetch the commit.</exception>
    public static async Task<int> RunIsolated(string directory, string configuration, string? baseCommit, bool strict, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var report = new TrackedCheckReport(output);
        var source = await FindRoot(GitProcess.Default, directory, ct).ConfigureAwait(false);
        if (source is null)
        {
            await report.Fail("checks require a Git work tree", ct).ConfigureAwait(false);
            return await report.Complete(ct).ConfigureAwait(false);
        }

        using var checkout = await TrackedCheckCheckout.Create(source, baseCommit, ct).ConfigureAwait(false);
        var problem = await checkout.FindBaselineDifference(output, error, ct).ConfigureAwait(false);
        if (problem is not null)
        {
            await report.Fail(problem, ct).ConfigureAwait(false);
            return await report.Complete(ct).ConfigureAwait(false);
        }

        return await RunLanes(new Selection(checkout.Root, configuration, baseCommit, strict, Isolated: true), report, output, error, ct).ConfigureAwait(false);
    }

    /// <summary>Gets the names of the environment variables that a lane of <see cref="RunIsolated"/> inherits.</summary>
    public static IReadOnlyList<string> IsolatedEnvironment => TrackedCheckCheckout.InheritedEnvironment;

    private static async Task<int> RunLanes(Selection selection, TrackedCheckReport report, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var git = GitProcess.Default;
        var root = selection.Root;
        var path = RepositoryPath.Parse(selection.Configuration).ResolveUnder(root);
        var content = await BoundedReader.ReadFile(path, JsonConfigurationFile.MaxBytes, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The tracked-check configuration exceeds 1 MiB.");
        using var document = JsonDocument.Parse(content);
        var lanes = TrackedCheckLane.ReadAll(document.RootElement);
        var changes = await TrackedCheckChanges.Read(root, selection.BaseCommit, selection.Configuration, ct).ConfigureAwait(false);
        await changes.Report(output, ct).ConfigureAwait(false);
        var process = new BoundedProcessRunner(TimeSpan.FromMinutes(30));

        foreach (var lane in lanes)
        {
            var name = ControlCharacters.Escape(lane.Name);
            var files = await SelectFiles(git, root, lane, changes, report, error, ct).ConfigureAwait(false);
            if (files is null)
            {
                continue;
            }

            if (files.Length == 0)
            {
                await report.SkipUnchanged(name, ct).ConfigureAwait(false);
                continue;
            }

            var executable = Resolve(lane.Command[0], root);
            report.StartLane();
            var exitCode = executable is null
                ? TrackedCheckReport.ToolUnavailable
                : await RunLane(process, CreateStart(executable, lane.Command, selection), files, output, error, ct).ConfigureAwait(false);
            await report.Finish(name, exitCode, selection.Strict, ct).ConfigureAwait(false);
        }

        return await report.Complete(ct).ConfigureAwait(false);
    }

    private static ProcessStartInfo CreateStart(string executable, IReadOnlyList<string> command, Selection selection)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = selection.Root };
        foreach (var argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        if (selection.Isolated)
        {
            TrackedCheckCheckout.ReduceEnvironment(start);
        }

        return start;
    }

    private static async Task<string?> FindRoot(GitProcess git, string directory, CancellationToken ct)
    {
        var probe = git.CreateStartInfo(directory, ["rev-parse", "--show-toplevel"]);
        var repository = await git.Run(probe, 32 * 1024, ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);
        return repository.ExitCode == 0 ? Encoding.UTF8.GetString(repository.StandardOutput.Span).TrimEnd('\r', '\n') : null;
    }

    /// <summary>Returns the tracked files of a lane, none when no input of the lane changed, or <see langword="null"/> after it reports why the lane fails.</summary>
    private static async Task<string[]?> SelectFiles(GitProcess git, string root, TrackedCheckLane lane, TrackedCheckChanges changes,
        TrackedCheckReport report, TextWriter error, CancellationToken ct)
    {
        var problem = "Git index inspection failed";
        try
        {
            var matching = await GitTrackedFiles.Read(git, root, [lane.Pathspec], ct).ConfigureAwait(false);
            string[] files = [.. matching.Where(file => PresentInCheckout(root, file))];
            if (files.Length > 0)
            {
                problem = "Git change inspection failed";
                return await changes.Select(lane.Pathspec, lane.Changes, ct).ConfigureAwait(false) ? files : [];
            }

            problem = "no tracked files";
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException && !ct.IsCancellationRequested)
        {
            await error.WriteLineAsync(ControlCharacters.Escape(exception.Message).AsMemory(), ct).ConfigureAwait(false);
        }

        await report.Fail($"{ControlCharacters.Escape(lane.Name)} ({problem})", ct).ConfigureAwait(false);
        return null;
    }

    private static string? Resolve(string command, string root)
    {
        if (!command.Contains('/', StringComparison.Ordinal) && !command.Contains('\\', StringComparison.Ordinal))
        {
            return PathExecutableResolver.Default.Find(command);
        }

        var path = Path.GetFullPath(command, root);
        return File.Exists(path) ? path : null;
    }

    private static bool PresentInCheckout(string root, string file)
    {
        var path = new FileInfo(Path.Combine(root, file));
        return path.Exists && path.LinkTarget is null;
    }

    private static async Task<int> RunLane(BoundedProcessRunner process, ProcessStartInfo start,
        IReadOnlyList<string> files, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var paths = Encoding.UTF8.GetBytes(string.Join('\0', files) + '\0');
        try
        {
            var result = await process.Capture(start, paths, OutputLimit, OutputLimit, ct).ConfigureAwait(false);
            if (!result.StandardOutput.IsEmpty)
            {
                var text = Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n');
                await output.WriteLineAsync(text.AsMemory(), ct).ConfigureAwait(false);
            }
            await error.WriteAsync(result.StandardError.AsMemory(), ct).ConfigureAwait(false);
            return result.ExitCode;
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException && !ct.IsCancellationRequested)
        {
            await error.WriteLineAsync(ControlCharacters.Escape(exception.Message).AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private sealed record Selection(string Root, string Configuration, string? BaseCommit, bool Strict, bool Isolated);
}
