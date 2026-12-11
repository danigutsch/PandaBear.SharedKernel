using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only on Linux, and otherwise skips with
/// <see cref="PlatformProbes.NotLinuxReason"/>: the condition is <see cref="PlatformProbes.IsLinux"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class LinuxTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="LinuxTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public LinuxTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PlatformProbes);
        SkipUnless = nameof(PlatformProbes.IsLinux);
        Skip = PlatformProbes.NotLinuxReason;
    }
}
