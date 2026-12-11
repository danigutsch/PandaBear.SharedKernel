using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only on a Unix host, any host but Windows, and otherwise skips with
/// <see cref="PlatformProbes.NotUnixReason"/>: the condition is <see cref="PlatformProbes.IsUnix"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class UnixTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="UnixTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public UnixTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PlatformProbes);
        SkipUnless = nameof(PlatformProbes.IsUnix);
        Skip = PlatformProbes.NotUnixReason;
    }
}
