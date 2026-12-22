using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Runs Git with only the settings of this class.</summary>
/// <param name="directory">The directory with the repository data.</param>
internal sealed class IsolatedGit(string directory)
{
    private const int MaxErrorBytes = 4 * 1024 * 1024;
    private const int MaxOutputBytes = 64 * 1024 * 1024;
    private const int MaxReasonLength = 500;

    // A Git that was stopped leaves these, and no other one runs at the same time.
    private static readonly string[] Locks = ["HEAD.lock", "config.lock", "shallow.lock", "refs/fetched.lock"];
    private static readonly TimeSpan LocalTime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan NetworkTime = TimeSpan.FromMinutes(15);
    private static readonly string NoFile = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    /// <summary>Returns the path for a new index.</summary>
    public string NewIndex() => Path.Join(directory, $"index-{Guid.NewGuid():N}");

    /// <summary>Runs a command that connects to a server, and returns its output. The first one creates the repository data.</summary>
    public async Task<string> Ask(GitRemote remote, string problem, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        foreach (var file in Locks.Select(name => Path.Join(directory, name)).Where(File.Exists))
        {
            File.Delete(file);
        }

        // WHY: Git creates this last, so its absence means the repository is missing or incomplete.
        if (!Directory.Exists(Path.Join(directory, "objects", "info")))
        {
            Directory.CreateDirectory(directory);
            await Read("Git could not create the repository", null, ["init", "--quiet", "--bare", "--template=", "--initial-branch=unused"], ct).ConfigureAwait(false);
        }

        List<(string Key, string Value)> settings = [("http.followRedirects", "false")];
        if (remote.Authorization is { } header)
        {
            settings.Add(("http.extraHeader", header));
        }

        if (remote.Address.IsLoopback)
        {
            settings.Add(("http.proxy", string.Empty));
        }

        var start = Start(null, arguments, settings);
        if (remote.CertificateAuthorities is { } authorities)
        {
            start.Environment["GIT_SSL_CAINFO"] = authorities;
        }

        return await Output(problem, start, default, NetworkTime, ct).ConfigureAwait(false);
    }

    /// <summary>Runs a command and returns its output without the last line break.</summary>
    public async Task<string> Read(string problem, GitWorkTree? files, IReadOnlyList<string> arguments, CancellationToken ct) =>
        await Output(problem, Start(files, arguments, []), default, LocalTime, ct).ConfigureAwait(false);

    /// <summary>Runs a command with input.</summary>
    public async Task Feed(string problem, GitWorkTree files, IReadOnlyList<string> arguments, ReadOnlyMemory<byte> input, CancellationToken ct) =>
        await Output(problem, Start(files, arguments, []), input, LocalTime, ct).ConfigureAwait(false);

    /// <summary>Returns whether a command ends without an error.</summary>
    public async Task<bool> Succeeds(GitWorkTree files, IReadOnlyList<string> arguments, CancellationToken ct) => await Succeeds(Start(files, arguments, []), ct).ConfigureAwait(false);

    /// <summary>Returns whether a command that needs no repository ends without an error.</summary>
    public async Task<bool> Succeeds(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        return await Succeeds(Start(null, arguments, []), ct).ConfigureAwait(false);
    }

    /// <summary>Adds a commit.</summary>
    public async Task<string> Commit(string tree, string parent, string message, GitAuthor author, CancellationToken ct)
    {
        var start = Start(null, ["commit-tree", tree, "-p", parent, "-F", "-"], []);
        foreach (var role in (string[])["AUTHOR", "COMMITTER"])
        {
            start.Environment[$"GIT_{role}_NAME"] = author.Name;
            start.Environment[$"GIT_{role}_EMAIL"] = author.Email;
        }

        return await Output("Git could not add the commit", start, Encoding.UTF8.GetBytes(message), LocalTime, ct).ConfigureAwait(false);
    }

