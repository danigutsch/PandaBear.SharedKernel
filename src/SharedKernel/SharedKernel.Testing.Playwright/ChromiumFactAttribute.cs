using System.Runtime.CompilerServices;
using Xunit;

namespace SharedKernel.Testing.Playwright;

/// <summary>
/// A <see cref="FactAttribute"/> that runs only where the Playwright Chromium browser can be launched, and otherwise skips with
/// <see cref="Chromium.NotInstalledReason"/>: the condition is <see cref="Chromium.IsInstalled"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ChromiumFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="ChromiumFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public ChromiumFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(Chromium);
        SkipUnless = nameof(Chromium.IsInstalled);
        Skip = Chromium.NotInstalledReason;
    }
}
