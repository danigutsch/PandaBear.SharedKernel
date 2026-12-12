using System.Runtime.CompilerServices;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where the real age and age-keygen programs are installed, and otherwise skips with
/// <see cref="RealPrograms.AgeUnavailableReason"/>: the condition is <see cref="RealPrograms.AgeAvailable"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class RealAgeTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="RealAgeTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public RealAgeTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(RealPrograms);
        SkipUnless = nameof(RealPrograms.AgeAvailable);
        Skip = RealPrograms.AgeUnavailableReason;
    }
}