    /// <summary>Runs a command and returns the start of its output.</summary>
    public async Task<GitDiff> ReadStart(string problem, IReadOnlyList<string> arguments, int maxBytes, CancellationToken ct)
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();
        var isShortened = false;
        try
        {
            var exitCode = await new BoundedProcessRunner(LocalTime).RunToStreams(Start(null, arguments, []), output, maxBytes, error, MaxErrorBytes, ct).ConfigureAwait(false);
            Require(exitCode, problem, Encoding.UTF8.GetString(error.ToArray()));
        }
        catch (InvalidOperationException) when (output.Length == maxBytes)
        {
            isShortened = true;
        }

        return new GitDiff(Encoding.UTF8.GetString(output.ToArray()), isShortened);
    }

    private static async Task<bool> Succeeds(ProcessStartInfo start, CancellationToken ct)
    {
        var output = await new BoundedProcessRunner(LocalTime).Capture(start, default, MaxOutputBytes, MaxErrorBytes, ct).ConfigureAwait(false);
        return output.ExitCode == 0;
    }

    private static async Task<string> Output(string problem, ProcessStartInfo start, ReadOnlyMemory<byte> input, TimeSpan time, CancellationToken ct)
    {
        start.RedirectStandardInput = true;
        var output = await new BoundedProcessRunner(time).Capture(start, input, MaxOutputBytes, MaxErrorBytes, ct).ConfigureAwait(false);
        Require(output.ExitCode, problem, output.StandardError);
        return Encoding.UTF8.GetString(output.StandardOutput.Span).TrimEnd('\n');
    }

    // Lines with "remote:" are left out, because hooks of the server can write anything there. Git only warns when it cannot remove a file.
    private static void Require(int exitCode, string problem, string error)
    {
        if (exitCode != 0 || error.Split('\n').Any(IsFailedRemoval))
        {
            var reason = string.Join(' ', error.Split('\n').Where(static line => line.StartsWith("fatal: ", StringComparison.Ordinal) || line.StartsWith("error: ", StringComparison.Ordinal) || line.StartsWith(" ! ", StringComparison.Ordinal) || IsFailedRemoval(line)).Select(static line => line.Trim()));
            throw new InvalidOperationException($"{problem}: {(reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason)}");
        }
    }

    private static bool IsFailedRemoval(string line) => line.StartsWith("warning: unable to ", StringComparison.Ordinal);

    private ProcessStartInfo Start(GitWorkTree? files, IReadOnlyList<string> arguments, IReadOnlyList<(string Key, string Value)> settings)
    {
        var start = GitStartInfo.Create(files?.Directory ?? directory, arguments);
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_DIR"] = directory;

        // WHY: The home directory can have a file with logins.
        start.Environment["HOME"] = directory;
        start.Environment["USERPROFILE"] = directory;
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = NoFile;
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        start.Environment["GIT_LITERAL_PATHSPECS"] = "1";
        start.Environment["GIT_ALLOW_PROTOCOL"] = "http:https";
        if (files is not null)
        {
            start.Environment["GIT_WORK_TREE"] = files.Directory;
            start.Environment["GIT_INDEX_FILE"] = files.Index;
            if (files.Attributes is { } attributes)
            {
                start.Environment["GIT_ATTR_SOURCE"] = attributes;
            }
        }

        // WHY: The environment keeps the token out of the list of processes, and these settings win over those of the repository.
        IReadOnlyList<(string Key, string Value)> all =
        [
            ("core.bare", files is null ? "true" : "false"),
            ("core.hooksPath", NoFile),
            ("core.fsmonitor", "false"),
            ("core.excludesFile", NoFile),
            ("core.attributesFile", NoFile),
            ("core.autocrlf", "false"),
            ("core.quotePath", "false"),
            ("credential.helper", string.Empty),
            ("gc.auto", "0"),
            ("maintenance.auto", "false"),
            ("submodule.recurse", "false"),
            .. settings,
        ];
        start.Environment["GIT_CONFIG_COUNT"] = all.Count.ToString(CultureInfo.InvariantCulture);
        for (var index = 0; index < all.Count; index++)
        {
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_KEY_{index}")] = all[index].Key;
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_VALUE_{index}")] = all[index].Value;
        }

        return start;
    }
}
