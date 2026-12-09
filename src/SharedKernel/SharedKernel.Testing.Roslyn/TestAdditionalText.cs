using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.Testing.Roslyn;

/// <summary>An in-memory <see cref="AdditionalText"/>, for analyzers and generators that read <c>AdditionalFiles</c>.</summary>
public sealed class TestAdditionalText : AdditionalText
{
    private readonly SourceText _text;

    /// <summary>Creates an additional file with the given path and content.</summary>
    /// <param name="path">The path the analyzer sees; analyzers usually select a file by its name.</param>
    /// <param name="content">The text of the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    public TestAdditionalText(string path, string content)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(content);
        Path = path;
        _text = SourceText.From(content);
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
}
