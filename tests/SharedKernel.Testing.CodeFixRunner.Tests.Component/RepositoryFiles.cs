namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>Finds the tool command lines that repository files document.</summary>
internal static class RepositoryFiles
{
    private const string LocalToolRun = "dotnet tool run ";

    /// <summary>
    /// Returns the text after each occurrence of <paramref name="invocation" />, up to the end of the line or
    /// inline code span, in file order. An occurrence that follows <c>dotnet tool run</c> belongs to a local-tool
    /// invocation, which callers find by passing an invocation that starts with <c>dotnet tool run</c>.
    /// </summary>
    public static IReadOnlyList<string> FindToolArguments(string relativePath, string invocation)
    {
        ArgumentException.ThrowIfNullOrEmpty(invocation);

        var text = File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), relativePath));
        var arguments = new List<string>();
        var index = text.IndexOf(invocation, StringComparison.Ordinal);
        while (index >= 0)
        {
            var start = index + invocation.Length;
            var length = text.AsSpan(start).IndexOfAny('\n', '`');
            if (!text.AsSpan(0, index).EndsWith(LocalToolRun, StringComparison.Ordinal))
            {
                arguments.Add(length < 0 ? text[start..] : text.Substring(start, length));
            }

            index = text.IndexOf(invocation, start, StringComparison.Ordinal);
        }

        return arguments;
    }
}
