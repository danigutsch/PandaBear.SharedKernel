using System.Text;
using SharedKernel.CI;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>
/// Reads the environment of the GitHub Actions run that roadmap automation runs in, and appends to its output and step
/// summary files.
/// </summary>
internal static class GitHubWorkflowFiles
{
    /// <summary>Returns the value of a required environment variable of the workflow run.</summary>
    /// <exception cref="InvalidOperationException">The variable is unset, empty, or white space.</exception>
    public static string RequireEnvironmentVariable(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Roadmap automation requires {name}.");
        }

        return value;
    }

    /// <summary>Appends the named values to the file that <c>GITHUB_OUTPUT</c> names.</summary>
    /// <exception cref="InvalidOperationException"><c>GITHUB_OUTPUT</c> is unset.</exception>
    public static async Task AppendWorkflowOutput(IEnumerable<(string Name, string Value)> values, CancellationToken ct)
    {
        var path = RequireEnvironmentVariable("GITHUB_OUTPUT");
        await new KeyValueOutputFile(Path.GetFullPath(path))
            .Write([.. values.Select(static value => new KeyValuePair<string, string>(value.Name, value.Value))], ct)
            .ConfigureAwait(false);
    }

    /// <summary>Appends a heading and a list of the named values to the file that <c>GITHUB_STEP_SUMMARY</c> names.</summary>
    /// <exception cref="InvalidOperationException"><c>GITHUB_STEP_SUMMARY</c> is unset.</exception>
    public static async Task AppendWorkflowSummary(string heading, IEnumerable<(string Name, string Value)> values, CancellationToken ct)
    {
        var path = RequireEnvironmentVariable("GITHUB_STEP_SUMMARY");
        var content = new StringBuilder()
            .Append("## ").AppendLine(heading)
            .AppendLine();
        foreach (var value in values)
        {
            content.Append("- ").Append(value.Name).Append(": `").Append(value.Value).AppendLine("`");
        }

        content.AppendLine();
        await new MarkdownSummaryFile(Path.GetFullPath(path)).Append(content.ToString(), ct).ConfigureAwait(false);
    }
}
