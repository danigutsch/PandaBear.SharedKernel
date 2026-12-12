using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>An additional file whose text cannot be read, as the compiler presents a missing or locked file.</summary>
/// <param name="path">The path of the file.</param>
internal sealed class UnreadableAdditionalText(string path) : AdditionalText
{
    /// <inheritdoc />
    public override string Path => path;

    /// <inheritdoc />
    public override SourceText? GetText(CancellationToken cancellationToken = default) => null;
}
