using System.Runtime.CompilerServices;

namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only where the real age, age-keygen, and sops programs are installed, and otherwise skips with
/// <see cref="RealTools.UnavailableReason"/>: the condition is <see cref="RealTools.AllAvailable"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class RealToolsFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="RealToolsFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public RealToolsFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(RealTools);
        SkipUnless = nameof(RealTools.AllAvailable);
        Skip = RealTools.UnavailableReason;
    }
}
