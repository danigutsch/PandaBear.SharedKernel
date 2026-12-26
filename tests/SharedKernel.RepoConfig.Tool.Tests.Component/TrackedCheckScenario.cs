using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository with committed files and check lanes, from which a test commits a change and runs the lanes. It never asserts.
/// </summary>
internal sealed class TrackedCheckScenario : IDisposable
{
    private readonly Testing.TemporaryGitRepository _repository = new();
    private readonly Dictionary<string, string?> _environmentBefore = new(StringComparer.Ordinal);

    private TrackedCheckScenario()
    {
    }

    /// <summary>Gets the commit before the change of the test.</summary>
    public string Base { get; private set; } = string.Empty;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Commits <c>docs/guide.md</c>, <c>docs/index.md</c>, <c>src/app.txt</c> and a configuration with <paramref name="lanes"/>.</summary>
    /// <param name="lanes">The lanes as JSON objects.</param>
    public static async Task<TrackedCheckScenario> WithLanes(params string[] lanes)
    {
        var scenario = new TrackedCheckScenario();
        try
        {
            await scenario._repository.Initialize(Token);
            scenario._repository.WriteText("docs/guide.md", "guide");
            scenario._repository.WriteText("docs/index.md", "index");
            scenario._repository.WriteText("src/app.txt", "app");
            await scenario.CommitLanes(lanes);
            scenario.Base = await scenario.Resolve("HEAD");
            return scenario;
        }
        catch
        {
            scenario.Dispose();
            throw;
        }
    }

    /// <summary>Commits the scaffolded repository baseline with its managed files, and a configuration with <paramref name="lanes"/>.</summary>
    /// <param name="lanes">The lanes as JSON objects.</param>
    public static async Task<TrackedCheckScenario> WithBaseline(params string[] lanes)
    {
        var scenario = await WithLanes(lanes);
        try
        {
            var scaffold = await NewTestOperations.RunAt(scenario.Root, "--force");
            if (scaffold.ExitCode != 0)
            {
                throw new InvalidOperationException($"The scaffold failed: {scaffold.Output}{scaffold.Error}");
            }

            scenario._repository.WriteText(TrackedCheckRunner.ConfigurationPath, $$"""{ "lanes": [{{string.Join(", ", lanes)}}] }""");
            await scenario._repository.RunGit(["add", "--all"], Token);
            await scenario._repository.RunGit(["commit", "--quiet", "--no-verify", "--message", "Baseline"], Token);
            return scenario;
        }
        catch
        {
            scenario.Dispose();
            throw;
        }
    }

    /// <summary>Returns a lane that writes its name and then its standard input.</summary>
    /// <param name="name">The text that shows that the lane ran.</param>
    /// <param name="pathspec">The pathspec of its input files.</param>
    /// <param name="changes">The pathspecs of its other inputs.</param>
    public static string Lane(string name, string pathspec, params string[] changes)
    {
        var command = JsonSerializer.Serialize((string[])["git", "-c", $"alias.lane=!echo {name}-ran; cat", "lane"]);
        var otherInputs = changes.Length == 0 ? string.Empty : $", \"changes\": {JsonSerializer.Serialize(changes)}";
        return $$"""{ "pathspec": {{JsonSerializer.Serialize(pathspec)}}{{otherInputs}}, "command": {{command}} }""";
    }

    /// <summary>Commits every file and a configuration with <paramref name="lanes"/>.</summary>
    /// <param name="lanes">The lanes as JSON objects.</param>
    public async Task CommitLanes(params string[] lanes) =>
        await Commit(TrackedCheckRunner.ConfigurationPath, $$"""{ "lanes": [{{string.Join(", ", lanes)}}] }""");

    /// <summary>Commits a file.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="content">The new content.</param>
    public async Task Commit(string path, string content)
    {
        _repository.WriteText(path, content);
        await _repository.RunGit(["add", "--all", "--", "docs", "src", path], Token);
        await _repository.RunGit(["commit", "--quiet", "--message", "Change"], Token);
    }

