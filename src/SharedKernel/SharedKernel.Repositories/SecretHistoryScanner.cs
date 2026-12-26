using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Scans commits for secrets with Gitleaks: all fetched history, the commits of a pull request, or the commits of a push.
/// The scanner reads an isolated copy of the verified objects and its output is never printed, because it can quote file
/// names and matched values.
/// </summary>
/// <param name="gitleaks">The absolute Gitleaks path, or <see langword="null"/> when Gitleaks is not installed.</param>
/// <param name="runProcess">Runs Gitleaks and returns its exit code.</param>
public sealed class SecretHistoryScanner(string? gitleaks, Func<ProcessStartInfo, CancellationToken, Task<int>> runProcess)
{
    private const int FindingExitCode = 19;

    private const string Incomplete = "Secret history verification failed. Check the checkout, selected commits and trusted scanner.";

    /// <summary>Creates a scanner that starts the <c>gitleaks</c> of <c>PATH</c>.</summary>
    /// <param name="configuration">The value of <see cref="Configuration"/>.</param>
    public static SecretHistoryScanner CreateInstalled(string? configuration) =>
        new(PathExecutableResolver.Default.Find("gitleaks"), SecurityScanner.RunProcess) { Configuration = configuration };

    /// <summary>
    /// Gets the Gitleaks configuration file, relative to the work tree root or absolute. Without it Gitleaks applies its
    /// default rules. A file of the work tree is controlled by the scanned commits; a caller that does not trust them
    /// names a file outside it.
    /// </summary>
    public string? Configuration { get; init; }

    /// <summary>Scans the selected history.</summary>
    /// <param name="root">The root of a complete checkout whose <c>HEAD</c> is the newest selected commit.</param>
    /// <param name="selection">
    /// <c>full</c> for every fetched branch and tag, <c>range</c> with the base and head commit of a pull request, or
    /// <c>push</c> with the previous and the new tip, where forty zeros as the previous tip select the whole ancestry.
    /// </param>
    /// <param name="output">Receives what was scanned.</param>
    /// <param name="error">Receives the failure, without any output of Git or the scanner.</param>
    /// <param name="ct">Cancels the scan.</param>
    /// <returns>0 for a clean history, 1 for a finding, 2 when the selection is invalid or the scan did not complete.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public async Task<int> Run(string root, IReadOnlyList<string> selection, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (!IsSelection(selection))
        {
            await error.WriteLineAsync("Expected full, range <base> <head>, or push <before> <after> with full commit IDs.".AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }

        if (gitleaks is null)
        {
            await error.WriteLineAsync("Secret history verification failed. Gitleaks is not installed.".AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }

        try
        {
            using var snapshot = await Open(root, selection, ct).ConfigureAwait(false);
            var exitCode = await runProcess(CreateStart(gitleaks, root, snapshot), ct).ConfigureAwait(false);
            if (exitCode is not (0 or FindingExitCode))
            {
                await error.WriteLineAsync(Incomplete.AsMemory(), ct).ConfigureAwait(false);
                return 2;
            }

            var commits = snapshot.CommitCount.ToString(CultureInfo.InvariantCulture);
            await output.WriteLineAsync($"Gitleaks scanned {Describe(selection, snapshot)} ({commits} commits).".AsMemory(), ct).ConfigureAwait(false);
            if (exitCode == 0)
            {
                return 0;
            }

            await error.WriteLineAsync("Gitleaks detected a finding. Review privately.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or InvalidDataException or ArgumentException
            or Win32Exception or TimeoutException or UnauthorizedAccessException && !ct.IsCancellationRequested)
        {
            await error.WriteLineAsync(Incomplete.AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }
    }

    private static bool IsSelection(IReadOnlyList<string> selection) => selection switch
    {
        ["full"] => true,
        ["range", var from, var to] => IsCommit(from) && IsCommit(to),
        ["push", var before, var after] => (IsCommit(before) || IsZero(before)) && IsCommit(after),
        _ => false,
    };

    private static bool IsZero(string value) => value.Length == 40 && value.All(static character => character == '0');

    private static bool IsCommit(string value) =>
        value.Length == 40 && !IsZero(value) && value.All(static character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static async Task<GitHistorySnapshot> Open(string root, IReadOnlyList<string> selection, CancellationToken ct)
    {
        var git = PathExecutableResolver.Default.Find("git") ?? throw new InvalidOperationException("Git is not installed.");
        return selection[0] switch
        {
            "full" => await GitHistorySnapshot.OpenAll(root, git, ct).ConfigureAwait(false),
            "range" => await GitHistorySnapshot.OpenRange(root, git, selection[1], selection[2], ct).ConfigureAwait(false),
            _ => await GitHistorySnapshot.OpenPush(root, git, selection[1], selection[2], ct).ConfigureAwait(false),
        };
    }

    private static string Describe(IReadOnlyList<string> selection, GitHistorySnapshot snapshot) => selection[0] switch
    {
        "full" => "all fetched history",
        "push" when snapshot.UsedFullHistoryFallback => "all fetched history after an unavailable previous push tip",
        "push" when IsZero(selection[1]) => "new head history",
        _ => "requested commit range",
    };

    private ProcessStartInfo CreateStart(string executable, string root, GitHistorySnapshot snapshot)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = snapshot.DirectoryPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (Configuration is not null)
        {
            start.ArgumentList.Add("--config=" + Path.GetFullPath(Configuration, root));
        }

        // WHY: The ignore file is named inside the scratch copy, where none exists, so a commit cannot suppress its own findings.
        string[] arguments =
        [
            "git", "--gitleaks-ignore-path=" + Path.Combine(snapshot.DirectoryPath, ".gitleaksignore"), "--no-banner", "--redact=100",
            "--ignore-gitleaks-allow", "--exit-code=" + FindingExitCode.ToString(CultureInfo.InvariantCulture),
            "--log-opts=--root --full-history --diff-merges=separate --no-renames --no-ext-diff --no-textconv --text " + snapshot.Revision, ".",
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        start.Environment["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        start.Environment["HOME"] = snapshot.DirectoryPath;
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_ALLOW_PROTOCOL"] = string.Empty;
        return start;
    }
}
