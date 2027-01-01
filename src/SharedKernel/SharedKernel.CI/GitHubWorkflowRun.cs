using System.Text;

namespace SharedKernel.CI;

/// <summary>
/// Reads the environment of the GitHub Actions run that a command runs in, and appends to its output and step summary
/// files.
/// </summary>
/// <param name="operation">What needs the run, as the start of the message about a missing variable.</param>
public sealed class GitHubWorkflowRun(string operation)
{
    /// <summary>Returns the value of a required environment variable of the workflow run.</summary>
    /// <exception cref="InvalidOperationException">The variable is unset, empty, or white space.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public string RequireVariable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{operation} requires {name}.");
        }

        return value;
    }

    /// <summary>Appends the named values to the file that <c>GITHUB_OUTPUT</c> names.</summary>
    /// <exception cref="InvalidOperationException"><c>GITHUB_OUTPUT</c> is unset.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public async Task AppendOutput(IEnumerable<(string Name, string Value)> values, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(values);
        var path = RequireVariable("GITHUB_OUTPUT");
        await new KeyValueOutputFile(Path.GetFullPath(path))
            .Write([.. values.Select(static value => new KeyValuePair<string, string>(value.Name, value.Value))], ct)
            .ConfigureAwait(false);
    }

    /// <summary>Appends a heading and a list of the named values to the file that <c>GITHUB_STEP_SUMMARY</c> names.</summary>
    /// <exception cref="InvalidOperationException"><c>GITHUB_STEP_SUMMARY</c> is unset.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public async Task AppendSummary(string heading, IEnumerable<(string Name, string Value)> values, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(values);
        var path = RequireVariable("GITHUB_STEP_SUMMARY");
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