    /// <summary>Commits a shell script that is executable in the commit, whatever the file system of the work tree records.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="script">The script after its interpreter line.</param>
    public async Task CommitProgram(string path, string script)
    {
        _repository.WriteText(path, "#!/bin/sh\n" + script + "\n");
        await _repository.RunGit(["add", "--", path], Token);
        await _repository.RunGit(["update-index", "--chmod=+x", "--", path], Token);
        await _repository.RunGit(["commit", "--quiet", "--message", "Add a program"], Token);
    }

    /// <summary>Commits a managed baseline file as edited, or its removal.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="edited">Whether to edit the file instead of removing it.</param>
    public async Task CommitBaselineDrift(string path, bool edited)
    {
        if (edited)
        {
            _repository.WriteText(path, "edited by the owner\n");
            await _repository.RunGit(["add", "--", path], Token);
        }
        else
        {
            await _repository.RunGit(["rm", "--quiet", "--", path], Token);
        }

        await _repository.RunGit(["commit", "--quiet", "--no-verify", "--message", "Drift"], Token);
    }

    /// <summary>Commits the removal of a file.</summary>
    /// <param name="path">The path relative to the root.</param>
    public async Task CommitRemoval(string path)
    {
        await _repository.RunGit(["rm", "--quiet", "--", path], Token);
        await _repository.RunGit(["commit", "--quiet", "--message", "Remove"], Token);
    }

    /// <summary>Commits a file under another path.</summary>
    /// <param name="from">The old path relative to the root.</param>
    /// <param name="to">The new path relative to the root.</param>
    public async Task CommitRename(string from, string to)
    {
        await _repository.RunGit(["mv", "--", from, to], Token);
        await _repository.RunGit(["commit", "--quiet", "--message", "Rename"], Token);
    }

    /// <summary>Deletes the file list of the base commit from the object store, so Git finds the commit and cannot compare it.</summary>
    public async Task LoseFileListOfBase()
    {
        var tree = await Resolve(Base + "^{tree}");
        TemporaryRepositoryDirectory.DeleteFile(Path.Combine(_repository.RootPath, ".git", "objects", tree[..2], tree[2..]));
    }

    /// <summary>Gets the root of the work tree.</summary>
    public string Root => _repository.RootPath;

    /// <summary>Returns a lane over <c>src/*</c> that runs <paramref name="script"/> with <c>sh</c>.</summary>
    /// <param name="script">The shell script.</param>
    public static string ShellLane(string script) =>
        $$"""{ "name": "shell", "pathspec": "src/*", "command": {{JsonSerializer.Serialize((string[])["git", "-c", $"alias.lane=!{script}", "lane"])}} }""";

    /// <summary>Sets an environment variable of the test process until the scenario is disposed.</summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The value.</param>
    public void SetEnvironment(string name, string value)
    {
        _environmentBefore.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    /// <summary>Reads a file of the work tree.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <returns>The content, or <see langword="null"/> when the file does not exist.</returns>
    public async Task<string?> ReadWorkTree(string path)
    {
        var file = Path.Combine(_repository.RootPath, path);
        return File.Exists(file) ? await File.ReadAllTextAsync(file, Token) : null;
    }

    /// <summary>Writes a file without committing it.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="content">The content.</param>
    public void WriteUncommitted(string path, string content) => _repository.WriteText(path, content);

    /// <summary>Runs <c>check-tracked</c> in the repository.</summary>
    /// <param name="options">The options after <c>--root</c>.</param>
    public async Task<CommandRun> CheckTracked(params string[] options) =>
        await RepoConfigToolRunner.Capture(["check-tracked", "--root", _repository.RootPath, .. options], Path.GetTempPath(), httpClient: null, Token);

    /// <summary>Restores the environment and deletes the repository.</summary>
    public void Dispose()
    {
        foreach (var (name, value) in _environmentBefore)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        _repository.Dispose();
    }

    private async Task<string> Resolve(string revision)
    {
        var objectId = await _repository.RunGit(["rev-parse", revision], Token);
        return objectId.Trim();
    }
}
