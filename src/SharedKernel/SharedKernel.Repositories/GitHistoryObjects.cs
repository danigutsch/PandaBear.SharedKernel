using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>Reads local objects in an isolated Git environment and creates only verified commit refs in a new repository.</summary>
internal sealed class GitHistoryObjects(string executable, string home, string snapshot, CancellationToken ct)
{
    /// <summary>The previous object ID supplied when an event creates a ref.</summary>
    internal const string Zero = "0000000000000000000000000000000000000000";

    /// <summary>Whether a value is a full lowercase SHA-1 object ID.</summary>
    internal static bool IsId(string? value) => value is { Length: 40 } && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Verifies the checkout and attaches its self-contained object store to an empty repository.</summary>
    /// <exception cref="InvalidDataException">The checkout is incomplete, does not own its objects, or differs from the event.</exception>
    internal async Task<string> Attach(string source, string? expectedHead)
    {
        if (await Run(source, ["rev-parse", "--is-shallow-repository"]).ConfigureAwait(false) != "false")
        {
            throw new InvalidDataException("A complete checkout is required.");
        }

        var head = await Run(source, ["rev-parse", "--verify", "HEAD^{commit}"]).ConfigureAwait(false);
        if (!IsId(head) || (expectedHead is not null && expectedHead != head))
        {
            throw new InvalidDataException("The checkout does not match the requested head.");
        }

        var objects = await Run(source, ["rev-parse", "--path-format=absolute", "--git-path", "objects"]).ConfigureAwait(false);
        if (!Path.IsPathFullyQualified(objects) || objects.Contains('\n', StringComparison.Ordinal) || objects.Contains('\r', StringComparison.Ordinal)
            || Path.Exists(Path.Join(objects, "info", "alternates")) || Directory.EnumerateFiles(Path.Join(objects, "pack"), "*.promisor").Any())
        {
            throw new InvalidDataException("The checkout must contain its own complete Git objects.");
        }

        await Run(snapshot, ["init", "--quiet", "--object-format=sha1", "--template="]).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Join(snapshot, ".git", "objects", "info", "alternates"), objects + "\n", ct).ConfigureAwait(false);
        return head;
    }

    /// <summary>Selects a commit range or a full-history fallback using only the isolated object database.</summary>
    /// <exception cref="InvalidDataException">The requested base commit is unavailable or has the wrong type.</exception>
    internal async Task<(string Revision, bool Fallback)> Select(string head, string? before, bool push)
    {
        if (before is null)
        {
            return ("--all", false);
        }

        if (before == Zero)
        {
            return (head, false);
        }

        var type = await Run(snapshot, ["cat-file", "--batch-check=%(objecttype)"], before + "\n").ConfigureAwait(false);
        return type switch
        {
            "commit" => (before + ".." + head, false),
            _ when push && type == before + " missing" => ("--all", true),
            _ => throw new InvalidDataException("The requested base commit is unavailable or has the wrong type.")
        };
    }

    /// <summary>Imports peeled commit IDs under locally generated names without importing source config or ref names.</summary>
    /// <exception cref="InvalidDataException">A selected ref does not resolve to a commit.</exception>
    internal async Task CreateRefs(string source, string head, bool all)
    {
        var tips = new HashSet<string>(StringComparer.Ordinal) { head };
        if (all)
        {
            var refs = await Run(source, ["for-each-ref", "--format=%(objectname)", "refs/heads", "refs/remotes", "refs/tags"]).ConfigureAwait(false);
            foreach (var target in refs.Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal))
            {
                if (!IsId(target))
                {
                    throw new InvalidDataException("Invalid branch or tag.");
                }

                tips.Add(await Run(snapshot, ["rev-parse", "--verify", target + "^{commit}"]).ConfigureAwait(false));
            }
        }

        var commands = tips.Select((tip, index) => $"create refs/heads/scan-{index.ToString(CultureInfo.InvariantCulture)} {tip}\n");
        await Run(snapshot, ["update-ref", "--stdin"], string.Concat(commands)).ConfigureAwait(false);
    }

    /// <summary>Runs a time- and output-limited local Git command with a fresh process environment.</summary>
    /// <exception cref="InvalidDataException">Git fails or writes unexpected diagnostics.</exception>
    internal async Task<string> Run(string directory, string[] arguments, string? input = null, bool allowDiagnostic = false)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = directory, UseShellExecute = false };
        start.Environment.Clear();
        if (OperatingSystem.IsWindows())
        {
            start.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        }

        start.Environment["PATH"] = Path.GetDirectoryName(executable);
        start.Environment["HOME"] = home;
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Join(home, "empty.gitconfig");
        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_ALLOW_PROTOCOL"] = "";
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("safe.directory=" + directory);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var result = await GitProcess.Default.Run(start, 8 * 1024 * 1024, input is null ? default : Encoding.UTF8.GetBytes(input), ct).ConfigureAwait(false);
        if (result.ExitCode != 0 || (!allowDiagnostic && result.StandardError.Length != 0))
        {
            throw new InvalidDataException("Git could not verify the selected history.");
        }

        return Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n');
    }
}
