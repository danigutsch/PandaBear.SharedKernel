using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Runs Git against one server with certificate checks on and without the configuration of the machine.</summary>
/// <param name="authorityPath">The only certificate authority that Git trusts.</param>
/// <param name="user">The account that owns the token.</param>
/// <param name="token">The access token, passed in the environment and never as an argument.</param>
internal sealed class GitClient(string authorityPath, string user, string token)
{
    private readonly SystemProcessRunner _runner = new();

    /// <summary>Runs one command and returns its standard output.</summary>
    internal async Task<string> Run(string workingDirectory, CancellationToken ct, params string[] arguments)
    {
        var start = GitStartInfo.Create(workingDirectory, arguments);
        var environment = start.Environment;
        environment["GIT_CONFIG_NOSYSTEM"] = "1";
        environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        environment["GIT_SSL_CAINFO"] = authorityPath;
        environment["GIT_CONFIG_COUNT"] = "1";
        environment["GIT_CONFIG_KEY_0"] = "http.extraHeader";
        environment["GIT_CONFIG_VALUE_0"] = "Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{token}"));
        environment["GIT_AUTHOR_NAME"] = environment["GIT_COMMITTER_NAME"] = "Example Owner";
        environment["GIT_AUTHOR_EMAIL"] = environment["GIT_COMMITTER_EMAIL"] = "owner@example.invalid";

        var result = await _runner.Run(start, null, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new InvalidOperationException($"git {arguments[0]} failed with exit code {result.ExitCode}: {result.StandardError.Replace(token, "***", StringComparison.Ordinal)}");
    }

    /// <summary>Clones a repository below a directory and pushes a new branch with one new file.</summary>
    internal async Task PushNewBranch(string directory, Uri clone, string branch, CancellationToken ct)
    {
        await Run(directory, ct, "clone", clone.AbsoluteUri, "pushed");
        var checkout = Path.Combine(directory, "pushed");
        await Run(checkout, ct, "switch", "-c", branch);
        await File.WriteAllTextAsync(Path.Combine(checkout, "added.md"), "added", ct);
        await Run(checkout, ct, "add", "added.md");
        await Run(checkout, ct, "commit", "-m", "Add a file");
        await Run(checkout, ct, "push", "origin", branch);
    }
}
