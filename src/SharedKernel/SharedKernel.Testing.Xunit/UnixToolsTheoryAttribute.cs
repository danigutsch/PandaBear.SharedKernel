using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where the Unix tools of <see cref="UnixTools"/> exist, and otherwise skips with
/// <see cref="UnixTools.UnavailableReason"/>: the condition is <see cref="UnixTools.IsAvailable"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class UnixToolsTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="UnixToolsTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public UnixToolsTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(UnixTools);
        SkipUnless = nameof(UnixTools.IsAvailable);
        Skip = UnixTools.UnavailableReason;
    }
}
