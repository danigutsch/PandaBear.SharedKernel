using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>An isolated repository and a directory with its files.</summary>
internal sealed class GitWork : IDisposable
{
    private readonly TemporaryDirectory _data = new();
    private readonly TemporaryDirectory _files = new();

    /// <summary>Creates both, without any files.</summary>
    internal GitWork() => Repository = new IsolatedGitRepository(Path.Join(_data.Path, "data.git"));

    /// <summary>Gets who the commits are from.</summary>
    internal static GitAuthor Author { get; } = new("Agent", "agent@example.invalid");

    /// <summary>Gets the repository.</summary>
    internal IsolatedGitRepository Repository { get; }

    /// <summary>Gets the directory with the files.</summary>
    internal string Files => _files.Path;

    /// <summary>Gets the names of all files.</summary>
    internal IReadOnlyList<string> Names => _files.Names();

    /// <summary>Gets the temporary files that are left beside the repository data.</summary>
    internal IEnumerable<string> Leftovers => Directory.EnumerateFiles(_data.Path, "index-*", SearchOption.AllDirectories);

    /// <summary>Puts a commit with some files into the repository and the directory.</summary>
    internal async Task<string> Start(CancellationToken ct, params (string Path, string Text)[] files)
    {
        await using var server = await GitServer.Start(null, ct, files);
        var start = await Repository.Fetch(new GitRemote(server.Address, null), "trunk", ct);
        await Repository.Switch(Files, null, start, ct);
        return start;
    }

    /// <summary>Commits the files.</summary>
    internal async Task<GitCommitResult> Commit(string parent, CancellationToken ct, Func<string, bool>? canChange = null) =>
        await Repository.Commit(Files, parent, "Change a\n\nAnd more.", Author, canChange ?? (static _ => true), ct);

    /// <summary>Returns the path of a file.</summary>
    internal string At(params string[] path) => Path.Join([Files, .. path]);

    /// <summary>Writes a file.</summary>
    internal void Write(string path, string text) => _files.Write(path, text);

    /// <summary>Leaves a lock in the repository data, as a Git that was killed does.</summary>
    internal void Lock(string name) => File.WriteAllText(Path.Join(_data.Path, "data.git", name), string.Empty);

    /// <summary>Runs a script in the directory with the files, for what .NET cannot do with them.</summary>
    internal async Task Shell(string script, CancellationToken ct) => await Shell(Files, script, ct);

    /// <summary>Runs a script in a directory.</summary>
    internal static async Task Shell(string directory, string script, CancellationToken ct)
    {
        var start = new System.Diagnostics.ProcessStartInfo("/bin/sh") { WorkingDirectory = directory, RedirectStandardError = true, RedirectStandardOutput = true, ArgumentList = { "-e", "-c", script } };
        var output = await new BoundedProcessRunner().Capture(start, default, 1024 * 1024, 1024 * 1024, ct);
        output.ExitCode.ShouldBe(0, output.StandardError);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _data.Dispose();
        if (!OperatingSystem.IsWindows())
        {
            // .NET cannot delete what some tests create.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/bin/sh")
            {
                WorkingDirectory = Files,
                ArgumentList = { "-c", "chmod -R u+rwx . && find . -mindepth 1 -delete" },
            });
            process?.WaitForExit();
        }

        _files.Dispose();
    }
}
