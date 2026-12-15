using System.Text.RegularExpressions;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Deletes the package consumption evidence workspaces that an invocation names in its output or errors.</summary>
internal sealed partial class EvidenceWorkspaces(CommandLineInvocation invocation) : IDisposable
{
    /// <summary>Gets the full path of each evidence workspace that the invocation's output or error text names.</summary>
    public IReadOnlyList<string> Paths { get; } = WorkspaceName().Matches(invocation.Output)
        .Concat(WorkspaceName().Matches(invocation.Error))
        .Select(static match => Path.Combine(Path.GetTempPath(), match.Value))
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    /// <summary>
    /// Deletes each evidence workspace directory in the temporary path named in the invocation's output or error text.
    /// </summary>
    public void Dispose()
    {
        foreach (var path in Paths)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
    }

    [GeneratedRegex("sharedkernel-package-check-[0-9a-f]{32}", RegexOptions.CultureInvariant)]
    private static partial Regex WorkspaceName();
}
