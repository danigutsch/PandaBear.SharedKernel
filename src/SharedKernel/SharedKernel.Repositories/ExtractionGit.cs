using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Runs the Git commands of an extraction, which read or rewrite a whole history.</summary>
/// <param name="toolDirectory">The directory in which Git looks for <c>git-filter-repo</c> first, or <see langword="null"/> for <c>PATH</c> alone.</param>
internal sealed class ExtractionGit(string? toolDirectory)
{
    private const int MaxOutputBytes = 256 * 1024 * 1024;

    private readonly GitProcess _git = new(PathExecutableResolver.Default, TimeSpan.FromMinutes(30));

    /// <summary>Runs Git in <paramref name="root"/> and returns its output without the last line break.</summary>
    /// <exception cref="InvalidOperationException">Git is missing or failed.</exception>
    public async Task<string> Run(string root, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var start = _git.CreateStartInfo(root, ["--no-replace-objects", .. arguments]);
        start.Environment["LC_ALL"] = "C.UTF-8";
        if (toolDirectory is not null)
        {
            start.Environment["PATH"] = toolDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        }

        var result = await _git.Run(start, MaxOutputBytes, default, ct).ConfigureAwait(false);
        return result.ExitCode == 0
            ? Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\n', '\r')
            : throw new InvalidOperationException($"git {arguments[0]} failed: {result.StandardError.Trim()}");
    }
}
