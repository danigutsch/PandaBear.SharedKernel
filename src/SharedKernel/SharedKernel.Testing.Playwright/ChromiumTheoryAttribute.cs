using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing.Playwright;

/// <summary>
/// A <see cref="TheoryAttribute"/> that runs only where the Playwright Chromium browser can be launched, and otherwise skips with
/// <see cref="Chromium.NotInstalledReason"/>: the condition is <see cref="Chromium.IsInstalled"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ChromiumTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="ChromiumTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public ChromiumTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(Chromium);
        SkipUnless = nameof(Chromium.IsInstalled);
        Skip = Chromium.NotInstalledReason;
    }
}
