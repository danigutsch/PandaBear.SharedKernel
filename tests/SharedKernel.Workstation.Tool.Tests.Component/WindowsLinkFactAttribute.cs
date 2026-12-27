using System.Runtime.CompilerServices;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A <see cref="FactAttribute"/> that runs only on Windows where the process can create a link to a file, and otherwise skips with <see cref="Reason"/>.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class WindowsLinkFactAttribute : FactAttribute
{
    /// <summary>Why a test with this attribute does not run.</summary>
    public const string Reason = "The test needs Windows and the right to create a symbolic link, which developer mode or an elevated process has.";

    /// <summary>Creates the attribute.</summary>
    /// <param name="sourceFilePath">The source file of the test, which the compiler supplies.</param>
    /// <param name="sourceLineNumber">The source line of the test, which the compiler supplies.</param>
    public WindowsLinkFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        SkipType = typeof(WindowsLinkFactAttribute);
        SkipUnless = nameof(CanCreateLinks);
        Skip = Reason;
    }

    /// <summary>Gets whether this is Windows and the process can create a link to a file.</summary>
    public static bool CanCreateLinks => PlatformProbes.IsWindows && FileSystemProbes.CanCreateSymbolicLinks;
}
