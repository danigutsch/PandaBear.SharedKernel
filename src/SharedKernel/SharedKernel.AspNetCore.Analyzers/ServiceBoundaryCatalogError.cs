using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>A catalog row that cannot be used, with its place in the catalog file.</summary>
/// <param name="path">The path of the catalog file.</param>
/// <param name="span">The span of the row.</param>
/// <param name="lineSpan">The line and column span of the row.</param>
/// <param name="message">What is wrong with the row.</param>
internal sealed class ServiceBoundaryCatalogError(string path, TextSpan span, LinePositionSpan lineSpan, string message)
{
    /// <summary>Gets the path of the catalog file.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the span of the row.</summary>
    public TextSpan Span { get; } = span;

    /// <summary>Gets the line and column span of the row.</summary>
    public LinePositionSpan LineSpan { get; } = lineSpan;

    /// <summary>Gets what is wrong with the row.</summary>
    public string Message { get; } = message;
}
