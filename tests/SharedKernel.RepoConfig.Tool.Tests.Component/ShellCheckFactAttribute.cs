using System.Runtime.CompilerServices;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>A fact that runs only where <c>shellcheck</c> is available.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class ShellCheckFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="ShellCheckFactAttribute"/> class.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public ShellCheckFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(ShellCheckProbe);
        SkipUnless = nameof(ShellCheckProbe.IsAvailable);
        Skip = "shellcheck is required.";
    }
}
