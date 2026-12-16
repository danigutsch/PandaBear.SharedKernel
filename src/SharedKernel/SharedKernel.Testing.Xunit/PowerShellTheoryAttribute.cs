using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where PowerShell 7.4 or later (<c>pwsh</c>) is available, and otherwise skips with
/// <see cref="PowerShell.UnavailableReason"/>: the condition is <see cref="PowerShell.IsAvailable"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class PowerShellTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="PowerShellTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public PowerShellTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PowerShell);
        SkipUnless = nameof(PowerShell.IsAvailable);
        Skip = PowerShell.UnavailableReason;
    }
}
