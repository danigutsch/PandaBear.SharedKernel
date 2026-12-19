using System.Runtime.CompilerServices;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>A theory that runs only on a Unix host where PowerShell 7.4 or later is available, because its fixtures are Unix programs.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class UnixPowerShellTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="UnixPowerShellTheoryAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public UnixPowerShellTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(UnixPowerShellProbe);
        SkipUnless = nameof(UnixPowerShellProbe.IsAvailable);
        Skip = "A Unix host with PowerShell 7.4 or later (pwsh) is required.";
    }
}
