using System.Text;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Replaces a file when the staging reports that it finished, as another process could at that moment.</summary>
/// <param name="path">The file to replace.</param>
internal sealed class PackageReplacingWriter(string path) : StringWriter
{
    /// <inheritdoc />
    public override Encoding Encoding => Encoding.UTF8;

    /// <inheritdoc />
    public override async Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Span.StartsWith("Staged ", StringComparison.Ordinal))
        {
            await File.WriteAllTextAsync(path, "replaced", cancellationToken);
        }
    }
}
