using System.Runtime.CompilerServices;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A <see cref="TheoryAttribute"/> that runs only on Windows, and otherwise skips with <see cref="PlatformProbes.NotWindowsReason"/>.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class WindowsTheoryAttribute : TheoryAttribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public WindowsTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(PlatformProbes);
        SkipUnless = nameof(PlatformProbes.IsWindows);
        Skip = PlatformProbes.NotWindowsReason;
    }
}
