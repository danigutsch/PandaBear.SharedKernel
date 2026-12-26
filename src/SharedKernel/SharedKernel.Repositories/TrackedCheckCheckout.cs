using System.Diagnostics;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// A scratch repository that holds only the checked-out commit of a work tree, and its comparison base when the work
/// tree has it. Checks that run in it read the commit and cannot change the work tree.
/// </summary>
internal sealed class TrackedCheckCheckout : IDisposable
{
    // WHY: The baseline of a commit may name a hooks directory of that commit. Git of this type starts no hook and no file-system monitor.
    private static readonly string[] WithoutCommitPrograms = ["-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false"];

    private readonly DirectoryInfo _scratch;

    private TrackedCheckCheckout(DirectoryInfo scratch) => _scratch = scratch;

    /// <summary>Gets the root of the scratch work tree.</summary>
    public string Root => _scratch.FullName;

    /// <summary>Fetches <c>HEAD</c> of <paramref name="source"/>, and <paramref name="baseCommit"/> when it is a commit ID that the source holds.</summary>
    /// <param name="source">The root of the work tree to check.</param>
    /// <param name="baseCommit">The comparison base, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the fetch and deletes the scratch repository.</param>
    /// <exception cref="InvalidOperationException">Git cannot read or fetch the commit.</exception>
    public static async Task<TrackedCheckCheckout> Create(string source, string? baseCommit, CancellationToken ct)
    {
        var checkout = new TrackedCheckCheckout(Directory.CreateTempSubdirectory("tracked-check-"));
        try
        {
            var commit = await Git(source, source, ["rev-parse", "--verify", "HEAD^{commit}"], ct).ConfigureAwait(false);
            await Git(source, checkout.Root, ["init", "--quiet"], ct).ConfigureAwait(false);
            await checkout.Fetch(source, commit, ct).ConfigureAwait(false);
            await Git(source, checkout.Root, ["checkout", "--quiet", "--detach", "FETCH_HEAD"], ct).ConfigureAwait(false);
            if (IsObjectId(baseCommit))
            {
                try
                {
                    await checkout.Fetch(source, baseCommit!, ct).ConfigureAwait(false);
                }
                catch (InvalidOperationException)
                {
                    // WHY: The comparison reports a base that the scratch repository does not hold and then runs every lane.
                }
            }

            return checkout;
        }
        catch
        {
            checkout.Dispose();
            throw;
        }
    }

    /// <summary>Gets the names of the environment variables that a check in the scratch repository inherits.</summary>
    public static IReadOnlyList<string> InheritedEnvironment { get; } =
        ["PATH", "HOME", "TMPDIR", "DOTNET_ROOT", "DOTNET_CLI_HOME", "DOTNET_CLI_TELEMETRY_OPTOUT", "XDG_DATA_HOME", "XDG_CACHE_HOME", "LANG", "LC_ALL", "CI"];

    /// <summary>Leaves a process only the variables of <see cref="InheritedEnvironment"/> that this process has, and stops Git from prompting.</summary>
    /// <param name="start">The process to start.</param>
    public static void ReduceEnvironment(ProcessStartInfo start)
    {
        start.Environment.Clear();
        foreach (var name in InheritedEnvironment)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }

        // WHY: A lane has no terminal, so a Git that asks for a credential would wait until the lane times out.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
    }

    /// <summary>Applies the baseline and returns what it changed in a checkout of a commit, or <see langword="null"/> when the commit already matches it.</summary>
    public async Task<string?> FindBaselineDifference(TextWriter output, TextWriter error, CancellationToken ct)
    {
        if (!File.Exists(Path.Combine(Root, ConsumerConfigurationFile.RelativePath)))
        {
            return null;
        }

        if (await RepositoryBaseline.Apply(Root, force: true, output, error, ct).ConfigureAwait(false) != 0)
        {
            return "the baseline cannot be applied to the commit";
        }

        var tracked = await GitProcess.RunLocal(Root, [.. WithoutCommitPrograms, "diff", "--quiet", "HEAD", "--"], 32 * 1024, ct).ConfigureAwait(false);
        if (tracked.ExitCode != 0)
        {
            return "a tracked file of the commit differs from the baseline";
        }

        var untracked = await GitProcess.RunLocal(Root, [.. WithoutCommitPrograms, "ls-files", "--others", "-z"], 1024 * 1024, ct).ConfigureAwait(false);
        return untracked.ExitCode == 0 && untracked.StandardOutput.IsEmpty ? null : "the baseline creates a file that the commit does not hold";
    }

    /// <summary>Deletes the scratch repository.</summary>
    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            // WORKAROUND: Git writes its objects read-only, which stops a recursive delete on Windows. Links are skipped, so
            // a link that a check left behind does not lead out of the scratch repository.
            var withoutLinks = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            foreach (var file in _scratch.EnumerateFiles("*", withoutLinks))
            {
                file.Attributes = FileAttributes.Normal;
            }
        }

        _scratch.Delete(recursive: true);
    }

    private static bool IsObjectId(string? value) =>
        value is { Length: 40 or 64 } && value.All(static character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    // WHY: A file transport fetch also works when the work tree is a shallow, detached checkout.
    private async Task Fetch(string source, string commit, CancellationToken ct) =>
        await Git(source, Root, ["-c", "protocol.file.allow=always", "fetch", "--quiet", "--no-tags", "--depth=1", new Uri(source + "/").AbsoluteUri, commit], ct)
            .ConfigureAwait(false);

    private static async Task<string> Git(string source, string directory, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var git = GitProcess.Default;
        var start = git.CreateStartInfo(directory, ["-c", "safe.directory=" + source, .. WithoutCommitPrograms, .. arguments]);
        var result = await git.Run(start, 32 * 1024, ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);
        return result.ExitCode == 0
            ? Encoding.UTF8.GetString(result.StandardOutput.Span).Trim()
            : throw new InvalidOperationException($"git {arguments[0]} failed with exit {result.ExitCode}: {result.StandardError.Trim()}");
    }
}
