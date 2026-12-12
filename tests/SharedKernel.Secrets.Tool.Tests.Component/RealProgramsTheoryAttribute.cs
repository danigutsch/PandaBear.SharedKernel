using System.Runtime.CompilerServices;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where the real age, age-keygen, and sops programs are installed, and otherwise skips with
/// <see cref="RealPrograms.UnavailableReason"/>: the condition is <see cref="RealPrograms.AllAvailable"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class RealProgramsTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="RealProgramsTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public RealProgramsTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(RealPrograms);
        SkipUnless = nameof(RealPrograms.AllAvailable);
        Skip = RealPrograms.UnavailableReason;
    }
}
