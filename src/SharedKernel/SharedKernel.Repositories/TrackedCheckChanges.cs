using System.Text;
using System.Text.Json;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Decides which check lanes the files that differ between a base commit and <c>HEAD</c> select.</summary>
internal sealed class TrackedCheckChanges
{
    private const int MaxOutputBytes = 64 * 1024 * 1024;

    private readonly string _root;
    private readonly string? _base;
    private readonly string? _everyLaneReason;

    private TrackedCheckChanges(string root, string? baseCommit, string? everyLaneReason)
    {
        _root = root;
        _base = baseCommit;
        _everyLaneReason = everyLaneReason;
    }

    /// <summary>Reads the optional <c>changes</c> of a lane: the pathspecs of its inputs besides its own files.</summary>
    /// <param name="lane">The lane of the check configuration.</param>
    /// <param name="number">The position of the lane, for the message.</param>
    /// <exception cref="InvalidOperationException">The value is not a nonempty array of pathspecs.</exception>
    public static string[] ReadPathspecs(JsonElement lane, int number)
    {
        if (!lane.TryGetProperty("changes", out var array))
        {
            return [];
        }

        string[] pathspecs = array.ValueKind == JsonValueKind.Array
            ? [.. array.EnumerateArray().Select(static element => element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : string.Empty)]
            : [];
        return pathspecs.Length > 0 && pathspecs.All(static pathspec => !string.IsNullOrWhiteSpace(pathspec) && !pathspec.Contains('\0', StringComparison.Ordinal))
            ? pathspecs
            : throw new InvalidOperationException($"Lane {number} changes must be a nonempty array of Git pathspecs.");
    }

    /// <summary>Compares the base with <c>HEAD</c>. Every lane is selected when that is not possible or the configuration changed.</summary>
    /// <param name="root">The top level of the Git work tree.</param>
    /// <param name="baseCommit">The base, or <see langword="null"/> to select every lane without a reason.</param>
    /// <param name="configuration">The path of the check configuration relative to the root.</param>
    /// <param name="ct">Cancels the Git runs.</param>
    public static async Task<TrackedCheckChanges> Read(string root, string? baseCommit, string configuration, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(baseCommit))
        {
            return new TrackedCheckChanges(root, null, baseCommit is null ? null : "--base is empty");
        }

        var resolved = await TryRun(root, ["rev-parse", "--verify", "--quiet", "--end-of-options", baseCommit + "^{commit}"], ct).ConfigureAwait(false);
        if (resolved is not { ExitCode: 0 })
        {
            return new TrackedCheckChanges(root, null, $"the base commit cannot be found: {ControlCharacters.Escape(baseCommit)}");
        }

        // WHY: Listing every change first shows that Git can compare the commits, so a later failure is that of a lane's pathspec.
        var commit = Encoding.UTF8.GetString(resolved.StandardOutput.Span).Trim();
        var changes = await TryRun(root, Compare("--name-only", commit, []), ct).ConfigureAwait(false);
        if (changes is not { ExitCode: 0 })
        {
            return new TrackedCheckChanges(root, null, "the changes since the base cannot be read");
        }

        var paths = Encoding.UTF8.GetString(changes.StandardOutput.Span).Split('\0');
        return paths.Contains(configuration, StringComparer.Ordinal)
            ? new TrackedCheckChanges(root, null, $"the check configuration changed: {ControlCharacters.Escape(configuration)}")
            : new TrackedCheckChanges(root, commit, null);
    }

    /// <summary>Writes why every lane runs although the caller named a base. Writes nothing when changes select the lanes or there is no base.</summary>
    /// <param name="output">Receives the line.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task Report(TextWriter output, CancellationToken ct)
    {
        if (_everyLaneReason is not null)
        {
            await output.WriteLineAsync($"run every lane: {_everyLaneReason}".AsMemory(), ct).ConfigureAwait(false);
        }
    }

    /// <summary>Returns whether a changed file matches the pathspec of a lane or one of its other inputs.</summary>
    /// <param name="pathspec">The pathspec of the input files.</param>
    /// <param name="otherInputs">The pathspecs of the other inputs. An exclusion among them does not apply to <paramref name="pathspec"/>.</param>
    /// <param name="ct">Cancels the Git runs.</param>
    /// <exception cref="InvalidOperationException">Git refuses a pathspec.</exception>
    public async Task<bool> Select(string pathspec, IReadOnlyList<string> otherInputs, CancellationToken ct) =>
        _base is null
        || await Changed(_base, [pathspec], ct).ConfigureAwait(false)
        || (otherInputs.Count > 0 && await Changed(_base, otherInputs, ct).ConfigureAwait(false));

    private async Task<bool> Changed(string commit, IReadOnlyList<string> pathspecs, CancellationToken ct)
    {
        var result = await TryRun(_root, Compare("--quiet", commit, pathspecs), ct).ConfigureAwait(false);
        return result?.ExitCode switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidOperationException("Git change inspection failed."),
        };
    }

    // WHY: Without rename detection a renamed file counts under its old and its new path.
    private static string[] Compare(string output, string commit, IReadOnlyList<string> pathspecs) =>
        ["diff-tree", "-r", "-z", output, "--no-renames", "--ignore-submodules=none", commit, "HEAD", "--", .. pathspecs];

    private static async Task<CapturedProcessOutput?> TryRun(string root, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            return await GitProcess.RunLocal(root, arguments, MaxOutputBytes, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
