using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where the process can create symbolic links, and otherwise skips with
/// <see cref="FileSystemProbes.SymbolicLinksUnavailableReason"/>: the condition is <see cref="FileSystemProbes.CanCreateSymbolicLinks"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SymbolicLinkTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="SymbolicLinkTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public SymbolicLinkTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(FileSystemProbes);
        SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks);
        Skip = FileSystemProbes.SymbolicLinksUnavailableReason;
    }
}
