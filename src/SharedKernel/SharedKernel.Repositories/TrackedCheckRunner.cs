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
    private const int ToolUnavailable = 77;

    /// <summary>Runs each configured lane and reports checks, skips, and failures.</summary>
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
        var git = GitProcess.Default;
        var root = await FindRoot(git, directory, ct).ConfigureAwait(false);
        if (root is null)
        {
            await output.WriteLineAsync("FAIL: checks require a Git work tree".AsMemory(), ct).ConfigureAwait(false);
            await output.WriteLineAsync("ran 0, skipped 0".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var path = RepositoryPath.Parse(configuration).ResolveUnder(root);
        var content = await BoundedReader.ReadFile(path, JsonConfigurationFile.MaxBytes, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The tracked-check configuration exceeds 1 MiB.");
        using var document = JsonDocument.Parse(content);
        var lanes = ReadLanes(document.RootElement);
        var changes = await TrackedCheckChanges.Read(root, baseCommit, configuration, ct).ConfigureAwait(false);
        await changes.Report(output, ct).ConfigureAwait(false);
        var process = new BoundedProcessRunner(TimeSpan.FromMinutes(30));
        var ran = 0;
        var skipped = 0;
        var unchanged = false;
        var failed = false;

        foreach (var lane in lanes)
        {
            var name = ControlCharacters.Escape(lane.Command[0]);
            var files = await SelectFiles(git, root, lane, changes, output, error, ct).ConfigureAwait(false);
            if (files is null)
            {
                failed = true;
                continue;
            }

            if (files.Length == 0)
            {
                await output.WriteLineAsync($"skip: {name} (no changed files)".AsMemory(), ct).ConfigureAwait(false);
                skipped++;
                unchanged = true;
                continue;
            }

            var executable = Resolve(lane.Command[0], root);
            var exitCode = executable is null
                ? ToolUnavailable
                : await RunLane(process, executable, root, lane.Command, files, output, error, ct).ConfigureAwait(false);
            switch (exitCode)
            {
                case ToolUnavailable when !strict:
                    await output.WriteLineAsync($"skip: {name} (tool unavailable)".AsMemory(), ct).ConfigureAwait(false);
                    skipped++;
                    break;
                case ToolUnavailable:
                    await output.WriteLineAsync($"FAIL: {name} (tool unavailable)".AsMemory(), ct).ConfigureAwait(false);
                    failed = true;
                    break;
                case 0:
                    await output.WriteLineAsync($"ok: {name}".AsMemory(), ct).ConfigureAwait(false);
                    ran++;
                    break;
                default:
                    await output.WriteLineAsync($"FAIL: {name} (exit {exitCode})".AsMemory(), ct).ConfigureAwait(false);
                    ran++;
                    failed = true;
                    break;
            }
        }

        if (ran == 0 && !failed && !unchanged)
        {
            await output.WriteLineAsync("FAIL: no checks ran".AsMemory(), ct).ConfigureAwait(false);
            failed = true;
        }

        await output.WriteLineAsync($"ran {ran}, skipped {skipped}".AsMemory(), ct).ConfigureAwait(false);
        return failed ? 1 : 0;
    }

    private static async Task<string?> FindRoot(GitProcess git, string directory, CancellationToken ct)
    {
        var probe = git.CreateStartInfo(directory, ["rev-parse", "--show-toplevel"]);
        var repository = await git.Run(probe, 32 * 1024, ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);
        return repository.ExitCode == 0 ? Encoding.UTF8.GetString(repository.StandardOutput.Span).TrimEnd('\r', '\n') : null;
    }

    /// <summary>Returns the tracked files of a lane, none when no input of the lane changed, or <see langword="null"/> after it reports why the lane fails.</summary>
    private static async Task<string[]?> SelectFiles(GitProcess git, string root, Lane lane, TrackedCheckChanges changes,
        TextWriter output, TextWriter error, CancellationToken ct)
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

        await output.WriteLineAsync($"FAIL: {ControlCharacters.Escape(lane.Command[0])} ({problem})".AsMemory(), ct).ConfigureAwait(false);
        return null;
    }

    private static List<Lane> ReadLanes(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("lanes", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The tracked-check configuration requires a lanes array.");
        }

        var lanes = new List<Lane>(array.GetArrayLength());
        foreach (var lane in array.EnumerateArray())
        {
            if (lane.ValueKind != JsonValueKind.Object
                || !lane.TryGetProperty("pathspec", out var pathspecValue) || pathspecValue.ValueKind != JsonValueKind.String
                || pathspecValue.GetString() is not { } pathspec || string.IsNullOrWhiteSpace(pathspec) || pathspec.Contains('\0', StringComparison.Ordinal)
                || !lane.TryGetProperty("command", out var elements) || elements.ValueKind != JsonValueKind.Array || elements.GetArrayLength() == 0)
            {
                throw new InvalidOperationException($"Lane {lanes.Count + 1} needs a Git pathspec and a nonempty command array.");
            }

            var command = new List<string>(elements.GetArrayLength());
            foreach (var element in elements.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } argument || argument.Contains('\0', StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Lane {lanes.Count + 1} command arguments must be strings without null characters.");
                }

                command.Add(argument);
            }

            if (string.IsNullOrWhiteSpace(command[0]))
            {
                throw new InvalidOperationException($"Lane {lanes.Count + 1} needs an executable name.");
            }

            lanes.Add(new Lane(pathspec, TrackedCheckChanges.ReadPathspecs(lane, lanes.Count + 1), command));
        }

        return lanes;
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

    private static async Task<int> RunLane(BoundedProcessRunner process, string executable, string root, IReadOnlyList<string> command,
        IReadOnlyList<string> files, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = root };
        foreach (var argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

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

    private sealed record Lane(string Pathspec, IReadOnlyList<string> Changes, IReadOnlyList<string> Command);
}
