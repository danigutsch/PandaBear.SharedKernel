using System.Text;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Answers the two git commands that read a file at a revision, from blobs that a test registers, and records every request.</summary>
internal sealed class FakeGitRunner : IToolRunner
{
    private readonly Dictionary<string, byte[]> blobs = new(StringComparer.Ordinal);

    /// <summary>Gets the arguments of every request, after the <c>-C</c> directory.</summary>
    internal List<string[]> Requests { get; } = [];

    /// <summary>Gets the environment of each request, in order.</summary>
    internal List<IReadOnlyDictionary<string, string>> Environments { get; } = [];

    /// <summary>Gets the leading arguments (the repository option and its directory) of each request, in order.</summary>
    internal List<string[]> Prefixes { get; } = [];

    /// <summary>Gets the working directory of each request, in order.</summary>
    internal List<string?> Directories { get; } = [];

    /// <summary>Gets or sets the revisions that git does not know.</summary>
    internal HashSet<string> UnknownRevisions { get; } = new(StringComparer.Ordinal);

    /// <summary>Makes a file exist at a revision.</summary>
    internal void Commit(string revision, string path, string content) => blobs[revision + ":" + path] = Encoding.UTF8.GetBytes(content);

    /// <inheritdoc />
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken)
    {
        Environments.Add(request.Environment);
        Directories.Add(request.WorkingDirectory);
        Prefixes.Add([.. request.Arguments.Take(2)]);
        var arguments = request.Arguments.Skip(2).ToArray();
        Requests.Add(arguments);
        var revisionAndPath = arguments[0] == "ls-tree" ? (arguments[2], arguments[^1][2..]) : SplitShow(arguments[1]);
        if (UnknownRevisions.Contains(revisionAndPath.Item1))
        {
            return Task.FromResult(new ToolResult(128, SecretBytes.CopyOf([]), "fatal: bad revision"));
        }

        blobs.TryGetValue(revisionAndPath.Item1 + ":" + revisionAndPath.Item2, out var blob);
        var output = arguments[0] == "ls-tree" ? Encoding.UTF8.GetBytes(blob is null ? string.Empty : "100644 blob 0123\t./" + revisionAndPath.Item2 + "\0") : blob ?? [];
        return Task.FromResult(new ToolResult(0, SecretBytes.CopyOf(output)));
    }

    /// <inheritdoc />
    public Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    private static (string, string) SplitShow(string argument)
    {
        var colon = argument.IndexOf(':', StringComparison.Ordinal);
        return (argument[..colon], argument[(colon + 3)..]);
    }
}
