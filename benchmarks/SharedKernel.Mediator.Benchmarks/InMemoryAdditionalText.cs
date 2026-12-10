using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>An additional file that a workload hands to its analyzer without touching the file system.</summary>
/// <param name="path">The path the analyzer sees.</param>
/// <param name="content">The text of the file.</param>
internal sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
{
    private readonly SourceText _text = SourceText.From(content);

    /// <inheritdoc />
    public override string Path { get; } = path;

    /// <inheritdoc />
    public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
}
